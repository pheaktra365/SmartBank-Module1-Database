using Microsoft.EntityFrameworkCore;
using SmartBank.Application.Common;
using SmartBank.Application.DTOs;
using SmartBank.Application.Interfaces;
using SmartBank.Domain.Entities;

namespace SmartBank.Application.Services;

public interface IBeneficiaryService
{
    Task<IReadOnlyList<BeneficiaryDto>> GetMineAsync(CancellationToken ct = default);
    Task<BeneficiaryDto> AddAsync(CreateBeneficiaryRequest request, CancellationToken ct = default);
    Task DeleteAsync(long id, CancellationToken ct = default);
}

public class BeneficiaryService : IBeneficiaryService
{
    private readonly IUnitOfWork _uow;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;
    private readonly IClock _clock;

    public BeneficiaryService(IUnitOfWork uow, ICurrentUser currentUser, IAuditService audit, IClock clock)
    {
        _uow = uow;
        _currentUser = currentUser;
        _audit = audit;
        _clock = clock;
    }

    public async Task<IReadOnlyList<BeneficiaryDto>> GetMineAsync(CancellationToken ct = default)
    {
        var customerId = _currentUser.RequireCustomerId();
        var rows = await (from b in _uow.Beneficiaries.QueryNoTracking()
                          join a in _uow.Accounts.QueryNoTracking() on b.AccountNo equals a.AccountNo
                          where b.CustomerId == customerId
                          orderby b.Nickname
                          select new { b, a.Currency, a.Customer.FullName }).ToListAsync(ct);

        return rows.Select(x => new BeneficiaryDto
        {
            Id = x.b.Id,
            AccountNo = x.b.AccountNo,
            Nickname = x.b.Nickname,
            AccountName = Masking.Name(x.FullName),
            Currency = x.Currency,
            CreatedAt = x.b.CreatedAt
        }).ToList();
    }

    public async Task<BeneficiaryDto> AddAsync(CreateBeneficiaryRequest request, CancellationToken ct = default)
    {
        var customerId = _currentUser.RequireCustomerId();
        var account = await _uow.Accounts.QueryNoTracking().Include(a => a.Customer)
            .FirstOrDefaultAsync(a => a.AccountNo == request.AccountNo, ct)
            ?? throw NotFoundException.For("Account", request.AccountNo);

        if (account.CustomerId == customerId)
            throw new BusinessRuleException("You cannot add your own account as a beneficiary.", "OWN_ACCOUNT");
        if (await _uow.Beneficiaries.QueryNoTracking().AnyAsync(b => b.CustomerId == customerId && b.AccountNo == request.AccountNo, ct))
            throw new ConflictException("This beneficiary already exists.");

        var entity = new Beneficiary
        {
            CustomerId = customerId,
            AccountNo = request.AccountNo,
            Nickname = request.Nickname.Trim(),
            CreatedAt = _clock.Now
        };
        await _uow.Beneficiaries.AddAsync(entity, ct);
        await _uow.SaveChangesAsync(ct);
        await _audit.LogAsync("BENEFICIARY_ADDED", "BENEFICIARY", entity.Id.ToString(), null,
            new { entity.AccountNo, entity.Nickname }, ct);
        await _uow.SaveChangesAsync(ct);

        return new BeneficiaryDto
        {
            Id = entity.Id, AccountNo = entity.AccountNo, Nickname = entity.Nickname,
            AccountName = Masking.Name(account.Customer.FullName), Currency = account.Currency, CreatedAt = entity.CreatedAt
        };
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        var customerId = _currentUser.RequireCustomerId();
        var entity = await _uow.Beneficiaries.Query().FirstOrDefaultAsync(b => b.Id == id && b.CustomerId == customerId, ct)
                     ?? throw NotFoundException.For("Beneficiary", id);
        _uow.Beneficiaries.Remove(entity);
        await _audit.LogAsync("BENEFICIARY_DELETED", "BENEFICIARY", id.ToString(),
            new { entity.AccountNo, entity.Nickname }, null, ct);
        await _uow.SaveChangesAsync(ct);
    }
}
