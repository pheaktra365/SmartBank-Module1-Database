using System.Data;
using Microsoft.EntityFrameworkCore;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;
using SmartBank.Application.Common;
using SmartBank.Application.Interfaces;

namespace SmartBank.Infrastructure.Persistence;

/// <summary>Calls the PL/SQL procedures in database/03_plsql.sql with bound parameters.</summary>
public class BankingProcedures : IBankingProcedures
{
    private readonly SmartBankDbContext _db;

    public BankingProcedures(SmartBankDbContext db) => _db = db;

    public Task<CashProcResult> DepositAsync(string accountNo, decimal amount, string? description, long userId, string? ip, CancellationToken ct = default) =>
        CashAsync("SP_DEPOSIT", accountNo, amount, description, userId, ip, ct);

    public Task<CashProcResult> WithdrawAsync(string accountNo, decimal amount, string? description, long userId, string? ip, CancellationToken ct = default) =>
        CashAsync("SP_WITHDRAW", accountNo, amount, description, userId, ip, ct);

    public async Task<TransferProcResult> TransferAsync(string fromAccountNo, string toAccountNo, decimal amount, decimal fee,
        string? description, long userId, string? ip, CancellationToken ct = default)
    {
        await using var cmd = await CreateProcAsync("SP_TRANSFER_FUNDS", ct);
        In(cmd, "p_from_account_no", OracleDbType.Varchar2, fromAccountNo);
        In(cmd, "p_to_account_no", OracleDbType.Varchar2, toAccountNo);
        In(cmd, "p_amount", OracleDbType.Decimal, amount);
        In(cmd, "p_fee", OracleDbType.Decimal, fee);
        In(cmd, "p_description", OracleDbType.Varchar2, description);
        In(cmd, "p_user_id", OracleDbType.Int64, userId);
        In(cmd, "p_ip", OracleDbType.Varchar2, ip);
        var id = Out(cmd, "p_transfer_id", OracleDbType.Int64);
        var reference = Out(cmd, "p_reference_no", OracleDbType.Varchar2, 30);

        await ExecuteAsync(cmd, ct);
        return new TransferProcResult(ToLong(id), reference.Value.ToString()!);
    }

    public async Task GenerateLoanScheduleAsync(long loanId, CancellationToken ct = default)
    {
        await using var cmd = await CreateProcAsync("SP_GENERATE_LOAN_SCHEDULE", ct);
        In(cmd, "p_loan_id", OracleDbType.Int64, loanId);
        In(cmd, "p_commit", OracleDbType.Int32, 1);
        await ExecuteAsync(cmd, ct);
    }

    public async Task ApproveLoanAsync(long loanId, long userId, string? ip, CancellationToken ct = default)
    {
        await using var cmd = await CreateProcAsync("SP_APPROVE_LOAN", ct);
        In(cmd, "p_loan_id", OracleDbType.Int64, loanId);
        In(cmd, "p_user_id", OracleDbType.Int64, userId);
        In(cmd, "p_ip", OracleDbType.Varchar2, ip);
        await ExecuteAsync(cmd, ct);
    }

    public async Task<string> RepayLoanAsync(long loanId, decimal amount, long userId, string? ip, CancellationToken ct = default)
    {
        await using var cmd = await CreateProcAsync("SP_REPAY_LOAN", ct);
        In(cmd, "p_loan_id", OracleDbType.Int64, loanId);
        In(cmd, "p_amount", OracleDbType.Decimal, amount);
        In(cmd, "p_user_id", OracleDbType.Int64, userId);
        In(cmd, "p_ip", OracleDbType.Varchar2, ip);
        var reference = Out(cmd, "p_reference_no", OracleDbType.Varchar2, 30);
        await ExecuteAsync(cmd, ct);
        return reference.Value.ToString()!;
    }

    public async Task<string> GenerateAccountNoAsync(long branchId, CancellationToken ct = default)
    {
        await using var cmd = await CreateCommandAsync(ct);
        cmd.CommandText = "SELECT fn_generate_account_no(:p_branch_id) FROM dual";
        In(cmd, "p_branch_id", OracleDbType.Int64, branchId);
        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToString(result)!;
    }

