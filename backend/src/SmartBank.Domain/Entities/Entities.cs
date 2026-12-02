using SmartBank.Domain.Constants;

namespace SmartBank.Domain.Entities;

public class User
{
    public long Id { get; set; }
    public string Username { get; set; } = default!;
    public string PasswordHash { get; set; } = default!;
    public string Role { get; set; } = Roles.Customer;
    public string Status { get; set; } = UserStatus.Active;
    public int FailedLogins { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? UpdatedAt { get; set; }

    public Customer? Customer { get; set; }
}

public class Branch
{
    public long Id { get; set; }
    public string BranchCode { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public class Customer
{
    public long Id { get; set; }
    public long? UserId { get; set; }
    public string FullName { get; set; } = default!;
    public string NationalId { get; set; } = default!;
    public string Phone { get; set; } = default!;
    public string? Email { get; set; }
    public string? Address { get; set; }
    public DateTime Dob { get; set; }
    public string KycStatus { get; set; } = Constants.KycStatus.Pending;
    public long? KycVerifiedBy { get; set; }
    public DateTime? KycVerifiedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? UpdatedAt { get; set; }

    public User? User { get; set; }
    public ICollection<Account> Accounts { get; set; } = new List<Account>();
}

public class Account
{
    public long Id { get; set; }
    public string AccountNo { get; set; } = default!;
    public long CustomerId { get; set; }
    public long BranchId { get; set; }
    public string AccountType { get; set; } = AccountTypes.Savings;
    public string Currency { get; set; } = Currencies.Usd;
    public decimal Balance { get; set; }
    public decimal DailyTransferLimit { get; set; } = 5000m;
    public string Status { get; set; } = AccountStatus.Active;
    public DateTime OpenedAt { get; set; } = DateTime.Now;
    public DateTime? ClosedAt { get; set; }

    public Customer Customer { get; set; } = default!;
    public Branch Branch { get; set; } = default!;
}

public class Transaction
{
    public long Id { get; set; }
    public long AccountId { get; set; }
    public string TxnType { get; set; } = default!;
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public string ReferenceNo { get; set; } = default!;
    public string? Description { get; set; }
    public long? PerformedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public Account Account { get; set; } = default!;
}

public class Transfer
{
    public long Id { get; set; }
    public string ReferenceNo { get; set; } = default!;
    public long FromAccountId { get; set; }
    public long ToAccountId { get; set; }
    public decimal Amount { get; set; }
    public decimal Fee { get; set; }
    public string Currency { get; set; } = default!;
    public string? Description { get; set; }
    public string Status { get; set; } = TransferStatus.Pending;
    public string? FailureReason { get; set; }
    public long? InitiatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? CompletedAt { get; set; }

    public Account FromAccount { get; set; } = default!;
    public Account ToAccount { get; set; } = default!;
}

public class Loan
{
    public long Id { get; set; }
    public long CustomerId { get; set; }
    public long AccountId { get; set; }
    public string LoanType { get; set; } = default!;
    public decimal Principal { get; set; }
    public decimal InterestRate { get; set; }
    public int TermMonths { get; set; }
    public decimal? MonthlyInstallment { get; set; }
    public decimal? OutstandingBalance { get; set; }
    public string Status { get; set; } = LoanStatus.Pending;
    public string? Purpose { get; set; }
    public DateTime? StartDate { get; set; }
    public long? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? RejectionReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public Customer Customer { get; set; } = default!;
    public Account Account { get; set; } = default!;
    public ICollection<LoanRepayment> Repayments { get; set; } = new List<LoanRepayment>();
}

public class LoanRepayment
{
    public long Id { get; set; }
    public long LoanId { get; set; }
    public int InstallmentNo { get; set; }
    public DateTime DueDate { get; set; }
    public decimal PrincipalPart { get; set; }
    public decimal InterestPart { get; set; }
    public decimal AmountDue { get; set; }
    public decimal RemainingBalance { get; set; }
    public decimal AmountPaid { get; set; }
    public DateTime? PaidAt { get; set; }
    public string Status { get; set; } = RepaymentStatus.Pending;

    public Loan Loan { get; set; } = default!;
}

public class Beneficiary
{
    public long Id { get; set; }
    public long CustomerId { get; set; }
    public string AccountNo { get; set; } = default!;
    public string Nickname { get; set; } = default!;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public class AuditLog
{
    public long Id { get; set; }
    public long? UserId { get; set; }
    public string Action { get; set; } = default!;
    public string Entity { get; set; } = default!;
    public string? EntityId { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? Ip { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public class RefreshToken
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string TokenHash { get; set; } = default!;
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string? CreatedIp { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? ReplacedBy { get; set; }

    public User User { get; set; } = default!;
    public bool IsActive(DateTime nowUtc) => RevokedAt is null && ExpiresAt > nowUtc;
}

public class OtpCode
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string Purpose { get; set; } = default!;
    public string CodeHash { get; set; } = default!;
    public string? Payload { get; set; }
    public int Attempts { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

// ---- Read models mapped to the Oracle report views ----

public class DailyTransactionSummary
{
    public DateTime TxnDate { get; set; }
    public long BranchId { get; set; }
    public string BranchCode { get; set; } = default!;
    public string BranchName { get; set; } = default!;
    public string Currency { get; set; } = default!;
    public string TxnType { get; set; } = default!;
    public long TxnCount { get; set; }
    public decimal TotalAmount { get; set; }
}

public class BranchDeposit
{
    public long BranchId { get; set; }
    public string BranchCode { get; set; } = default!;
    public string BranchName { get; set; } = default!;
    public string Currency { get; set; } = default!;
    public long AccountCount { get; set; }
    public decimal TotalBalance { get; set; }
}

public class OverdueLoan
{
    public long LoanId { get; set; }
    public long CustomerId { get; set; }
    public string FullName { get; set; } = default!;
    public string Phone { get; set; } = default!;
    public string LoanType { get; set; } = default!;
    public decimal Principal { get; set; }
    public decimal? OutstandingBalance { get; set; }
    public string Currency { get; set; } = default!;
    public long OverdueInstallments { get; set; }
    public decimal OverdueAmount { get; set; }
    public DateTime OldestDueDate { get; set; }
    public decimal DaysOverdue { get; set; }
}
