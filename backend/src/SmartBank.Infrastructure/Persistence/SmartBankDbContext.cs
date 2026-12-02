using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartBank.Domain.Entities;

namespace SmartBank.Infrastructure.Persistence;

/// <summary>
/// Maps the existing Oracle schema created by database/02_tables.sql (database-first).
/// Do NOT run EF migrations against it - the SQL scripts are the source of truth.
/// Oracle stores unquoted identifiers in UPPER CASE, and EF quotes names, so every
/// table/column name is mapped explicitly to UPPER_SNAKE_CASE.
/// </summary>
public class SmartBankDbContext : DbContext
{
    public SmartBankDbContext(DbContextOptions<SmartBankDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<Transfer> Transfers => Set<Transfer>();
    public DbSet<Loan> Loans => Set<Loan>();
    public DbSet<LoanRepayment> LoanRepayments => Set<LoanRepayment>();
    public DbSet<Beneficiary> Beneficiaries => Set<Beneficiary>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<OtpCode> OtpCodes => Set<OtpCode>();

    public DbSet<DailyTransactionSummary> DailyTransactionSummaries => Set<DailyTransactionSummary>();
    public DbSet<BranchDeposit> BranchDeposits => Set<BranchDeposit>();
    public DbSet<OverdueLoan> OverdueLoans => Set<OverdueLoan>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        Table<User>(b, "USERS", "SEQ_USERS");
        Table<Customer>(b, "CUSTOMERS", "SEQ_CUSTOMERS");
        Table<Branch>(b, "BRANCHES", "SEQ_BRANCHES");
        Table<Account>(b, "ACCOUNTS", "SEQ_ACCOUNTS");
        Table<Transaction>(b, "TRANSACTIONS", "SEQ_TRANSACTIONS");
        Table<Transfer>(b, "TRANSFERS", "SEQ_TRANSFERS");
        Table<Loan>(b, "LOANS", "SEQ_LOANS");
        Table<LoanRepayment>(b, "LOAN_REPAYMENTS", "SEQ_LOAN_REPAYMENTS");
        Table<Beneficiary>(b, "BENEFICIARIES", "SEQ_BENEFICIARIES");
        Table<AuditLog>(b, "AUDIT_LOGS", "SEQ_AUDIT_LOGS");
        Table<RefreshToken>(b, "REFRESH_TOKENS", "SEQ_REFRESH_TOKENS");
        Table<OtpCode>(b, "OTP_CODES", "SEQ_OTP_CODES");

        // ---- Relationships ----
        b.Entity<User>().HasIndex(u => u.Username).IsUnique();

        b.Entity<Customer>(e =>
        {
            e.HasOne(c => c.User).WithOne(u => u.Customer)
                .HasForeignKey<Customer>(c => c.UserId).OnDelete(DeleteBehavior.Restrict);
            e.Property(c => c.Dob).HasColumnType("DATE");
        });

        b.Entity<Account>(e =>
        {
            e.HasIndex(a => a.AccountNo).IsUnique();
            e.HasOne(a => a.Customer).WithMany(c => c.Accounts).HasForeignKey(a => a.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(a => a.Branch).WithMany().HasForeignKey(a => a.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.Property(a => a.Balance).HasPrecision(18, 2);
            e.Property(a => a.DailyTransferLimit).HasPrecision(18, 2);
        });

        b.Entity<Transaction>(e =>
        {
            e.HasOne(t => t.Account).WithMany().HasForeignKey(t => t.AccountId).OnDelete(DeleteBehavior.Restrict);
            e.Property(t => t.Amount).HasPrecision(18, 2);
            e.Property(t => t.BalanceAfter).HasPrecision(18, 2);
        });

        b.Entity<Transfer>(e =>
        {
            e.HasOne(t => t.FromAccount).WithMany().HasForeignKey(t => t.FromAccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(t => t.ToAccount).WithMany().HasForeignKey(t => t.ToAccountId).OnDelete(DeleteBehavior.Restrict);
            e.Property(t => t.Amount).HasPrecision(18, 2);
            e.Property(t => t.Fee).HasPrecision(18, 2);
        });

        b.Entity<Loan>(e =>
        {
            e.HasOne(l => l.Customer).WithMany().HasForeignKey(l => l.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(l => l.Account).WithMany().HasForeignKey(l => l.AccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(l => l.Repayments).WithOne(r => r.Loan).HasForeignKey(r => r.LoanId).OnDelete(DeleteBehavior.Cascade);
            e.Property(l => l.Principal).HasPrecision(18, 2);
            e.Property(l => l.InterestRate).HasPrecision(5, 2);
            e.Property(l => l.MonthlyInstallment).HasPrecision(18, 2);
            e.Property(l => l.OutstandingBalance).HasPrecision(18, 2);
            e.Property(l => l.StartDate).HasColumnType("DATE");
        });

        b.Entity<LoanRepayment>(e =>
        {
            e.Property(r => r.DueDate).HasColumnType("DATE");
            e.Property(r => r.PrincipalPart).HasPrecision(18, 2);
            e.Property(r => r.InterestPart).HasPrecision(18, 2);
            e.Property(r => r.AmountDue).HasPrecision(18, 2);
            e.Property(r => r.RemainingBalance).HasPrecision(18, 2);
            e.Property(r => r.AmountPaid).HasPrecision(18, 2);
        });

        b.Entity<AuditLog>(e =>
        {
            e.Property(a => a.OldValue).HasColumnType("CLOB");
            e.Property(a => a.NewValue).HasColumnType("CLOB");
        });

        b.Entity<OtpCode>().Property(o => o.Payload).HasColumnType("CLOB");

        b.Entity<RefreshToken>(e =>
        {
            e.HasOne(t => t.User).WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // ---- Report views (read-only, keyless) ----
        b.Entity<DailyTransactionSummary>(e =>
        {
            e.HasNoKey().ToView("VW_DAILY_TRANSACTION_SUMMARY");
            e.Property(x => x.TxnDate).HasColumnType("DATE");
        });
        b.Entity<BranchDeposit>().HasNoKey().ToView("VW_BRANCH_DEPOSITS");
        b.Entity<OverdueLoan>(e =>
        {
            e.HasNoKey().ToView("VW_OVERDUE_LOANS");
            e.Property(x => x.OldestDueDate).HasColumnType("DATE");
        });

        // ---- Column naming: PascalCase property -> UPPER_SNAKE column ----
        foreach (var entity in b.Model.GetEntityTypes())
            foreach (var property in entity.GetProperties())
                property.SetColumnName(ToUpperSnake(property.Name));
    }

    private static void Table<T>(ModelBuilder b, string table, string sequence) where T : class =>
        b.Entity<T>(e =>
        {
            e.ToTable(table);
            e.HasKey("Id");
            // IDs come from the Oracle sequences via column DEFAULT; EF reads them back with RETURNING.
            e.Property<long>("Id").HasDefaultValueSql(sequence + ".NEXTVAL").ValueGeneratedOnAdd();
        });

    internal static string ToUpperSnake(string name)
    {
        var sb = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0 && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
                sb.Append('_');
            sb.Append(char.ToUpperInvariant(c));
        }
        return sb.ToString();
    }
}
