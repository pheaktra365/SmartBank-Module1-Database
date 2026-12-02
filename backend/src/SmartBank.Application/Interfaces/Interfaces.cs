using SmartBank.Application.DTOs;
using SmartBank.Domain.Entities;

namespace SmartBank.Application.Interfaces;

public interface ICurrentUser
{
    long? UserId { get; }
    string? Username { get; }
    string? Role { get; }
    long? CustomerId { get; }
    string? IpAddress { get; }
    bool IsAuthenticated { get; }
    bool IsStaff { get; }
    bool IsCustomer { get; }
}

public interface IClock
{
    /// <summary>Local server time (keep API and Oracle in the same time zone).</summary>
    DateTime Now { get; }
    DateTime Today => Now.Date;
}

public interface IRepository<T> where T : class
{
    IQueryable<T> Query();
    IQueryable<T> QueryNoTracking();
    Task<T?> GetByIdAsync(long id, CancellationToken ct = default);
    Task AddAsync(T entity, CancellationToken ct = default);
    void Remove(T entity);
}

public interface IUnitOfWork
{
    IRepository<User> Users { get; }
    IRepository<Customer> Customers { get; }
    IRepository<Branch> Branches { get; }
    IRepository<Account> Accounts { get; }
    IRepository<Transaction> Transactions { get; }
    IRepository<Transfer> Transfers { get; }
    IRepository<Loan> Loans { get; }
    IRepository<LoanRepayment> LoanRepayments { get; }
    IRepository<Beneficiary> Beneficiaries { get; }
    IRepository<AuditLog> AuditLogs { get; }
    IRepository<RefreshToken> RefreshTokens { get; }
    IRepository<OtpCode> OtpCodes { get; }

    IQueryable<DailyTransactionSummary> DailyTransactionSummaries { get; }
    IQueryable<BranchDeposit> BranchDeposits { get; }
    IQueryable<OverdueLoan> OverdueLoans { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public sealed record CashProcResult(long TransactionId, string ReferenceNo, decimal BalanceAfter);
public sealed record TransferProcResult(long TransferId, string ReferenceNo);

/// <summary>
/// Wraps the Oracle stored procedures. All money movement goes through here so
/// that locking, ledger rows and audit logging happen atomically inside the DB.
/// Business errors (ORA-20001..20099) surface as BusinessRuleException / NotFoundException.
/// </summary>
public interface IBankingProcedures
{
    Task<CashProcResult> DepositAsync(string accountNo, decimal amount, string? description, long userId, string? ip, CancellationToken ct = default);
    Task<CashProcResult> WithdrawAsync(string accountNo, decimal amount, string? description, long userId, string? ip, CancellationToken ct = default);
    Task<TransferProcResult> TransferAsync(string fromAccountNo, string toAccountNo, decimal amount, decimal fee, string? description, long userId, string? ip, CancellationToken ct = default);
    Task GenerateLoanScheduleAsync(long loanId, CancellationToken ct = default);
    Task ApproveLoanAsync(long loanId, long userId, string? ip, CancellationToken ct = default);
    Task<string> RepayLoanAsync(long loanId, decimal amount, long userId, string? ip, CancellationToken ct = default);
    Task<string> GenerateAccountNoAsync(long branchId, CancellationToken ct = default);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}

public interface ITokenService
{
    (string Token, DateTime ExpiresAt) CreateAccessToken(User user, long? customerId, string? fullName);
    string GenerateRefreshToken();
    int RefreshTokenDays { get; }
}

public interface IOtpSender
{
    Task SendAsync(long userId, string destination, string code, string purpose, CancellationToken ct = default);
}

public interface IStatementExporter
{
    byte[] ToPdf(StatementData data);
    byte[] ToExcel(StatementData data);
}

public interface IAuditService
{
    /// <summary>Queues an audit row; it is saved with the caller's next SaveChangesAsync.</summary>
    Task LogAsync(string action, string entity, string? entityId, object? oldValue = null, object? newValue = null, CancellationToken ct = default);
}
