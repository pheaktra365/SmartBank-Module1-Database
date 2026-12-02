# SmartBank – Module 1: Oracle Database

## Install
1. As SYS/SYSTEM in your PDB:
   `sqlplus sys/<pwd>@localhost:1521/XEPDB1 as sysdba @01_create_schema_user.sql`
2. As SMARTBANK, from this folder:
   `sqlplus smartbank/"SmartBank#2026"@localhost:1521/XEPDB1 @00_run_all.sql`
3. Check `install.log` – the "Invalid objects" and "Ledger check" queries must return no rows.

Reset: run `99_drop_all.sql` as SMARTBANK, then step 2 again.

## Files
| File | Contents |
|---|---|
| 01_create_schema_user.sql | Schema user + grants (run as DBA) |
| 02_tables.sql | 14 sequences, 12 tables, PK/FK/UNIQUE/CHECK constraints, indexes |
| 03_plsql.sql | PKG_APP_CONTEXT, functions, procedures, audit trigger, 3 report views, nightly job |
| 04_seed_data.sql | Branches, users, customers, accounts, transactions, loans |
| 05_verify.sql | Sanity checks |
| 99_drop_all.sql | Drops everything |

## Default logins
| Username | Password | Role |
|---|---|---|
| admin | Admin@123 | ADMIN |
| teller1 | Teller@123 | TELLER |
| dara | Customer@123 | CUSTOMER |
| sreyneang | Customer@123 | CUSTOMER |

## Stored program API (used by the ASP.NET Core backend in Module 2)
| Program | Purpose |
|---|---|
| SP_TRANSFER_FUNDS | Atomic transfer, row locks in id order, balance/currency/daily-limit checks, fee, failed transfers logged |
| SP_DEPOSIT / SP_WITHDRAW | Teller cash operations |
| SP_GENERATE_LOAN_SCHEDULE | Equal-installment amortization; last installment absorbs rounding |
| SP_APPROVE_LOAN | Activates loan, disburses principal, builds schedule (one transaction) |
| SP_REPAY_LOAN | Pays oldest installments first, interest before principal, closes loan when done |
| SP_MARK_OVERDUE_REPAYMENTS | Nightly (JOB_MARK_OVERDUE, 00:05); 3 overdue installments → DEFAULTED |
| FN_GET_ACCOUNT_BALANCE | Balance by account number |
| TRG_ACCOUNTS_AUDIT | Writes AUDIT_LOGS on account open, balance change, status change |
| VW_DAILY_TRANSACTION_SUMMARY, VW_BRANCH_DEPOSITS, VW_OVERDUE_LOANS | Admin reports |

Errors are raised as ORA-20001…20099 (see header of 03_plsql.sql) so the API can map them to clean HTTP 400/404/409 responses.

## Additions beyond the original spec
- Tables `REFRESH_TOKENS` and `OTP_CODES` (needed for JWT refresh and OTP transfers).
- Transaction types `FEE`, `LOAN_DISBURSE`, `LOAN_REPAYMENT`, so every balance change appears in the ledger.
- Per-account `DAILY_TRANSFER_LIMIT` (USD default 5,000; KHR seed account 20,000,000).
