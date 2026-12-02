using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.EntityFrameworkCore;
using SmartBank.Application.Common;
using SmartBank.Application.DTOs;
using SmartBank.Application.Interfaces;
using SmartBank.Domain.Constants;

namespace SmartBank.Application.Services;

public interface ITransactionService
{
    Task<CashResultDto> DepositAsync(CashRequest request, CancellationToken ct = default);
    Task<CashResultDto> WithdrawAsync(CashRequest request, CancellationToken ct = default);
    Task<PagedResult<TransactionDto>> GetHistoryAsync(string accountNo, TransactionQuery query, CancellationToken ct = default);
    Task<FileResultDto> ExportStatementAsync(string accountNo, StatementQuery query, CancellationToken ct = default);
}

public class TransactionService : ITransactionService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly ICurrentUser _currentUser;
    private readonly IBankingProcedures _procedures;
    private readonly IStatementExporter _exporter;
    private readonly IAuditService _audit;
    private readonly IClock _clock;

    public TransactionService(IUnitOfWork uow, IMapper mapper, ICurrentUser currentUser, IBankingProcedures procedures,
        IStatementExporter exporter, IAuditService audit, IClock clock)
    {
        _uow = uow;
        _mapper = mapper;
        _currentUser = currentUser;
        _procedures = procedures;
        _exporter = exporter;
        _audit = audit;
        _clock = clock;
    }

    public async Task<CashResultDto> DepositAsync(CashRequest request, CancellationToken ct = default)
    {
        var userId = _currentUser.RequireUserId();
        var r = await _procedures.DepositAsync(request.AccountNo, request.Amount, request.Description, userId, _currentUser.IpAddress, ct);
        await LogAsync("DEPOSIT", request, r, ct);
        return ToDto(TxnTypes.Deposit, request, r);
    }

    public async Task<CashResultDto> WithdrawAsync(CashRequest request, CancellationToken ct = default)
    {
        var userId = _currentUser.RequireUserId();
        var r = await _procedures.WithdrawAsync(request.AccountNo, request.Amount, request.Description, userId, _currentUser.IpAddress, ct);
        await LogAsync("WITHDRAW", request, r, ct);
        return ToDto(TxnTypes.Withdraw, request, r);
    }

    public async Task<PagedResult<TransactionDto>> GetHistoryAsync(string accountNo, TransactionQuery query, CancellationToken ct = default)
    {
        var account = await _uow.Accounts.QueryNoTracking().FirstOrDefaultAsync(a => a.AccountNo == accountNo, ct)
                      ?? throw NotFoundException.For("Account", accountNo);
        _currentUser.EnsureCanAccess(account);

        var q = _uow.Transactions.QueryNoTracking().Where(t => t.AccountId == account.Id);
        if (query.From.HasValue) q = q.Where(t => t.CreatedAt >= query.From.Value.Date);
        if (query.To.HasValue)
        {
            var toExclusive = query.To.Value.Date.AddDays(1);
            q = q.Where(t => t.CreatedAt < toExclusive);
        }
        if (!string.IsNullOrEmpty(query.Type)) q = q.Where(t => t.TxnType == query.Type);

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
            .Skip(query.Skip).Take(query.PageSize)
            .ProjectTo<TransactionDto>(_mapper.ConfigurationProvider)
            .ToListAsync(ct);

        return new PagedResult<TransactionDto> { Items = items, Page = query.Page, PageSize = query.PageSize, TotalCount = total };
    }

    public async Task<FileResultDto> ExportStatementAsync(string accountNo, StatementQuery query, CancellationToken ct = default)
    {
        var account = await _uow.Accounts.QueryNoTracking()
            .Where(a => a.AccountNo == accountNo)
            .ProjectTo<AccountDto>(_mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(ct) ?? throw NotFoundException.For("Account", accountNo);
        if (!_currentUser.IsStaff && account.CustomerId != _currentUser.CustomerId)
            throw NotFoundException.For("Account", accountNo);

        var from = query.From.Date;
        var toExclusive = query.To.Date.AddDays(1);

        // Opening balance = balance after the last movement before the period
        var opening = await _uow.Transactions.QueryNoTracking()
            .Where(t => t.AccountId == account.Id && t.CreatedAt < from)
            .OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
            .Select(t => (decimal?)t.BalanceAfter)
            .FirstOrDefaultAsync(ct) ?? 0m;

        var txns = await _uow.Transactions.QueryNoTracking()
            .Where(t => t.AccountId == account.Id && t.CreatedAt >= from && t.CreatedAt < toExclusive)
            .OrderBy(t => t.CreatedAt).ThenBy(t => t.Id)
            .ProjectTo<TransactionDto>(_mapper.ConfigurationProvider)
            .ToListAsync(ct);

        var data = new StatementData
        {
            Account = account,
            From = from,
            To = query.To.Date,
            OpeningBalance = opening,
            ClosingBalance = txns.Count > 0 ? txns[^1].BalanceAfter : opening,
            TotalCredits = txns.Where(t => t.IsCredit).Sum(t => t.Amount),
            TotalDebits = txns.Where(t => !t.IsCredit).Sum(t => t.Amount),
            GeneratedAt = _clock.Now,
            Transactions = txns
        };

        var name = $"statement_{accountNo}_{from:yyyyMMdd}_{query.To:yyyyMMdd}";
        await _audit.LogAsync("STATEMENT_EXPORTED", "ACCOUNT", account.Id.ToString(), null,
            new { query.Format, From = from, To = query.To.Date }, ct);
        await _uow.SaveChangesAsync(ct);

        return query.Format == "xlsx"
            ? new FileResultDto(_exporter.ToExcel(data), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx")
            : new FileResultDto(_exporter.ToPdf(data), "application/pdf", name + ".pdf");
    }

    // ------------------------------------------------------------------
    private async Task LogAsync(string action, CashRequest req, CashProcResult r, CancellationToken ct)
    {
        await _audit.LogAsync(action, "TRANSACTION", r.TransactionId.ToString(), null,
            new { req.AccountNo, req.Amount, r.ReferenceNo, r.BalanceAfter }, ct);
        await _uow.SaveChangesAsync(ct);
    }

    private static CashResultDto ToDto(string type, CashRequest req, CashProcResult r) => new()
    {
        TransactionId = r.TransactionId,
        ReferenceNo = r.ReferenceNo,
        AccountNo = req.AccountNo,
        TxnType = type,
        Amount = req.Amount,
        BalanceAfter = r.BalanceAfter
    };
}
