using System.Security.Cryptography;
using System.Text;

namespace SmartBank.Application.Common;

public class PageQuery
{
    private int _page = 1;
    private int _pageSize = 20;

    public int Page { get => _page; set => _page = value < 1 ? 1 : value; }
    public int PageSize { get => _pageSize; set => _pageSize = value < 1 ? 20 : Math.Min(value, 100); }
    public int Skip => (Page - 1) * PageSize;
}

public class PagedResult<T>
{
    public IReadOnlyList<T> Items { get; init; } = Array.Empty<T>();
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalCount { get; init; }
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasNext => Page < TotalPages;
}

public static class Hashing
{
    /// <summary>SHA-256 hex - used for refresh tokens and OTP codes (never stored raw).</summary>
    public static string Sha256(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes);
    }

    public static bool FixedTimeEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}

public static class Masking
{
    /// <summary>"Chan Sreyneang" -> "Chan S*******" so recipients can be confirmed without leaking full names.</summary>
    public static string Name(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length <= 1) return fullName.Length <= 2 ? fullName : fullName[..2] + new string('*', fullName.Length - 2);
        return parts[0] + " " + string.Join(" ", parts.Skip(1).Select(p => p[0] + new string('*', p.Length - 1)));
    }

    public static string AccountNo(string accountNo) =>
        accountNo.Length <= 4 ? accountNo : new string('*', accountNo.Length - 4) + accountNo[^4..];
}

public class TransferOptions
{
    public const string Section = "Transfer";
    /// <summary>Transfers at or above this amount need an OTP, per currency.</summary>
    public Dictionary<string, decimal> OtpThreshold { get; set; } = new() { ["USD"] = 1000m, ["KHR"] = 4_000_000m };
    /// <summary>Flat fee per internal transfer, per currency.</summary>
    public Dictionary<string, decimal> Fee { get; set; } = new() { ["USD"] = 0m, ["KHR"] = 0m };
    public int OtpExpiryMinutes { get; set; } = 5;
    public int OtpMaxAttempts { get; set; } = 5;
}

public class LoanOptions
{
    public const string Section = "Loan";
    /// <summary>Annual interest rate (%) per loan type.</summary>
    public Dictionary<string, decimal> Rates { get; set; } = new()
    {
        ["PERSONAL"] = 12m, ["HOME"] = 8.5m, ["AUTO"] = 10m, ["BUSINESS"] = 12m, ["EDUCATION"] = 6m
    };
    public decimal MinPrincipal { get; set; } = 100m;
    public decimal MaxPrincipal { get; set; } = 500_000m;
}
