-- =====================================================================
-- SmartBank - 05_verify.sql   (read-only sanity checks)
-- =====================================================================
SET LINESIZE 200
SET PAGESIZE 100
COLUMN object_name FORMAT A32
COLUMN status      FORMAT A8

PROMPT --- Invalid objects (expect: no rows) ---
SELECT object_type, object_name, status
  FROM user_objects
 WHERE status <> 'VALID';

PROMPT --- Accounts ---
SELECT a.account_no, c.full_name, a.account_type, a.currency, a.balance, a.status
  FROM accounts a JOIN customers c ON c.id = a.customer_id
 ORDER BY a.id;

PROMPT --- Ledger check: balance must equal the last balance_after (expect: no rows) ---
SELECT a.account_no, a.balance, t.balance_after
  FROM accounts a
  JOIN (SELECT account_id, balance_after,
               ROW_NUMBER() OVER (PARTITION BY account_id ORDER BY id DESC) rn
          FROM transactions) t ON t.account_id = a.id AND t.rn = 1
 WHERE a.balance <> t.balance_after;

PROMPT --- Loan schedules ---
SELECT l.id, l.loan_type, l.principal, l.status, l.monthly_installment, l.outstanding_balance,
       (SELECT SUM(principal_part) FROM loan_repayments r WHERE r.loan_id = l.id) AS schedule_principal
  FROM loans l ORDER BY l.id;

PROMPT --- Daily summary view ---
SELECT * FROM vw_daily_transaction_summary ORDER BY txn_date, branch_code, txn_type;

PROMPT --- Audit log count ---
SELECT action, COUNT(*) cnt FROM audit_logs GROUP BY action ORDER BY action;
