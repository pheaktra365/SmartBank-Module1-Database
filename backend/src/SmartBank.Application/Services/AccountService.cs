using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.EntityFrameworkCore;
using SmartBank.Application.Common;
using SmartBank.Application.DTOs;
using SmartBank.Application.Interfaces;
using SmartBank.Domain.Constants;
using SmartBank.Domain.Entities;

namespace SmartBank.Application.Services;

public interface IAccountService
{
    Task<AccountDto> OpenAsync(OpenAccountRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<AccountDto>> GetMineAsync(CancellationToken ct = default);
    Task<IReadOnlyList<AccountDto>> GetByCustomerAsync(long customerId, CancellationToken ct = default);
    Task<AccountDto> GetByAccountNoAsync(string accountNo, CancellationToken ct = default);
    Task<AccountDto> FreezeAsync(string accountNo, AccountStatusRequest request, CancellationToken ct = default);
    Task<AccountDto> UnfreezeAsync(string accountNo, AccountStatusRequest request, CancellationToken ct = default);
    Task<AccountDto> CloseAsync(string accountNo, AccountStatusRequest request, CancellationToken ct = default);
    Task<AccountDto> UpdateLimitAsync(string accountNo, UpdateLimitRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<BranchDto>> GetBranchesAsync(CancellationToken ct = default);
}

public class AccountService : IAccountService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly ICurrentUser _currentUser;
    private readonly IBankingProcedures _procedures;
    private readonly IAuditService _audit;
    private readonly IClock _clock;

    public AccountService(IUnitOfWork uow, IMapper mapper, ICurrentUser currentUser,
        IBankingProcedures procedures, IAuditService audit, IClock clock)
    {
        _uow = uow;
        _mapper = mapper;
        _currentUser = currentUser;
        _procedures = procedures;
        _audit = audit;
        _clock = clock;
    }

    public async Task<AccountDto> OpenAsync(OpenAccountRequest request, CancellationToken ct = default)
    {
        long customerId;
        if (_currentUser.IsStaff)
            customerId = request.CustomerId ?? throw new BusinessRuleException("CustomerId is required.", "CUSTOMER_REQUIRED");
        else
            customerId = _currentUser.RequireCustomerId();

        var customer = await _uow.Customers.GetByIdAsync(customerId, ct) ?? throw NotFoundException.For("Customer", customerId);
        if (customer.KycStatus != KycStatus.Verified)
            throw new BusinessRuleException("KYC must be verified before opening an account.", "KYC_NOT_VERIFIED");

        if (!await _uow.Branches.QueryNoTracking().AnyAsync(b => b.Id == request.BranchId, ct))
            throw NotFoundException.For("Branch", request.BranchId);

        // Customers may not raise their own limit above the default
        var defaultLimit = request.Currency == Currencies.Khr ? 20_000_000m : 5_000m;
        var limit = _currentUser.IsStaff && request.DailyTransferLimit.HasValue
            ? request.DailyTransferLimit.Value
            : Math.Min(request.DailyTransferLimit ?? defaultLimit, defaultLimit);

        var account = new Account
        {
            AccountNo = await _procedures.GenerateAccountNoAsync(request.BranchId, ct),
            CustomerId = customerId,
            BranchId = request.BranchId,
            AccountType = request.AccountType,
            Currency = request.Currency,
            Balance = 0m,
            DailyTransferLimit = limit,
            Status = AccountStatus.Active,
            OpenedAt = _clock.Now
        };

        await _uow.Accounts.AddAsync(account, ct);
        await _uow.SaveChangesAsync(ct);   // TRG_ACCOUNTS_AUDIT writes ACCOUNT_OPENED
        return await GetByAccountNoAsync(account.AccountNo, ct);
    }

    public async Task<IReadOnlyList<AccountDto>> GetMineAsync(CancellationToken ct = default) =>
        await GetByCustomerInternalAsync(_currentUser.RequireCustomerId(), ct);

    public async Task<IReadOnlyList<AccountDto>> GetByCustomerAsync(long customerId, CancellationToken ct = default)
    {
        if (!await _uow.Customers.QueryNoTracking().AnyAsync(c => c.Id == customerId, ct))
            throw NotFoundException.For("Customer", customerId);
        return await GetByCustomerInternalAsync(customerId, ct);
    }

    public async Task<AccountDto> GetByAccountNoAsync(string accountNo, CancellationToken ct = default)
    {
        var dto = await _uow.Accounts.QueryNoTracking().Where(a => a.AccountNo == accountNo)
            .ProjectTo<AccountDto>(_mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(ct) ?? throw NotFoundException.For("Account", accountNo);

        if (!_currentUser.IsStaff && dto.CustomerId != _currentUser.CustomerId)
            throw NotFoundException.For("Account", accountNo);
        return dto;
    }

    public Task<AccountDto> FreezeAsync(string accountNo, AccountStatusRequest request, CancellationToken ct = default) =>
        ChangeStatusAsync(accountNo, AccountStatus.Frozen, request.Reason, ct, a =>
        {
            if (a.Status != AccountStatus.Active)
                throw new BusinessRuleException($"Only ACTIVE accounts can be frozen (current: {a.Status}).", "INVALID_STATUS");
        });

    public Task<AccountDto> UnfreezeAsync(string accountNo, AccountStatusRequest request, CancellationToken ct = default) =>
        ChangeStatusAsync(accountNo, AccountStatus.Active, request.Reason, ct, a =>
        {
            if (a.Status != AccountStatus.Frozen)
                throw new BusinessRuleException($"Only FROZEN accounts can be unfrozen (current: {a.Status}).", "INVALID_STATUS");
        });

    public Task<AccountDto> CloseAsync(string accountNo, AccountStatusRequest request, CancellationToken ct = default) =>
        ChangeStatusAsync(accountNo, AccountStatus.Closed, request.Reason, ct, a =>
        {
            if (a.Status == AccountStatus.Closed)
                throw new BusinessRuleException("Account is already closed.", "INVALID_STATUS");
            if (a.Balance != 0)
                throw new BusinessRuleException("Withdraw or transfer the remaining balance before closing.", "BALANCE_NOT_ZERO");
            a.ClosedAt = _clock.Now;
        }, extraCheck: async a =>
        {
            var hasActiveLoan = await _uow.Loans.QueryNoTracking().AnyAsync(l => l.AccountId == a.Id &&
                (l.Status == LoanStatus.Active || l.Status == LoanStatus.Pending || l.Status == LoanStatus.Defaulted), ct);
            if (hasActiveLoan)
                throw new BusinessRuleException("Account is linked to an open loan.", "HAS_OPEN_LOAN");
        });

    public async Task<AccountDto> UpdateLimitAsync(string accountNo, UpdateLimitRequest request, CancellationToken ct = default)
    {
        var account = await _uow.Accounts.Query().FirstOrDefaultAsync(a => a.AccountNo == accountNo, ct)
                      ?? throw NotFoundException.For("Account", accountNo);
        var old = account.DailyTransferLimit;
        account.DailyTransferLimit = request.DailyTransferLimit;
        await _audit.LogAsync("TRANSFER_LIMIT_CHANGED", "ACCOUNT", account.Id.ToString(),
            new { DailyTransferLimit = old }, new { account.DailyTransferLimit }, ct);
        await _uow.SaveChangesAsync(ct);
        return await GetByAccountNoAsync(accountNo, ct);
    }

    public async Task<IReadOnlyList<BranchDto>> GetBranchesAsync(CancellationToken ct = default) =>
        await _uow.Branches.QueryNoTracking().OrderBy(b => b.BranchCode)
            .ProjectTo<BranchDto>(_mapper.ConfigurationProvider).ToListAsync(ct);

    // ------------------------------------------------------------------
    private async Task<IReadOnlyList<AccountDto>> GetByCustomerInternalAsync(long customerId, CancellationToken ct) =>
        await _uow.Accounts.QueryNoTracking()
            .Where(a => a.CustomerId == customerId)
            .OrderBy(a => a.Status == AccountStatus.Closed ? 1 : 0).ThenBy(a => a.Id)
            .ProjectTo<AccountDto>(_mapper.ConfigurationProvider)
            .ToListAsync(ct);

    private async Task<AccountDto> ChangeStatusAsync(string accountNo, string newStatus, string? reason,
        CancellationToken ct, Action<Account> validate, Func<Account, Task>? extraCheck = null)
    {
        var account = await _uow.Accounts.Query().FirstOrDefaultAsync(a => a.AccountNo == accountNo, ct)
                      ?? throw NotFoundException.For("Account", accountNo);

        if (extraCheck is not null) await extraCheck(account);
        validate(account);

        var old = account.Status;
        account.Status = newStatus;
        // The DB trigger logs the status change; this row adds the reason.
        await _audit.LogAsync($"ACCOUNT_{newStatus}", "ACCOUNT", account.Id.ToString(),
            new { Status = old }, new { Status = newStatus, Reason = reason }, ct);
        await _uow.SaveChangesAsync(ct);
        return await GetByAccountNoAsync(accountNo, ct);
    }
}
