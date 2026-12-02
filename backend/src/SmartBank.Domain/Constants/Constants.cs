namespace SmartBank.Domain.Constants;

// String constants match the CHECK constraints in the Oracle schema exactly.

public static class Roles
{
    public const string Admin = "ADMIN";
    public const string Teller = "TELLER";
    public const string Customer = "CUSTOMER";
    public const string Staff = Admin + "," + Teller;   // for [Authorize(Roles = Roles.Staff)]
    public static readonly string[] All = { Admin, Teller, Customer };
}

public static class UserStatus
{
    public const string Active = "ACTIVE";
    public const string Locked = "LOCKED";
    public const string Disabled = "DISABLED";
}

public static class KycStatus
{
    public const string Pending = "PENDING";
    public const string Verified = "VERIFIED";
    public const string Rejected = "REJECTED";
}

public static class AccountTypes
{
    public const string Savings = "SAVINGS";
    public const string Current = "CURRENT";
    public static readonly string[] All = { Savings, Current };
}

public static class Currencies
{
    public const string Usd = "USD";
    public const string Khr = "KHR";
    public static readonly string[] All = { Usd, Khr };
}

public static class AccountStatus
{
    public const string Active = "ACTIVE";
    public const string Frozen = "FROZEN";
    public const string Closed = "CLOSED";
}

public static class TxnTypes
{
    public const string Deposit = "DEPOSIT";
    public const string Withdraw = "WITHDRAW";
    public const string TransferIn = "TRANSFER_IN";
    public const string TransferOut = "TRANSFER_OUT";
    public const string Fee = "FEE";
    public const string LoanDisburse = "LOAN_DISBURSE";
    public const string LoanRepayment = "LOAN_REPAYMENT";
    public static readonly string[] All = { Deposit, Withdraw, TransferIn, TransferOut, Fee, LoanDisburse, LoanRepayment };
    public static readonly string[] Credits = { Deposit, TransferIn, LoanDisburse };
}

public static class TransferStatus
{
    public const string Pending = "PENDING";
    public const string Completed = "COMPLETED";
    public const string Failed = "FAILED";
    public const string Reversed = "REVERSED";
}

public static class LoanTypes
{
    public static readonly string[] All = { "PERSONAL", "HOME", "AUTO", "BUSINESS", "EDUCATION" };
}

public static class LoanStatus
{
    public const string Pending = "PENDING";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
    public const string Active = "ACTIVE";
    public const string Closed = "CLOSED";
    public const string Defaulted = "DEFAULTED";
}

public static class RepaymentStatus
{
    public const string Pending = "PENDING";
    public const string Partial = "PARTIAL";
    public const string Paid = "PAID";
    public const string Overdue = "OVERDUE";
}

public static class OtpPurpose
{
    public const string Transfer = "TRANSFER";
    public const string PasswordReset = "PASSWORD_RESET";
}
