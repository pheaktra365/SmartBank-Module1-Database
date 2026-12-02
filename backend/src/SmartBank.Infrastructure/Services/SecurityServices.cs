using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SmartBank.Application.Interfaces;
using SmartBank.Domain.Entities;

namespace SmartBank.Infrastructure.Services;

public class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "SmartBank";
    public string Audience { get; set; } = "SmartBank.Clients";
    /// <summary>At least 32 characters. Keep it in user-secrets / env vars, never in git.</summary>
    public string SigningKey { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}

/// <summary>Custom claim names (short, stable, read by CurrentUser in the API).</summary>
public static class SmartBankClaims
{
    public const string UserId = "sub";
    public const string Username = "unique_name";
    public const string Role = "role";
    public const string CustomerId = "customer_id";
    public const string FullName = "full_name";
}

public class BCryptPasswordHasher : IPasswordHasher
{
    private const int WorkFactor = 11;   // matches the seed hashes ($2a$11$...)
    public string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password, WorkFactor);

    public bool Verify(string password, string hash)
    {
        try { return BCrypt.Net.BCrypt.Verify(password, hash); }
        catch (BCrypt.Net.SaltParseException) { return false; }
    }
}

public class JwtTokenService : ITokenService
{
    private readonly JwtOptions _options;
    private readonly IClock _clock;

    public JwtTokenService(IOptions<JwtOptions> options, IClock clock)
    {
        _options = options.Value;
        _clock = clock;
        if (Encoding.UTF8.GetByteCount(_options.SigningKey) < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes.");
    }

    public int RefreshTokenDays => _options.RefreshTokenDays;

    public (string Token, DateTime ExpiresAt) CreateAccessToken(User user, long? customerId, string? fullName)
    {
        var claims = new List<Claim>
        {
            new(SmartBankClaims.UserId, user.Id.ToString()),
            new(SmartBankClaims.Username, user.Username),
            new(SmartBankClaims.Role, user.Role),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        if (customerId.HasValue) claims.Add(new Claim(SmartBankClaims.CustomerId, customerId.Value.ToString()));
        if (!string.IsNullOrEmpty(fullName)) claims.Add(new Claim(SmartBankClaims.FullName, fullName));

        var expiresUtc = DateTime.UtcNow.AddMinutes(_options.AccessTokenMinutes);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expiresUtc,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(token), _clock.Now.AddMinutes(_options.AccessTokenMinutes));
    }

    public string GenerateRefreshToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
}

/// <summary>
/// Development OTP sender: writes the code to the log.
/// Replace with an SMS gateway (e.g. a local Cambodian SMS provider or Twilio) in production.
/// </summary>
public class LoggingOtpSender : IOtpSender
{
    private readonly ILogger<LoggingOtpSender> _logger;
    public LoggingOtpSender(ILogger<LoggingOtpSender> logger) => _logger = logger;

    public Task SendAsync(long userId, string destination, string code, string purpose, CancellationToken ct = default)
    {
        _logger.LogWarning("[DEV OTP] {Purpose} code for user {UserId} ({Destination}): {Code}", purpose, userId, destination, code);
        return Task.CompletedTask;
    }
}

public class SystemClock : IClock
{
    public DateTime Now => DateTime.Now;
}
