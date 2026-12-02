using FluentValidation;
using SmartBank.Application.DTOs;
using SmartBank.Domain.Constants;

namespace SmartBank.Application.Validators;

internal static class Rules
{
    public const string PhonePattern = @"^0\d{8,9}$";                         // Cambodian mobile: 0XXXXXXXX(X)
    public const string AccountNoPattern = @"^\d{12}$";
    public const string UsernamePattern = @"^[a-zA-Z0-9._]{4,30}$";

    public static IRuleBuilderOptions<T, string> StrongPassword<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty()
            .MinimumLength(8).MaximumLength(64)
            .Matches("[A-Z]").WithMessage("Password must contain an uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain a lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain a digit.")
            .Matches("[^a-zA-Z0-9]").WithMessage("Password must contain a symbol.");

    public static IRuleBuilderOptions<T, decimal> Money<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.GreaterThan(0)
            .Must(v => decimal.Round(v, 2) == v).WithMessage("Amount can have at most 2 decimal places.")
            .LessThanOrEqualTo(9_999_999_999_999_999.99m);

    public static IRuleBuilderOptions<T, string> AccountNo<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().Matches(AccountNoPattern).WithMessage("Account number must be 12 digits.");

    public static bool BeAdult(DateTime dob) => dob.Date <= DateTime.Today.AddYears(-18) && dob.Year > 1900;
}

public class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.Username).NotEmpty().Matches(Rules.UsernamePattern)
            .WithMessage("Username must be 4-30 letters, digits, '.' or '_'.");
        RuleFor(x => x.Password).StrongPassword();
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NationalId).NotEmpty().Matches(@"^[A-Za-z0-9]{6,30}$");
        RuleFor(x => x.Phone).NotEmpty().Matches(Rules.PhonePattern).WithMessage("Invalid phone number.");
        RuleFor(x => x.Email).EmailAddress().MaximumLength(150).When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Address).MaximumLength(255);
        RuleFor(x => x.Dob).Must(Rules.BeAdult).WithMessage("Customer must be at least 18 years old.");
    }
}

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Username).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(64);
    }
}

public class RefreshRequestValidator : AbstractValidator<RefreshRequest>
{
    public RefreshRequestValidator() => RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(200);
}

public class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty();
        RuleFor(x => x.NewPassword).StrongPassword()
            .NotEqual(x => x.CurrentPassword).WithMessage("New password must differ from the current one.");
    }
}

public class CreateCustomerRequestValidator : AbstractValidator<CreateCustomerRequest>
{
    public CreateCustomerRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.NationalId).NotEmpty().Matches(@"^[A-Za-z0-9]{6,30}$");
        RuleFor(x => x.Phone).NotEmpty().Matches(Rules.PhonePattern).WithMessage("Invalid phone number.");
        RuleFor(x => x.Email).EmailAddress().MaximumLength(150).When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Address).MaximumLength(255);
        RuleFor(x => x.Dob).Must(Rules.BeAdult).WithMessage("Customer must be at least 18 years old.");
        When(x => !string.IsNullOrWhiteSpace(x.Username), () =>
        {
            RuleFor(x => x.Username!).Matches(Rules.UsernamePattern);
            RuleFor(x => x.Password!).StrongPassword();
        });
    }
}

public class UpdateCustomerRequestValidator : AbstractValidator<UpdateCustomerRequest>
{
    public UpdateCustomerRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Phone).NotEmpty().Matches(Rules.PhonePattern).WithMessage("Invalid phone number.");
        RuleFor(x => x.Email).EmailAddress().MaximumLength(150).When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Address).MaximumLength(255);
    }
}

public class UpdateMyProfileRequestValidator : AbstractValidator<UpdateMyProfileRequest>
{
    public UpdateMyProfileRequestValidator()
    {
        RuleFor(x => x.Phone).NotEmpty().Matches(Rules.PhonePattern).WithMessage("Invalid phone number.");
        RuleFor(x => x.Email).EmailAddress().MaximumLength(150).When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Address).MaximumLength(255);
    }
}

public class OpenAccountRequestValidator : AbstractValidator<OpenAccountRequest>
{
    public OpenAccountRequestValidator()
    {
        RuleFor(x => x.BranchId).GreaterThan(0);
        RuleFor(x => x.AccountType).Must(t => AccountTypes.All.Contains(t))
            .WithMessage("Account type must be SAVINGS or CURRENT.");
        RuleFor(x => x.Currency).Must(c => Currencies.All.Contains(c))
            .WithMessage("Currency must be USD or KHR.");
        RuleFor(x => x.DailyTransferLimit!.Value).GreaterThanOrEqualTo(0).When(x => x.DailyTransferLimit.HasValue);
    }
}

