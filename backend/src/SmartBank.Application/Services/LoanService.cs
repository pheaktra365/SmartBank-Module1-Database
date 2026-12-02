using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SmartBank.Application.Common;
using SmartBank.Application.DTOs;
using SmartBank.Application.Interfaces;
using SmartBank.Domain.Constants;
using SmartBank.Domain.Entities;

namespace SmartBank.Application.Services;

public interface ILoanService
{
    LoanPreviewDto Preview(LoanPreviewRequest request);
    Task<LoanDto> ApplyAsync(LoanApplicationRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<LoanDto>> GetMineAsync(CancellationToken ct = default);
    Task<PagedResult<LoanDto>> GetAllAsync(LoanQuery query, CancellationToken ct = default);
    Task<LoanDto> GetByIdAsync(long id, CancellationToken ct = default);
    Task<IReadOnlyList<RepaymentDto>> GetScheduleAsync(long id, CancellationToken ct = default);
    Task<LoanDto> ApproveAsync(long id, CancellationToken ct = default);
    Task<LoanDto> RejectAsync(long id, RejectLoanRequest request, CancellationToken ct = default);
    Task<RepayLoanResultDto> RepayAsync(long id, RepayLoanRequest request, CancellationToken ct = default);
}

public class LoanService : ILoanService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly ICurrentUser _currentUser;
    private readonly IBankingProcedures _procedures;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly LoanOptions _options;

    public LoanService(IUnitOfWork uow, IMapper mapper, ICurrentUser currentUser, IBankingProcedures procedures,
        IAuditService audit, IClock clock, IOptions<LoanOptions> options)
    {
        _uow = uow;
        _mapper = mapper;
        _currentUser = currentUser;
        _procedures = procedures;
        _audit = audit;
        _clock = clock;
        _options = options.Value;
    }

    public LoanPreviewDto Preview(LoanPreviewRequest request)
    {
        var rate = RateFor(request.LoanType);
        var schedule = LoanCalculator.Schedule(request.Principal, rate, request.TermMonths, _clock.Today);
        var totalInterest = schedule.Sum(s => s.InterestPart);
        return new LoanPreviewDto
        {
            InterestRate = rate,
            MonthlyInstallment = LoanCalculator.MonthlyInstallment(request.Principal, rate, request.TermMonths),
            TotalInterest = totalInterest,
            TotalPayment = request.Principal + totalInterest,
            Schedule = schedule
        };
    }

    public async Task<LoanDto> ApplyAsync(LoanApplicationRequest request, CancellationToken ct = default)
    {
        var customerId = _currentUser.RequireCustomerId();

        var customer = await _uow.Customers.GetByIdAsync(customerId, ct) ?? throw NotFoundException.For("Customer", customerId);
        if (customer.KycStatus != KycStatus.Verified)
            throw new BusinessRuleException("KYC must be verified before applying for a loan.", "KYC_NOT_VERIFIED");

        var account = await _uow.Accounts.QueryNoTracking().FirstOrDefaultAsync(a => a.AccountNo == request.AccountNo, ct)
                      ?? throw NotFoundException.For("Account", request.AccountNo);
        _currentUser.EnsureCanAccess(account);
        if (account.Status != AccountStatus.Active)
            throw new BusinessRuleException("The disbursement account must be active.", "ACCOUNT_NOT_ACTIVE");

        if (request.Principal < _options.MinPrincipal || request.Principal > _options.MaxPrincipal)
            throw new BusinessRuleException(
                $"Loan amount must be between {_options.MinPrincipal:N2} and {_options.MaxPrincipal:N2}.", "PRINCIPAL_OUT_OF_RANGE");

        var pending = await _uow.Loans.QueryNoTracking().CountAsync(l => l.CustomerId == customerId && l.Status == LoanStatus.Pending, ct);
        if (pending >= 2)
            throw new BusinessRuleException("You already have 2 applications waiting for review.", "TOO_MANY_PENDING");

        var loan = new Loan
        {
            CustomerId = customerId,
            AccountId = account.Id,
            LoanType = request.LoanType,
            Principal = request.Principal,
            InterestRate = RateFor(request.LoanType),
            TermMonths = request.TermMonths,
            Purpose = request.Purpose?.Trim(),
            Status = LoanStatus.Pending,
            CreatedAt = _clock.Now
        };
        await _uow.Loans.AddAsync(loan, ct);
        await _uow.SaveChangesAsync(ct);

        await _procedures.GenerateLoanScheduleAsync(loan.Id, ct);   // preview schedule + installment amount

        await _audit.LogAsync("LOAN_APPLIED", "LOAN", loan.Id.ToString(), null,
            new { loan.LoanType, loan.Principal, loan.InterestRate, loan.TermMonths }, ct);
        await _uow.SaveChangesAsync(ct);
        return await GetByIdAsync(loan.Id, ct);
    }

