using System.Data;
using Microsoft.EntityFrameworkCore;
using Oracle.ManagedDataAccess.Client;
using SmartBank.Application.Interfaces;
using SmartBank.Domain.Entities;

namespace SmartBank.Infrastructure.Persistence;

public class Repository<T> : IRepository<T> where T : class
{
    private readonly SmartBankDbContext _db;

    public Repository(SmartBankDbContext db) => _db = db;

    public IQueryable<T> Query() => _db.Set<T>();
    public IQueryable<T> QueryNoTracking() => _db.Set<T>().AsNoTracking();
    public async Task<T?> GetByIdAsync(long id, CancellationToken ct = default) => await _db.Set<T>().FindAsync(new object[] { id }, ct);
    public async Task AddAsync(T entity, CancellationToken ct = default) => await _db.Set<T>().AddAsync(entity, ct);
    public void Remove(T entity) => _db.Set<T>().Remove(entity);
}

public class UnitOfWork : IUnitOfWork
{
    private const string OracleProvider = "Oracle.EntityFrameworkCore";

    private readonly SmartBankDbContext _db;
    private readonly ICurrentUser _currentUser;
    private bool _contextSet;

    public UnitOfWork(SmartBankDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
        Users = new Repository<User>(db);
        Customers = new Repository<Customer>(db);
        Branches = new Repository<Branch>(db);
        Accounts = new Repository<Account>(db);
        Transactions = new Repository<Transaction>(db);
        Transfers = new Repository<Transfer>(db);
        Loans = new Repository<Loan>(db);
        LoanRepayments = new Repository<LoanRepayment>(db);
        Beneficiaries = new Repository<Beneficiary>(db);
        AuditLogs = new Repository<AuditLog>(db);
        RefreshTokens = new Repository<RefreshToken>(db);
        OtpCodes = new Repository<OtpCode>(db);
    }

    public IRepository<User> Users { get; }
    public IRepository<Customer> Customers { get; }
    public IRepository<Branch> Branches { get; }
    public IRepository<Account> Accounts { get; }
    public IRepository<Transaction> Transactions { get; }
    public IRepository<Transfer> Transfers { get; }
    public IRepository<Loan> Loans { get; }
    public IRepository<LoanRepayment> LoanRepayments { get; }
    public IRepository<Beneficiary> Beneficiaries { get; }
    public IRepository<AuditLog> AuditLogs { get; }
    public IRepository<RefreshToken> RefreshTokens { get; }
    public IRepository<OtpCode> OtpCodes { get; }

    public IQueryable<DailyTransactionSummary> DailyTransactionSummaries => _db.DailyTransactionSummaries.AsNoTracking();
    public IQueryable<BranchDeposit> BranchDeposits => _db.BranchDeposits.AsNoTracking();
    public IQueryable<OverdueLoan> OverdueLoans => _db.OverdueLoans.AsNoTracking();

    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        // Tell the DB who is acting, so TRG_ACCOUNTS_AUDIT records the right user/IP.
        // The connection is opened explicitly so the package state stays on the same session.
        if (!_contextSet && _db.Database.ProviderName == OracleProvider && _db.ChangeTracker.HasChanges())
        {
            await _db.Database.OpenConnectionAsync(ct);
            await _db.Database.ExecuteSqlRawAsync(
                "BEGIN pkg_app_context.set_context(:p_user_id, :p_ip); END;",
                new object[]
                {
                    new OracleParameter("p_user_id", OracleDbType.Int64) { Value = (object?)_currentUser.UserId ?? DBNull.Value },
                    new OracleParameter("p_ip", OracleDbType.Varchar2, 45) { Value = (object?)_currentUser.IpAddress ?? DBNull.Value }
                }, ct);
            _contextSet = true;
        }
        return await _db.SaveChangesAsync(ct);
    }
}
