using Microsoft.EntityFrameworkCore;
using SmartBank.Application.DTOs;
using SmartBank.Application.Interfaces;
using SmartBank.Domain.Constants;
using SmartBank.Domain.Entities;

namespace SmartBank.Application.Services;

public interface IReportService
{
    Task<IReadOnlyList<DailyTransactionSummary>> DailyTransactionsAsync(DateTime date, CancellationToken ct = default);
    Task<IReadOnlyList<BranchDeposit>> BranchDepositsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<OverdueLoan>> OverdueLoansAsync(CancellationToken ct = default);
    Task<DashboardDto> DashboardAsync(CancellationToken ct = default);
}

public class ReportService : IReportService
{
    private readonly IUnitOfWork _uow;
    private readonly IClock _clock;

    public ReportService(IUnitOfWork uow, IClock clock)
    {
        _uow = uow;
        _clock = clock;
    }

    public async Task<IReadOnlyList<DailyTransactionSummary>> DailyTransactionsAsync(DateTime date, CancellationToken ct = default)
    {
        var d = date.Date;
        return await _uow.DailyTransactionSummaries.Where(s => s.TxnDate == d)
            .OrderBy(s => s.BranchCode).ThenBy(s => s.Currency).ThenBy(s => s.TxnType)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<BranchDeposit>> BranchDepositsAsync(CancellationToken ct = default) =>
        await _uow.BranchDeposits.OrderBy(b => b.BranchCode).ThenBy(b => b.Currency).ToListAsync(ct);

    public async Task<IReadOnlyList<OverdueLoan>> OverdueLoansAsync(CancellationToken ct = default) =>
        await _uow.OverdueLoans.OrderByDescending(o => o.DaysOverdue).ToListAsync(ct);

    public async Task<DashboardDto> DashboardAsync(CancellationToken ct = default)
    {
        var today = _clock.Today;
        var tomorrow = today.AddDays(1);

        var balances = await _uow.Accounts.QueryNoTracking()
            .Where(a => a.Status != AccountStatus.Closed)
            .GroupBy(a => a.Currency)
            .Select(g => new CurrencyAmountDto { Currency = g.Key, Amount = g.Sum(a => a.Balance) })
            .ToListAsync(ct);

        var todayTxns = _uow.Transactions.QueryNoTracking().Where(t => t.CreatedAt >= today && t.CreatedAt < tomorrow);
        var volume = await todayTxns
            .GroupBy(t => t.Account.Currency)
            .Select(g => new CurrencyAmountDto { Currency = g.Key, Amount = g.Sum(t => t.Amount) })
            .ToListAsync(ct);

        return new DashboardDto
        {
            TotalCustomers = await _uow.Customers.QueryNoTracking().CountAsync(ct),
            PendingKyc = await _uow.Customers.QueryNoTracking().CountAsync(c => c.KycStatus == KycStatus.Pending, ct),
            ActiveAccounts = await _uow.Accounts.QueryNoTracking().CountAsync(a => a.Status == AccountStatus.Active, ct),
            TotalBalances = balances,
            TodayTransactionCount = await todayTxns.CountAsync(ct),
            TodayTransactionVolume = volume,
            PendingLoans = await _uow.Loans.QueryNoTracking().CountAsync(l => l.Status == LoanStatus.Pending, ct),
            ActiveLoans = await _uow.Loans.QueryNoTracking().CountAsync(l => l.Status == LoanStatus.Active, ct),
            OverdueLoans = await _uow.OverdueLoans.CountAsync(ct)
        };
    }
}
