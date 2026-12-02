using System.Security.Cryptography;
using System.Text.Json;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SmartBank.Application.Common;
using SmartBank.Application.DTOs;
using SmartBank.Application.Interfaces;
using SmartBank.Domain.Constants;
using SmartBank.Domain.Entities;

namespace SmartBank.Application.Services;

public interface ITransferService
{
    Task<TransferInitResult> InitiateAsync(TransferRequest request, CancellationToken ct = default);
    Task<TransferResultDto> ConfirmAsync(ConfirmTransferRequest request, CancellationToken ct = default);
    Task<AccountLookupDto> LookupAsync(string accountNo, CancellationToken ct = default);
    Task<PagedResult<TransferResultDto>> GetHistoryAsync(PageQuery query, CancellationToken ct = default);
}

public class TransferService : ITransferService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly ICurrentUser _currentUser;
    private readonly IBankingProcedures _procedures;
    private readonly IOtpSender _otpSender;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly TransferOptions _options;

    public TransferService(IUnitOfWork uow, IMapper mapper, ICurrentUser currentUser, IBankingProcedures procedures,
        IOtpSender otpSender, IAuditService audit, IClock clock, IOptions<TransferOptions> options)
    {
        _uow = uow;
        _mapper = mapper;
        _currentUser = currentUser;
        _procedures = procedures;
        _otpSender = otpSender;
        _audit = audit;
        _clock = clock;
        _options = options.Value;
    }

    public async Task<TransferInitResult> InitiateAsync(TransferRequest request, CancellationToken ct = default)
    {
        var userId = _currentUser.RequireUserId();
        var (from, _) = await ValidateAsync(request, ct);

        var threshold = _options.OtpThreshold.TryGetValue(from.Currency, out var t) ? t : decimal.MaxValue;
        if (request.Amount < threshold)
            return new TransferInitResult { RequiresOtp = false, Transfer = await ExecuteAsync(request, userId, ct) };

        // Large transfer: park the request and send a one-time code
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var otp = new OtpCode
        {
            UserId = userId,
            Purpose = OtpPurpose.Transfer,
            CodeHash = Hashing.Sha256(code),
            Payload = JsonSerializer.Serialize(request),
            ExpiresAt = _clock.Now.AddMinutes(_options.OtpExpiryMinutes),
            CreatedAt = _clock.Now
        };
        await _uow.OtpCodes.AddAsync(otp, ct);
        await _uow.SaveChangesAsync(ct);

        var phone = from.Customer.Phone;
        await _otpSender.SendAsync(userId, phone, code, OtpPurpose.Transfer, ct);

        return new TransferInitResult
        {
            RequiresOtp = true,
            OtpRequestId = otp.Id,
            OtpExpiresAt = otp.ExpiresAt,
            OtpSentTo = Masking.AccountNo(phone)
        };
    }

    public async Task<TransferResultDto> ConfirmAsync(ConfirmTransferRequest request, CancellationToken ct = default)
    {
        var userId = _currentUser.RequireUserId();
        var otp = await _uow.OtpCodes.Query().FirstOrDefaultAsync(o =>
            o.Id == request.OtpRequestId && o.UserId == userId && o.Purpose == OtpPurpose.Transfer, ct)
            ?? throw NotFoundException.For("OTP request", request.OtpRequestId);

        if (otp.UsedAt is not null)
            throw new BusinessRuleException("This code has already been used. Please start the transfer again.", "OTP_USED");
        if (otp.ExpiresAt <= _clock.Now)
            throw new BusinessRuleException("The code has expired. Please start the transfer again.", "OTP_EXPIRED");

        if (!Hashing.FixedTimeEquals(otp.CodeHash, Hashing.Sha256(request.Code)))
        {
            otp.Attempts++;
            var left = _options.OtpMaxAttempts - otp.Attempts;
            if (left <= 0) otp.UsedAt = _clock.Now;   // burn the code
            await _audit.LogAsync("OTP_FAILED", "OTP", otp.Id.ToString(), null, new { otp.Attempts }, ct);
            await _uow.SaveChangesAsync(ct);
            throw new BusinessRuleException(left > 0
                ? $"Incorrect code. {left} attempt(s) left."
                : "Too many incorrect attempts. Please start the transfer again.", "OTP_INVALID");
        }

        otp.UsedAt = _clock.Now;   // consume before executing - prevents replay
        await _uow.SaveChangesAsync(ct);

        var payload = JsonSerializer.Deserialize<TransferRequest>(otp.Payload!)
                      ?? throw new BusinessRuleException("Pending transfer data is invalid.", "OTP_PAYLOAD");
        await ValidateAsync(payload, ct);   // balances may have changed since the OTP was sent
        return await ExecuteAsync(payload, userId, ct);
    }

    public async Task<AccountLookupDto> LookupAsync(string accountNo, CancellationToken ct = default)
    {
        var a = await _uow.Accounts.QueryNoTracking().Include(x => x.Customer)
            .FirstOrDefaultAsync(x => x.AccountNo == accountNo && x.Status == AccountStatus.Active, ct)
            ?? throw NotFoundException.For("Account", accountNo);
        return new AccountLookupDto { AccountNo = a.AccountNo, AccountName = Masking.Name(a.Customer.FullName), Currency = a.Currency };
    }

    public async Task<PagedResult<TransferResultDto>> GetHistoryAsync(PageQuery query, CancellationToken ct = default)
    {
        var customerId = _currentUser.RequireCustomerId();
        var q = _uow.Transfers.QueryNoTracking()
            .Where(t => t.FromAccount.CustomerId == customerId || t.ToAccount.CustomerId == customerId);

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
            .Skip(query.Skip).Take(query.PageSize)
            .ProjectTo<TransferResultDto>(_mapper.ConfigurationProvider)
            .ToListAsync(ct);
        return new PagedResult<TransferResultDto> { Items = items, Page = query.Page, PageSize = query.PageSize, TotalCount = total };
    }

    // ------------------------------------------------------------------
    /// <summary>
    /// Fast, friendly pre-checks. The stored procedure repeats every check under
    /// row locks, so these are for UX only - correctness lives in the database.
    /// </summary>
    private async Task<(Account From, Account To)> ValidateAsync(TransferRequest request, CancellationToken ct)
    {
        var from = await _uow.Accounts.QueryNoTracking().Include(a => a.Customer)
            .FirstOrDefaultAsync(a => a.AccountNo == request.FromAccountNo, ct)
            ?? throw NotFoundException.For("Account", request.FromAccountNo);
        _currentUser.EnsureCanAccess(from);

        var to = await _uow.Accounts.QueryNoTracking()
            .FirstOrDefaultAsync(a => a.AccountNo == request.ToAccountNo, ct)
            ?? throw NotFoundException.For("Account", request.ToAccountNo);

        if (from.Id == to.Id)
            throw new BusinessRuleException("Cannot transfer to the same account.", "SAME_ACCOUNT");
        if (from.Status != AccountStatus.Active)
            throw new BusinessRuleException($"Your account is {from.Status}.", "ACCOUNT_NOT_ACTIVE");
        if (to.Status != AccountStatus.Active)
            throw new BusinessRuleException("The destination account cannot receive transfers.", "ACCOUNT_NOT_ACTIVE");
        if (from.Currency != to.Currency)
            throw new BusinessRuleException($"Currency mismatch: {from.Currency} to {to.Currency}.", "CURRENCY_MISMATCH");

        var fee = FeeFor(from.Currency);
        if (from.Balance < request.Amount + fee)
            throw new BusinessRuleException("Insufficient funds.", "INSUFFICIENT_FUNDS");

        var today = _clock.Today;
        var sentToday = await _uow.Transfers.QueryNoTracking()
            .Where(t => t.FromAccountId == from.Id && t.Status == TransferStatus.Completed && t.CreatedAt >= today)
            .SumAsync(t => (decimal?)t.Amount, ct) ?? 0m;
        if (sentToday + request.Amount > from.DailyTransferLimit)
            throw new BusinessRuleException(
                $"Daily transfer limit of {from.DailyTransferLimit:N2} {from.Currency} exceeded (already sent {sentToday:N2}).",
                "DAILY_LIMIT_EXCEEDED");

        return (from, to);
    }

    private async Task<TransferResultDto> ExecuteAsync(TransferRequest request, long userId, CancellationToken ct)
    {
        var currency = await _uow.Accounts.QueryNoTracking()
            .Where(a => a.AccountNo == request.FromAccountNo).Select(a => a.Currency).FirstAsync(ct);

        var result = await _procedures.TransferAsync(request.FromAccountNo, request.ToAccountNo, request.Amount,
            FeeFor(currency), request.Description, userId, _currentUser.IpAddress, ct);

        await _audit.LogAsync("TRANSFER", "TRANSFER", result.TransferId.ToString(), null,
            new { request.FromAccountNo, request.ToAccountNo, request.Amount, result.ReferenceNo }, ct);
        await _uow.SaveChangesAsync(ct);

        return await _uow.Transfers.QueryNoTracking().Where(t => t.Id == result.TransferId)
            .ProjectTo<TransferResultDto>(_mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(ct)
            ?? new TransferResultDto
            {
                TransferId = result.TransferId, ReferenceNo = result.ReferenceNo,
                FromAccountNo = request.FromAccountNo, ToAccountNo = request.ToAccountNo,
                Amount = request.Amount, Fee = FeeFor(currency), Currency = currency,
                Status = TransferStatus.Completed, Description = request.Description, CreatedAt = _clock.Now
            };
    }

    private decimal FeeFor(string currency) => _options.Fee.TryGetValue(currency, out var f) ? f : 0m;
}
