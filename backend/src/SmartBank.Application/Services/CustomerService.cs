using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.EntityFrameworkCore;
using SmartBank.Application.Common;
using SmartBank.Application.DTOs;
using SmartBank.Application.Interfaces;
using SmartBank.Domain.Constants;
using SmartBank.Domain.Entities;

namespace SmartBank.Application.Services;

public interface ICustomerService
{
    Task<PagedResult<CustomerDto>> GetPagedAsync(CustomerQuery query, CancellationToken ct = default);
    Task<CustomerDto> GetByIdAsync(long id, CancellationToken ct = default);
    Task<CustomerDto> GetMeAsync(CancellationToken ct = default);
    Task<CustomerDto> CreateAsync(CreateCustomerRequest request, CancellationToken ct = default);
    Task<CustomerDto> UpdateAsync(long id, UpdateCustomerRequest request, CancellationToken ct = default);
    Task<CustomerDto> UpdateMeAsync(UpdateMyProfileRequest request, CancellationToken ct = default);
    Task DeleteAsync(long id, CancellationToken ct = default);
    Task<CustomerDto> DecideKycAsync(long id, KycDecisionRequest request, CancellationToken ct = default);
}

public class CustomerService : ICustomerService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly ICurrentUser _currentUser;
    private readonly IPasswordHasher _hasher;
    private readonly IAuditService _audit;
    private readonly IClock _clock;

    public CustomerService(IUnitOfWork uow, IMapper mapper, ICurrentUser currentUser,
        IPasswordHasher hasher, IAuditService audit, IClock clock)
    {
        _uow = uow;
        _mapper = mapper;
        _currentUser = currentUser;
        _hasher = hasher;
        _audit = audit;
        _clock = clock;
    }

    public async Task<PagedResult<CustomerDto>> GetPagedAsync(CustomerQuery query, CancellationToken ct = default)
    {
        var q = _uow.Customers.QueryNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim().ToUpper();
            q = q.Where(c => c.FullName.ToUpper().Contains(s) || c.Phone.Contains(s) || c.NationalId.Contains(s));
        }
        if (!string.IsNullOrWhiteSpace(query.KycStatus))
            q = q.Where(c => c.KycStatus == query.KycStatus);

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(c => c.Id)
            .Skip(query.Skip).Take(query.PageSize)
            .ProjectTo<CustomerDto>(_mapper.ConfigurationProvider)
            .ToListAsync(ct);

        return new PagedResult<CustomerDto> { Items = items, Page = query.Page, PageSize = query.PageSize, TotalCount = total };
    }

    public async Task<CustomerDto> GetByIdAsync(long id, CancellationToken ct = default) =>
        await _uow.Customers.QueryNoTracking().Where(c => c.Id == id)
            .ProjectTo<CustomerDto>(_mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(ct) ?? throw NotFoundException.For("Customer", id);

    public Task<CustomerDto> GetMeAsync(CancellationToken ct = default) =>
        GetByIdAsync(_currentUser.RequireCustomerId(), ct);

    public async Task<CustomerDto> CreateAsync(CreateCustomerRequest request, CancellationToken ct = default)
    {
        var nationalId = request.NationalId.Trim().ToUpperInvariant();
        if (await _uow.Customers.QueryNoTracking().AnyAsync(c => c.NationalId == nationalId, ct))
            throw new ConflictException("A customer with this national ID already exists.");
        if (await _uow.Customers.QueryNoTracking().AnyAsync(c => c.Phone == request.Phone, ct))
            throw new ConflictException("This phone number is already registered.");

        var customer = new Customer
        {
            FullName = request.FullName.Trim(),
            NationalId = nationalId,
            Phone = request.Phone.Trim(),
            Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim(),
            Address = request.Address?.Trim(),
            Dob = request.Dob.Date,
            KycStatus = KycStatus.Pending,
            CreatedAt = _clock.Now
        };

        if (!string.IsNullOrWhiteSpace(request.Username))
        {
            var username = request.Username.Trim().ToLowerInvariant();
            if (await _uow.Users.QueryNoTracking().AnyAsync(u => u.Username == username, ct))
                throw new ConflictException("Username is already taken.");
            customer.User = new User
            {
                Username = username,
                PasswordHash = _hasher.Hash(request.Password!),
                Role = Roles.Customer,
                CreatedAt = _clock.Now
            };
        }

        await _uow.Customers.AddAsync(customer, ct);
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync("CUSTOMER_CREATED", "CUSTOMER", customer.Id.ToString(), null,
            new { customer.FullName, customer.NationalId, customer.Phone }, ct);
        await _uow.SaveChangesAsync(ct);

        return await GetByIdAsync(customer.Id, ct);
    }

    public async Task<CustomerDto> UpdateAsync(long id, UpdateCustomerRequest request, CancellationToken ct = default)
    {
        var customer = await _uow.Customers.GetByIdAsync(id, ct) ?? throw NotFoundException.For("Customer", id);

        if (customer.Phone != request.Phone &&
            await _uow.Customers.QueryNoTracking().AnyAsync(c => c.Phone == request.Phone && c.Id != id, ct))
            throw new ConflictException("This phone number is already registered.");

        var old = new { customer.FullName, customer.Phone, customer.Email, customer.Address };
        customer.FullName = request.FullName.Trim();
        customer.Phone = request.Phone.Trim();
        customer.Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        customer.Address = request.Address?.Trim();
        customer.UpdatedAt = _clock.Now;

        await _audit.LogAsync("CUSTOMER_UPDATED", "CUSTOMER", id.ToString(), old,
            new { customer.FullName, customer.Phone, customer.Email, customer.Address }, ct);
        await _uow.SaveChangesAsync(ct);
        return await GetByIdAsync(id, ct);
    }

    public async Task<CustomerDto> UpdateMeAsync(UpdateMyProfileRequest request, CancellationToken ct = default)
    {
        var id = _currentUser.RequireCustomerId();
        var customer = await _uow.Customers.GetByIdAsync(id, ct) ?? throw NotFoundException.For("Customer", id);
        return await UpdateAsync(id, new UpdateCustomerRequest
        {
            FullName = customer.FullName,            // legal name changes need a branch visit
            Phone = request.Phone,
            Email = request.Email,
            Address = request.Address
        }, ct);
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        var customer = await _uow.Customers.Query().Include(c => c.User)
            .FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw NotFoundException.For("Customer", id);

        if (await _uow.Accounts.QueryNoTracking().AnyAsync(a => a.CustomerId == id, ct))
            throw new BusinessRuleException("Customer has accounts. Close the accounts instead of deleting the customer.", "HAS_ACCOUNTS");
        if (await _uow.Loans.QueryNoTracking().AnyAsync(l => l.CustomerId == id, ct))
            throw new BusinessRuleException("Customer has loan records and cannot be deleted.", "HAS_LOANS");

        await _audit.LogAsync("CUSTOMER_DELETED", "CUSTOMER", id.ToString(),
            new { customer.FullName, customer.NationalId }, null, ct);

        var user = customer.User;
        _uow.Customers.Remove(customer);
        if (user is not null) _uow.Users.Remove(user);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<CustomerDto> DecideKycAsync(long id, KycDecisionRequest request, CancellationToken ct = default)
    {
        var customer = await _uow.Customers.GetByIdAsync(id, ct) ?? throw NotFoundException.For("Customer", id);
        var old = customer.KycStatus;

        customer.KycStatus = request.Approve ? KycStatus.Verified : KycStatus.Rejected;
        customer.KycVerifiedBy = _currentUser.RequireUserId();
        customer.KycVerifiedAt = _clock.Now;
        customer.UpdatedAt = _clock.Now;

        await _audit.LogAsync(request.Approve ? "KYC_APPROVED" : "KYC_REJECTED", "CUSTOMER", id.ToString(),
            new { KycStatus = old }, new { customer.KycStatus, request.Note }, ct);
        await _uow.SaveChangesAsync(ct);
        return await GetByIdAsync(id, ct);
    }
}