    // ------------------------------------------------------------------
    private async Task<CashProcResult> CashAsync(string proc, string accountNo, decimal amount, string? description,
        long userId, string? ip, CancellationToken ct)
    {
        await using var cmd = await CreateProcAsync(proc, ct);
        In(cmd, "p_account_no", OracleDbType.Varchar2, accountNo);
        In(cmd, "p_amount", OracleDbType.Decimal, amount);
        In(cmd, "p_description", OracleDbType.Varchar2, description);
        In(cmd, "p_user_id", OracleDbType.Int64, userId);
        In(cmd, "p_ip", OracleDbType.Varchar2, ip);
        var txnId = Out(cmd, "p_txn_id", OracleDbType.Int64);
        var reference = Out(cmd, "p_reference_no", OracleDbType.Varchar2, 30);
        var balance = Out(cmd, "p_balance_after", OracleDbType.Decimal);

        await ExecuteAsync(cmd, ct);
        return new CashProcResult(ToLong(txnId), reference.Value.ToString()!, ((OracleDecimal)balance.Value).Value);
    }

    private async Task<OracleCommand> CreateCommandAsync(CancellationToken ct)
    {
        var conn = (OracleConnection)_db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) await _db.Database.OpenConnectionAsync(ct);
        var cmd = conn.CreateCommand();
        cmd.BindByName = true;
        cmd.CommandTimeout = 30;
        return cmd;
    }

    private async Task<OracleCommand> CreateProcAsync(string name, CancellationToken ct)
    {
        var cmd = await CreateCommandAsync(ct);
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandText = name;
        return cmd;
    }

    private static void In(OracleCommand cmd, string name, OracleDbType type, object? value) =>
        cmd.Parameters.Add(new OracleParameter(name, type) { Direction = ParameterDirection.Input, Value = value ?? DBNull.Value });

    private static OracleParameter Out(OracleCommand cmd, string name, OracleDbType type, int size = 0)
    {
        var p = new OracleParameter(name, type) { Direction = ParameterDirection.Output };
        if (size > 0) p.Size = size;
        cmd.Parameters.Add(p);
        return p;
    }

    private static long ToLong(OracleParameter p) => ((OracleDecimal)p.Value).ToInt64();

    private static async Task ExecuteAsync(OracleCommand cmd, CancellationToken ct)
    {
        try
        {
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (OracleException ex)
        {
            throw OracleErrorMapper.Map(ex);
        }
    }
}

/// <summary>Turns ORA-200xx application errors into API-friendly exceptions.</summary>
public static class OracleErrorMapper
{
    public static Exception Map(OracleException ex)
    {
        var message = CleanMessage(ex.Message);
        return ex.Number switch
        {
            20002 or 20010 => new NotFoundException(message),
            20001 => new BusinessRuleException(message, "INVALID_AMOUNT"),
            20003 => new BusinessRuleException(message, "ACCOUNT_NOT_ACTIVE"),
            20004 => new BusinessRuleException(message, "INSUFFICIENT_FUNDS"),
            20005 => new BusinessRuleException(message, "CURRENCY_MISMATCH"),
            20006 => new BusinessRuleException(message, "DAILY_LIMIT_EXCEEDED"),
            20007 => new BusinessRuleException(message, "SAME_ACCOUNT"),
            20011 or 20012 => new BusinessRuleException(message, "INVALID_LOAN_STATE"),
            >= 20000 and <= 20999 => new BusinessRuleException(message),
            54 or 30006 => new ConflictException("The account is busy with another operation. Please try again."),
            _ => ex   // technical error: let the global handler log it and return 500
        };
    }

    /// <summary>"ORA-20004: Insufficient funds\nORA-06512: at ..." -> "Insufficient funds"</summary>
    internal static string CleanMessage(string raw)
    {
        var first = raw.Split('\n')[0].Trim();
        // Strip all leading "ORA-xxxxx: " prefixes (re-raised errors can nest them)
        while (first.StartsWith("ORA-", StringComparison.Ordinal) && first.IndexOf(": ", StringComparison.Ordinal) is > 0 and var idx)
            first = first[(idx + 2)..];
        return first;
    }
}