public class UpdateLimitRequestValidator : AbstractValidator<UpdateLimitRequest>
{
    public UpdateLimitRequestValidator() =>
        RuleFor(x => x.DailyTransferLimit).GreaterThanOrEqualTo(0)
            .Must(v => decimal.Round(v, 2) == v).WithMessage("At most 2 decimal places.");
}

public class CashRequestValidator : AbstractValidator<CashRequest>
{
    public CashRequestValidator()
    {
        RuleFor(x => x.AccountNo).AccountNo();
        RuleFor(x => x.Amount).Money();
        RuleFor(x => x.Description).MaximumLength(255);
    }
}

public class TransactionQueryValidator : AbstractValidator<TransactionQuery>
{
    public TransactionQueryValidator()
    {
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).When(x => x.From.HasValue && x.To.HasValue)
            .WithMessage("'To' must be on or after 'From'.");
        RuleFor(x => x.Type).Must(t => TxnTypes.All.Contains(t!)).When(x => !string.IsNullOrEmpty(x.Type))
            .WithMessage("Unknown transaction type.");
    }
}

public class StatementQueryValidator : AbstractValidator<StatementQuery>
{
    public StatementQueryValidator()
    {
        RuleFor(x => x.From).NotEmpty();
        RuleFor(x => x.To).NotEmpty().GreaterThanOrEqualTo(x => x.From);
        RuleFor(x => x).Must(x => (x.To - x.From).TotalDays <= 366)
            .WithMessage("A statement can cover at most one year.");
        RuleFor(x => x.Format).Must(f => f is "pdf" or "xlsx").WithMessage("Format must be 'pdf' or 'xlsx'.");
    }
}

public class TransferRequestValidator : AbstractValidator<TransferRequest>
{
    public TransferRequestValidator()
    {
        RuleFor(x => x.FromAccountNo).AccountNo();
        RuleFor(x => x.ToAccountNo).AccountNo()
            .NotEqual(x => x.FromAccountNo).WithMessage("Cannot transfer to the same account.");
        RuleFor(x => x.Amount).Money();
        RuleFor(x => x.Description).MaximumLength(255);
    }
}

public class ConfirmTransferRequestValidator : AbstractValidator<ConfirmTransferRequest>
{
    public ConfirmTransferRequestValidator()
    {
        RuleFor(x => x.OtpRequestId).GreaterThan(0);
        RuleFor(x => x.Code).NotEmpty().Matches(@"^\d{6}$").WithMessage("OTP must be 6 digits.");
    }
}

public class CreateBeneficiaryRequestValidator : AbstractValidator<CreateBeneficiaryRequest>
{
    public CreateBeneficiaryRequestValidator()
    {
        RuleFor(x => x.AccountNo).AccountNo();
        RuleFor(x => x.Nickname).NotEmpty().MaximumLength(50);
    }
}

public class LoanApplicationRequestValidator : AbstractValidator<LoanApplicationRequest>
{
    public LoanApplicationRequestValidator()
    {
        RuleFor(x => x.AccountNo).AccountNo();
        RuleFor(x => x.LoanType).Must(t => LoanTypes.All.Contains(t)).WithMessage("Unknown loan type.");
        RuleFor(x => x.Principal).Money();
        RuleFor(x => x.TermMonths).InclusiveBetween(1, 360);
        RuleFor(x => x.Purpose).MaximumLength(255);
    }
}

public class LoanPreviewRequestValidator : AbstractValidator<LoanPreviewRequest>
{
    public LoanPreviewRequestValidator()
    {
        RuleFor(x => x.LoanType).Must(t => LoanTypes.All.Contains(t)).WithMessage("Unknown loan type.");
        RuleFor(x => x.Principal).Money();
        RuleFor(x => x.TermMonths).InclusiveBetween(1, 360);
    }
}

public class RejectLoanRequestValidator : AbstractValidator<RejectLoanRequest>
{
    public RejectLoanRequestValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(255);
}

public class RepayLoanRequestValidator : AbstractValidator<RepayLoanRequest>
{
    public RepayLoanRequestValidator() => RuleFor(x => x.Amount).Money();
}
