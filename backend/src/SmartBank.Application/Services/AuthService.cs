using Microsoft.EntityFrameworkCore;
using SmartBank.Application.Common;
using SmartBank.Application.DTOs;
using SmartBank.Application.Interfaces;
using SmartBank.Domain.Constants;
using SmartBank.Domain.Entities;

namespace SmartBank.Application.Services;

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct = default);
    Task LogoutAsync(RefreshRequest request, CancellationToken ct = default);
    Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct = default);
    Task<UserInfoDto> MeAsync(CancellationToken ct = default);
}

public class AuthService : IAuthService
{
    private const int MaxFailedLogins = 5;

    private readonly IUnitOfWork _uow;
    private readonly IPasswordHasher _hasher;
    private readonly ITokenService _tokens;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;
    private readonly IClock _clock;

    public AuthService(IUnitOfWork uow, IPasswordHasher hasher, ITokenService tokens,
        ICurrentUser currentUser, IAuditService audit, IClock clock)
    {
        _uow = uow;
        _hasher = hasher;
        _tokens = tokens;
        _currentUser = currentUser;
        _audit = audit;
        _clock = clock;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        var username = request.Username.Trim().ToLowerInvariant();

        if (await _uow.Users.QueryNoTracking().AnyAsync(u => u.Username == username, ct))
            throw new ConflictException("Username is already taken.");
        if (await _uow.Customers.QueryNoTracking().AnyAsync(c => c.NationalId == request.NationalId, ct))
            throw new ConflictException("A customer with this national ID already exists. Please visit a branch.");
        if (await _uow.Customers.QueryNoTracking().AnyAsync(c => c.Phone == request.Phone, ct))
            throw new ConflictException("This phone number is already registered.");

        var user = new User
        {
            Username = username,
            PasswordHash = _hasher.Hash(request.Password),
            Role = Roles.Customer,
            CreatedAt = _clock.Now
        };
        var customer = new Customer
        {
            User = user,
            FullName = request.FullName.Trim(),
            NationalId = request.NationalId.Trim().ToUpperInvariant(),
            Phone = request.Phone.Trim(),
            Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim(),
            Address = request.Address?.Trim(),
            Dob = request.Dob.Date,
            KycStatus = KycStatus.Pending,
            CreatedAt = _clock.Now
        };

        await _uow.Customers.AddAsync(customer, ct);   // user is inserted through the navigation
        await _uow.SaveChangesAsync(ct);

        await _audit.LogAsync("REGISTER", "USER", user.Id.ToString(), null, new { user.Username, CustomerId = customer.Id }, ct);
        return await IssueTokensAsync(user, customer, ct);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var username = request.Username.Trim().ToLowerInvariant();
        var user = await _uow.Users.Query()
            .Include(u => u.Customer)
            .FirstOrDefaultAsync(u => u.Username == username, ct);

        // Same message for unknown user and wrong password (no username enumeration)
        const string invalid = "Invalid username or password.";
        if (user is null) throw new UnauthorizedAppException(invalid);

        if (user.Status == UserStatus.Disabled)
            throw new UnauthorizedAppException("This account has been disabled. Please contact the bank.");
        if (user.Status == UserStatus.Locked)
            throw new UnauthorizedAppException("Account locked after too many failed attempts. Please contact the bank.");

        if (!_hasher.Verify(request.Password, user.PasswordHash))
        {
            user.FailedLogins++;
            if (user.FailedLogins >= MaxFailedLogins) user.Status = UserStatus.Locked;
            await _audit.LogAsync("LOGIN_FAILED", "USER", user.Id.ToString(), null, new { user.FailedLogins }, ct);
            await _uow.SaveChangesAsync(ct);
            throw new UnauthorizedAppException(invalid);
        }

        user.FailedLogins = 0;
        user.LastLoginAt = _clock.Now;
        await _audit.LogAsync("LOGIN", "USER", user.Id.ToString(), ct: ct);
        return await IssueTokensAsync(user, user.Customer, ct);
    }

    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct = default)
    {
        var hash = Hashing.Sha256(request.RefreshToken);
        var stored = await _uow.RefreshTokens.Query()
            .Include(t => t.User).ThenInclude(u => u.Customer)
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

        if (stored is null) throw new UnauthorizedAppException("Invalid refresh token.");

        var now = _clock.Now;
        if (stored.RevokedAt is not null)
        {
            // A revoked token was presented again: assume theft and kill every session of this user.
            await RevokeAllAsync(stored.UserId, ct);
            await _audit.LogAsync("REFRESH_TOKEN_REUSE", "USER", stored.UserId.ToString(), ct: ct);
            await _uow.SaveChangesAsync(ct);
            throw new UnauthorizedAppException("Session expired. Please log in again.");
        }
        if (stored.ExpiresAt <= now) throw new UnauthorizedAppException("Session expired. Please log in again.");
        if (stored.User.Status != UserStatus.Active) throw new UnauthorizedAppException("Account is not active.");

        var response = await IssueTokensAsync(stored.User, stored.User.Customer, ct, save: false);
        stored.RevokedAt = now;
        stored.ReplacedBy = Hashing.Sha256(response.RefreshToken);
        await _uow.SaveChangesAsync(ct);
        return response;
    }

    public async Task LogoutAsync(RefreshRequest request, CancellationToken ct = default)
    {
        var userId = _currentUser.RequireUserId();
        var hash = Hashing.Sha256(request.RefreshToken);
        var stored = await _uow.RefreshTokens.Query()
            .FirstOrDefaultAsync(t => t.TokenHash == hash && t.UserId == userId, ct);

        if (stored is { RevokedAt: null })
        {
            stored.RevokedAt = _clock.Now;
            await _audit.LogAsync("LOGOUT", "USER", userId.ToString(), ct: ct);
            await _uow.SaveChangesAsync(ct);
        }
    }

    public async Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct = default)
    {
        var userId = _currentUser.RequireUserId();
        var user = await _uow.Users.GetByIdAsync(userId, ct) ?? throw NotFoundException.For("User", userId);

        if (!_hasher.Verify(request.CurrentPassword, user.PasswordHash))
            throw new BusinessRuleException("Current password is incorrect.", "WRONG_PASSWORD");

        user.PasswordHash = _hasher.Hash(request.NewPassword);
        user.UpdatedAt = _clock.Now;
        await RevokeAllAsync(userId, ct);   // log out every device
        await _audit.LogAsync("PASSWORD_CHANGED", "USER", userId.ToString(), ct: ct);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<UserInfoDto> MeAsync(CancellationToken ct = default)
    {
        var userId = _currentUser.RequireUserId();
        var user = await _uow.Users.QueryNoTracking().Include(u => u.Customer)
            .FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw NotFoundException.For("User", userId);
        return ToUserInfo(user, user.Customer);
    }

    // ------------------------------------------------------------------
    private async Task<AuthResponse> IssueTokensAsync(User user, Customer? customer, CancellationToken ct, bool save = true)
    {
        var (access, accessExpires) = _tokens.CreateAccessToken(user, customer?.Id, customer?.FullName);
        var refresh = _tokens.GenerateRefreshToken();
        var refreshExpires = _clock.Now.AddDays(_tokens.RefreshTokenDays);

        await _uow.RefreshTokens.AddAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = Hashing.Sha256(refresh),
            ExpiresAt = refreshExpires,
            CreatedAt = _clock.Now,
            CreatedIp = _currentUser.IpAddress
        }, ct);

        if (save) await _uow.SaveChangesAsync(ct);

        return new AuthResponse
        {
            AccessToken = access,
            AccessTokenExpiresAt = accessExpires,
            RefreshToken = refresh,
            RefreshTokenExpiresAt = refreshExpires,
            User = ToUserInfo(user, customer)
        };
    }

    private async Task RevokeAllAsync(long userId, CancellationToken ct)
    {
        var now = _clock.Now;
        var active = await _uow.RefreshTokens.Query()
            .Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(ct);
        foreach (var t in active) t.RevokedAt = now;
    }

    private static UserInfoDto ToUserInfo(User user, Customer? customer) => new()
    {
        Id = user.Id,
        Username = user.Username,
        Role = user.Role,
        CustomerId = customer?.Id,
        FullName = customer?.FullName,
        KycStatus = customer?.KycStatus
    };
}
