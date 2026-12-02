using SmartBank.Application.DTOs;

namespace SmartBank.Application.Services;

/// <summary>
/// Pure C# mirror of SP_GENERATE_LOAN_SCHEDULE (equal monthly installments).
/// Used for the "preview" calculator; the database procedure is the source of truth.
/// Rounding uses AwayFromZero to match Oracle ROUND().
/// </summary>
public static class LoanCalculator
{
    public static decimal MonthlyInstallment(decimal principal, decimal annualRatePercent, int months)
    {
        if (principal <= 0) throw new ArgumentOutOfRangeException(nameof(principal));
        if (months <= 0) throw new ArgumentOutOfRangeException(nameof(months));

        var r = annualRatePercent / 1200m;
        if (r == 0) return Round(principal / months);

        // (1 + r)^n computed in decimal to keep the same precision class as Oracle NUMBER
        var factor = 1m;
        for (var i = 0; i < months; i++) factor *= 1 + r;

        return Round(principal * r * factor / (factor - 1));   // == P*r / (1 - (1+r)^-n)
    }

    public static IReadOnlyList<RepaymentDto> Schedule(decimal principal, decimal annualRatePercent, int months, DateTime startDate)
    {
        var r = annualRatePercent / 1200m;
        var emi = MonthlyInstallment(principal, annualRatePercent, months);
        var remaining = principal;
        var rows = new List<RepaymentDto>(months);

        for (var i = 1; i <= months; i++)
        {
            var interest = Round(remaining * r);
            var principalPart = i == months ? remaining : Math.Min(emi - interest, remaining);
            remaining -= principalPart;

            rows.Add(new RepaymentDto
            {
                InstallmentNo = i,
                DueDate = startDate.Date.AddMonths(i),
                PrincipalPart = principalPart,
                InterestPart = interest,
                AmountDue = principalPart + interest,
                RemainingBalance = remaining,
                Status = "PENDING"
            });
        }
        return rows;
    }

    private static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
}
