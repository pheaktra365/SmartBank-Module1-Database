using SmartBank.Application.Common;
using SmartBank.Application.Interfaces;
using SmartBank.Domain.Entities;

namespace SmartBank.Application.Services;

internal static class Guard
{
    public static long RequireUserId(this ICurrentUser user) =>
        user.UserId ?? throw new UnauthorizedAppException("Authentication required.");

    public static long RequireCustomerId(this ICurrentUser user) =>
        user.CustomerId ?? throw new ForbiddenException("This action is only available to customers.");

    /// <summary>
    /// Customers may only touch their own accounts. We answer 404 instead of 403
    /// so account numbers of other customers cannot be probed.
    /// </summary>
    public static void EnsureCanAccess(this ICurrentUser user, Account account)
    {
        if (user.IsStaff) return;
        if (user.CustomerId is null || account.CustomerId != user.CustomerId)
            throw NotFoundException.For("Account", account.AccountNo);
    }

    public static void EnsureCanAccess(this ICurrentUser user, Loan loan)
    {
        if (user.IsStaff) return;
        if (user.CustomerId is null || loan.CustomerId != user.CustomerId)
            throw NotFoundException.For("Loan", loan.Id);
    }
}
