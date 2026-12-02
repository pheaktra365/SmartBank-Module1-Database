using SmartBank.Application.Common;

namespace SmartBank.Application.DTOs;

// ============================ AUTH ============================
public class RegisterRequest
{
    public string Username { get; init; } = "";
    public string Password { get; init; } = "";
    public string FullName { get; init; } = "";
    public string NationalId { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? Email { get; init; }
    public string? Address { get; init; }
    public DateTime Dob { get; init; }
}

public class LoginRequest
{
    public string Username { get; init; } = "";
    public string Password { get; init; } = "";
}

public class RefreshRequest
{
    public string RefreshToken { get; init; } = "";
}

public class ChangePasswordRequest
{
    public string CurrentPassword { get; init; } = "";
    public string NewPassword { get; init; } = "";
}

public class UserInfoDto
{
    public long Id { get; init; }
    public string Username { get; init; } = "";
    public string Role { get; init; } = "";
    public long? CustomerId { get; init; }
    public string? FullName { get; init; }
    public string? KycStatus { get; init; }
}

public class AuthResponse
{
    public string AccessToken { get; init; } = "";
    public DateTime AccessTokenExpiresAt { get; init; }
    public string RefreshToken { get; init; } = "";
    public DateTime RefreshTokenExpiresAt { get; init; }
    public UserInfoDto User { get; init; } = new();
}

// ============================ CUSTOMERS ============================
public class CustomerDto
{
    public long Id { get; init; }
    public long? UserId { get; init; }
    public string? Username { get; init; }
    public string FullName { get; init; } = "";
    public string NationalId { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? Email { get; init; }
    public string? Address { get; init; }
    public DateTime Dob { get; init; }
    public string KycStatus { get; init; } = "";
    public DateTime? KycVerifiedAt { get; init; }
    public DateTime CreatedAt { get; init; }
}

public class CreateCustomerRequest
{
    public string FullName { get; init; } = "";
    public string NationalId { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? Email { get; init; }
    public string? Address { get; init; }
    public DateTime Dob { get; init; }
    /// <summary>Optional: also create a mobile-app login for this customer.</summary>
    public string? Username { get; init; }
    public string? Password { get; init; }
}

public class UpdateCustomerRequest
{
    public string FullName { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? Email { get; init; }
    public string? Address { get; init; }
}

public class UpdateMyProfileRequest
{
    public string Phone { get; init; } = "";
    public string? Email { get; init; }
    public string? Address { get; init; }
}

public class KycDecisionRequest
{
    public bool Approve { get; init; }
    public string? Note { get; init; }
}

public class CustomerQuery : PageQuery
{
    public string? Search { get; init; }
    public string? KycStatus { get; init; }
}

// ============================ ACCOUNTS ============================
public class AccountDto
{
    public long Id { get; init; }
    public string AccountNo { get; init; } = "";
    public long CustomerId { get; init; }
    public string CustomerName { get; init; } = "";
    public long BranchId { get; init; }
    public string BranchCode { get; init; } = "";
    public string BranchName { get; init; } = "";
    public string AccountType { get; init; } = "";
    public string Currency { get; init; } = "";
    public decimal Balance { get; init; }
    public decimal DailyTransferLimit { get; init; }
    public string Status { get; init; } = "";
    public DateTime OpenedAt { get; init; }
    public DateTime? ClosedAt { get; init; }
}

public class OpenAccountRequest
{
    /// <summary>Required for staff; ignored for customers (their own id is used).</summary>
    public long? CustomerId { get; init; }
    public long BranchId { get; init; }
    public string AccountType { get; init; } = "";
    public string Currency { get; init; } = "";
    public decimal? DailyTransferLimit { get; init; }
}

public class AccountStatusRequest
{
    public string? Reason { get; init; }
}

public class UpdateLimitRequest
{
    public decimal DailyTransferLimit { get; init; }
}

public class BranchDto
{
    public long Id { get; init; }
    public string BranchCode { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Address { get; init; }
    public string? Phone { get; init; }
}

// ============================ TRANSACTIONS ============================
public class TransactionDto
{
    public long Id { get; init; }
    public string AccountNo { get; init; } = "";
    public string TxnType { get; init; } = "";
    public decimal Amount { get; init; }
    public decimal BalanceAfter { get; init; }
    public string ReferenceNo { get; init; } = "";
    public string? Description { get; init; }
    public DateTime CreatedAt { get; init; }
    public bool IsCredit { get; init; }
}

public class CashRequest
{
    public string AccountNo { get; init; } = "";
    public decimal Amount { get; init; }
    public string? Description { get; init; }
}

public class CashResultDto
{
    public long TransactionId { get; init; }
    public string ReferenceNo { get; init; } = "";
    public string AccountNo { get; init; } = "";
    public string TxnType { get; init; } = "";
    public decimal Amount { get; init; }
    public decimal BalanceAfter { get; init; }
}

public class TransactionQuery : PageQuery
{
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
    public string? Type { get; init; }
}

public class StatementQuery
{
    public DateTime From { get; init; }
    public DateTime To { get; init; }
    /// <summary>"pdf" or "xlsx"</summary>
    public string Format { get; init; } = "pdf";
}

public class StatementData
{
    public AccountDto Account { get; init; } = new();
    public DateTime From { get; init; }
    public DateTime To { get; init; }
    public decimal OpeningBalance { get; init; }
    public decimal ClosingBalance { get; init; }
    public decimal TotalCredits { get; init; }
    public decimal TotalDebits { get; init; }
    public DateTime GeneratedAt { get; init; }
    public IReadOnlyList<TransactionDto> Transactions { get; init; } = Array.Empty<TransactionDto>();
}

public sealed record FileResultDto(byte[] Content, string ContentType, string FileName);

// ============================ TRANSFERS ============================
public class TransferRequest
{
    public string FromAccountNo { get; init; } = "";
    public string ToAccountNo { get; init; } = "";
    public decimal Amount { get; init; }
    public string? Description { get; init; }
}

public class ConfirmTransferRequest
{
    public long OtpRequestId { get; init; }
    public string Code { get; init; } = "";
}

public class TransferResultDto
{
    public long TransferId { get; init; }
    public string ReferenceNo { get; init; } = "";
    public string FromAccountNo { get; init; } = "";
    public string ToAccountNo { get; init; } = "";
    public string ToAccountName { get; init; } = "";
    public decimal Amount { get; init; }
    public decimal Fee { get; init; }
    public string Currency { get; init; } = "";
    public string Status { get; init; } = "";
    public string? Description { get; init; }
    public DateTime CreatedAt { get; init; }
}

public class TransferInitResult
{
    public bool RequiresOtp { get; init; }
    public long? OtpRequestId { get; init; }
    public DateTime? OtpExpiresAt { get; init; }
    /// <summary>Where the OTP was sent, masked (e.g. ******5678).</summary>
    public string? OtpSentTo { get; init; }
    public TransferResultDto? Transfer { get; init; }
}

public class AccountLookupDto
{
    public string AccountNo { get; init; } = "";
    public string AccountName { get; init; } = "";
    public string Currency { get; init; } = "";
}

// ============================ BENEFICIARIES ============================
public class BeneficiaryDto
{
    public long Id { get; init; }
    public string AccountNo { get; init; } = "";
    public string Nickname { get; init; } = "";
    public string AccountName { get; init; } = "";
    public string Currency { get; init; } = "";
    public DateTime CreatedAt { get; init; }
}

public class CreateBeneficiaryRequest
{
    public string AccountNo { get; init; } = "";
    public string Nickname { get; init; } = "";
}

// ============================ LOANS ============================
public class LoanApplicationRequest
{
    public string AccountNo { get; init; } = "";
    public string LoanType { get; init; } = "";
    public decimal Principal { get; init; }
    public int TermMonths { get; init; }
    public string? Purpose { get; init; }
}

public class LoanDto
{
    public long Id { get; init; }
    public long CustomerId { get; init; }
    public string CustomerName { get; init; } = "";
    public string AccountNo { get; init; } = "";
    public string Currency { get; init; } = "";
    public string LoanType { get; init; } = "";
    public decimal Principal { get; init; }
    public decimal InterestRate { get; init; }
    public int TermMonths { get; init; }
    public decimal? MonthlyInstallment { get; init; }
    public decimal? OutstandingBalance { get; init; }
    public string Status { get; init; } = "";
    public string? Purpose { get; init; }
    public DateTime? StartDate { get; init; }
    public DateTime? ApprovedAt { get; init; }
    public string? RejectionReason { get; init; }
    public DateTime CreatedAt { get; init; }
}

public class RepaymentDto
{
    public long Id { get; init; }
    public int InstallmentNo { get; init; }
    public DateTime DueDate { get; init; }
    public decimal PrincipalPart { get; init; }
    public decimal InterestPart { get; init; }
    public decimal AmountDue { get; init; }
    public decimal RemainingBalance { get; init; }
    public decimal AmountPaid { get; init; }
    public DateTime? PaidAt { get; init; }
    public string Status { get; init; } = "";
}

public class RejectLoanRequest
{
    public string Reason { get; init; } = "";
}

public class RepayLoanRequest
{
    public decimal Amount { get; init; }
}

public class RepayLoanResultDto
{
    public long LoanId { get; init; }
    public string ReferenceNo { get; init; } = "";
    public decimal AmountPaid { get; init; }
    public decimal? OutstandingBalance { get; init; }
    public string LoanStatus { get; init; } = "";
}

public class LoanPreviewRequest
{
    public string LoanType { get; init; } = "";
    public decimal Principal { get; init; }
    public int TermMonths { get; init; }
}

public class LoanPreviewDto
{
    public decimal InterestRate { get; init; }
    public decimal MonthlyInstallment { get; init; }
    public decimal TotalInterest { get; init; }
    public decimal TotalPayment { get; init; }
    public IReadOnlyList<RepaymentDto> Schedule { get; init; } = Array.Empty<RepaymentDto>();
}

public class LoanQuery : PageQuery
{
    public string? Status { get; init; }
}

// ============================ DASHBOARD ============================
public class CurrencyAmountDto
{
    public string Currency { get; init; } = "";
    public decimal Amount { get; init; }
}

public class DashboardDto
{
    public int TotalCustomers { get; init; }
    public int PendingKyc { get; init; }
    public int ActiveAccounts { get; init; }
    public IReadOnlyList<CurrencyAmountDto> TotalBalances { get; init; } = Array.Empty<CurrencyAmountDto>();
    public int TodayTransactionCount { get; init; }
    public IReadOnlyList<CurrencyAmountDto> TodayTransactionVolume { get; init; } = Array.Empty<CurrencyAmountDto>();
    public int PendingLoans { get; init; }
    public int ActiveLoans { get; init; }
    public int OverdueLoans { get; init; }
}