    public async Task<IReadOnlyList<LoanDto>> GetMineAsync(CancellationToken ct = default)
    {
        var customerId = _currentUser.RequireCustomerId();
        return await _uow.Loans.QueryNoTracking().Where(l => l.CustomerId == customerId)
            .OrderByDescending(l => l.CreatedAt)
            .ProjectTo<LoanDto>(_mapper.ConfigurationProvider).ToListAsync(ct);
    }

    public async Task<PagedResult<LoanDto>> GetAllAsync(LoanQuery query, CancellationToken ct = default)
    {
        var q = _uow.Loans.QueryNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Status)) q = q.Where(l => l.Status == query.Status);

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(l => l.CreatedAt)
            .Skip(query.Skip).Take(query.PageSize)
            .ProjectTo<LoanDto>(_mapper.ConfigurationProvider).ToListAsync(ct);
        return new PagedResult<LoanDto> { Items = items, Page = query.Page, PageSize = query.PageSize, TotalCount = total };
    }

    public async Task<LoanDto> GetByIdAsync(long id, CancellationToken ct = default)
    {
        var dto = await _uow.Loans.QueryNoTracking().Where(l => l.Id == id)
            .ProjectTo<LoanDto>(_mapper.ConfigurationProvider).FirstOrDefaultAsync(ct)
            ?? throw NotFoundException.For("Loan", id);
        if (!_currentUser.IsStaff && dto.CustomerId != _currentUser.CustomerId)
            throw NotFoundException.For("Loan", id);
        return dto;
    }

    public async Task<IReadOnlyList<RepaymentDto>> GetScheduleAsync(long id, CancellationToken ct = default)
    {
        await GetByIdAsync(id, ct);   // access check
        return await _uow.LoanRepayments.QueryNoTracking().Where(r => r.LoanId == id)
            .OrderBy(r => r.InstallmentNo)
            .ProjectTo<RepaymentDto>(_mapper.ConfigurationProvider).ToListAsync(ct);
    }

    public async Task<LoanDto> ApproveAsync(long id, CancellationToken ct = default)
    {
        var loan = await _uow.Loans.QueryNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct)
                   ?? throw NotFoundException.For("Loan", id);
        if (loan.Status != LoanStatus.Pending)
            throw new BusinessRuleException($"Only PENDING loans can be approved (current: {loan.Status}).", "INVALID_STATUS");

        // Activates, disburses and (re)builds the schedule in one DB transaction; also writes the audit row.
        await _procedures.ApproveLoanAsync(id, _currentUser.RequireUserId(), _currentUser.IpAddress, ct);
        return await GetByIdAsync(id, ct);
    }

    public async Task<LoanDto> RejectAsync(long id, RejectLoanRequest request, CancellationToken ct = default)
    {
        var loan = await _uow.Loans.GetByIdAsync(id, ct) ?? throw NotFoundException.For("Loan", id);
        if (loan.Status != LoanStatus.Pending)
            throw new BusinessRuleException($"Only PENDING loans can be rejected (current: {loan.Status}).", "INVALID_STATUS");

        loan.Status = LoanStatus.Rejected;
        loan.RejectionReason = request.Reason.Trim();
        loan.ApprovedBy = _currentUser.RequireUserId();
        loan.ApprovedAt = _clock.Now;

        await _audit.LogAsync("LOAN_REJECTED", "LOAN", id.ToString(),
            new { Status = LoanStatus.Pending }, new { loan.Status, loan.RejectionReason }, ct);
        await _uow.SaveChangesAsync(ct);
        return await GetByIdAsync(id, ct);
    }

    public async Task<RepayLoanResultDto> RepayAsync(long id, RepayLoanRequest request, CancellationToken ct = default)
    {
        var loan = await _uow.Loans.QueryNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct)
                   ?? throw NotFoundException.For("Loan", id);
        _currentUser.EnsureCanAccess(loan);
        if (loan.Status is not (LoanStatus.Active or LoanStatus.Defaulted))
            throw new BusinessRuleException($"Loan is {loan.Status} and cannot be repaid.", "INVALID_STATUS");

        var reference = await _procedures.RepayLoanAsync(id, request.Amount, _currentUser.RequireUserId(), _currentUser.IpAddress, ct);

        var updated = await _uow.Loans.QueryNoTracking().FirstAsync(l => l.Id == id, ct);
        return new RepayLoanResultDto
        {
            LoanId = id,
            ReferenceNo = reference,
            AmountPaid = request.Amount,
            OutstandingBalance = updated.OutstandingBalance,
            LoanStatus = updated.Status
        };
    }

    private decimal RateFor(string loanType) =>
        _options.Rates.TryGetValue(loanType, out var rate)
            ? rate
            : throw new BusinessRuleException($"No interest rate configured for {loanType}.", "NO_RATE");
}
