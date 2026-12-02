-- =====================================================================
-- SmartBank - 03_plsql.sql
-- Run as SMARTBANK after 02_tables.sql.
-- Packages, functions, stored procedures, triggers and views.
--
-- Application error codes (mapped to HTTP responses by the API):
--   -20001 Invalid amount                -20006 Daily transfer limit exceeded
--   -20002 Account not found             -20007 Cannot transfer to same account
--   -20003 Account not active            -20010 Loan not found
--   -20004 Insufficient funds            -20011 Invalid loan state / parameters
--   -20005 Currency mismatch             -20012 Schedule already has payments
-- =====================================================================

-- ---------------------------------------------------------------------
-- PKG_APP_CONTEXT
-- Holds "who is doing this" for the current DB session so triggers can
-- write the acting user and IP into AUDIT_LOGS. With connection pooling,
-- the API must call SET_CONTEXT at the start of each unit of work; the
-- stored procedures below do it themselves from their p_user_id / p_ip.
-- ---------------------------------------------------------------------
CREATE OR REPLACE PACKAGE pkg_app_context AS
  PROCEDURE set_context(p_user_id IN NUMBER, p_ip IN VARCHAR2);
  PROCEDURE clear_context;
  FUNCTION  get_user_id RETURN NUMBER;
  FUNCTION  get_ip      RETURN VARCHAR2;
END pkg_app_context;
/

CREATE OR REPLACE PACKAGE BODY pkg_app_context AS
  g_user_id NUMBER;
  g_ip      VARCHAR2(45);

  PROCEDURE set_context(p_user_id IN NUMBER, p_ip IN VARCHAR2) IS
  BEGIN
    g_user_id := p_user_id;
    g_ip      := SUBSTR(p_ip, 1, 45);
  END;

  PROCEDURE clear_context IS
  BEGIN
    g_user_id := NULL;
    g_ip      := NULL;
  END;

  FUNCTION get_user_id RETURN NUMBER IS
  BEGIN
    RETURN g_user_id;
  END;

  FUNCTION get_ip RETURN VARCHAR2 IS
  BEGIN
    RETURN g_ip;
  END;
END pkg_app_context;
/

-- ---------------------------------------------------------------------
-- FN_NEXT_REFERENCE  ->  e.g. TRF2026120100000042
-- ---------------------------------------------------------------------
CREATE OR REPLACE FUNCTION fn_next_reference(p_prefix IN VARCHAR2) RETURN VARCHAR2 IS
BEGIN
  RETURN UPPER(SUBSTR(p_prefix, 1, 3))
         || TO_CHAR(SYSDATE, 'YYYYMMDD')
         || LPAD(seq_reference_no.NEXTVAL, 8, '0');
END fn_next_reference;
/

-- ---------------------------------------------------------------------
-- FN_GENERATE_ACCOUNT_NO -> 12 digits: 3-digit branch prefix + 9-digit seq
-- ---------------------------------------------------------------------
CREATE OR REPLACE FUNCTION fn_generate_account_no(p_branch_id IN NUMBER) RETURN VARCHAR2 IS
BEGIN
  RETURN LPAD(MOD(p_branch_id, 1000), 3, '0') || LPAD(seq_account_no.NEXTVAL, 9, '0');
END fn_generate_account_no;
/

-- ---------------------------------------------------------------------
-- FN_GET_ACCOUNT_BALANCE
-- ---------------------------------------------------------------------
CREATE OR REPLACE FUNCTION fn_get_account_balance(p_account_no IN VARCHAR2) RETURN NUMBER IS
  v_balance accounts.balance%TYPE;
BEGIN
  SELECT balance INTO v_balance
    FROM accounts
   WHERE account_no = p_account_no;
  RETURN v_balance;
EXCEPTION
  WHEN NO_DATA_FOUND THEN
    RAISE_APPLICATION_ERROR(-20002, 'Account ' || p_account_no || ' not found');
END fn_get_account_balance;
/

-- ---------------------------------------------------------------------
-- TRG_ACCOUNTS_AUDIT
-- Logs every account creation, balance change and status change.
-- ---------------------------------------------------------------------
CREATE OR REPLACE TRIGGER trg_accounts_audit
AFTER INSERT OR UPDATE OF balance, status ON accounts
FOR EACH ROW
DECLARE
  v_action audit_logs.action%TYPE;
  v_old    VARCHAR2(400);
  v_new    VARCHAR2(400);
BEGIN
  v_new := '{"accountNo":"' || :NEW.account_no
        || '","balance":'   || TO_CHAR(:NEW.balance, 'FM9999999999999990.00')
        || ',"status":"'    || :NEW.status || '"}';

  IF INSERTING THEN
    v_action := 'ACCOUNT_OPENED';
    v_old    := NULL;
  ELSE
    -- Skip no-op updates
    IF :OLD.balance = :NEW.balance AND :OLD.status = :NEW.status THEN
      RETURN;
    END IF;
    v_action := CASE
                  WHEN :OLD.status <> :NEW.status THEN 'ACCOUNT_STATUS_CHANGED'
                  ELSE 'BALANCE_CHANGED'
                END;
    v_old := '{"accountNo":"' || :OLD.account_no
          || '","balance":'   || TO_CHAR(:OLD.balance, 'FM9999999999999990.00')
          || ',"status":"'    || :OLD.status || '"}';
  END IF;

  INSERT INTO audit_logs (user_id, action, entity, entity_id, old_value, new_value, ip)
  VALUES (pkg_app_context.get_user_id, v_action, 'ACCOUNT', TO_CHAR(:NEW.id),
          v_old, v_new, pkg_app_context.get_ip);
END;
/

-- ---------------------------------------------------------------------
-- SP_DEPOSIT  (teller cash deposit)
-- ---------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE sp_deposit (
  p_account_no    IN  VARCHAR2,
  p_amount        IN  NUMBER,
  p_description   IN  VARCHAR2,
  p_user_id       IN  NUMBER,
  p_ip            IN  VARCHAR2,
  p_txn_id        OUT NUMBER,
  p_reference_no  OUT VARCHAR2,
  p_balance_after OUT NUMBER
) IS
  v_acc accounts%ROWTYPE;
BEGIN
  pkg_app_context.set_context(p_user_id, p_ip);

  IF p_amount IS NULL OR p_amount <= 0 OR p_amount <> ROUND(p_amount, 2) THEN
    RAISE_APPLICATION_ERROR(-20001, 'Amount must be positive with at most 2 decimals');
  END IF;

  BEGIN
    SELECT * INTO v_acc FROM accounts WHERE account_no = p_account_no FOR UPDATE WAIT 10;
  EXCEPTION
    WHEN NO_DATA_FOUND THEN
      RAISE_APPLICATION_ERROR(-20002, 'Account ' || p_account_no || ' not found');
  END;

  IF v_acc.status <> 'ACTIVE' THEN
    RAISE_APPLICATION_ERROR(-20003, 'Account ' || p_account_no || ' is ' || v_acc.status);
  END IF;

  p_balance_after := v_acc.balance + p_amount;
  p_reference_no  := fn_next_reference('DEP');

  UPDATE accounts SET balance = p_balance_after WHERE id = v_acc.id;

  INSERT INTO transactions (account_id, txn_type, amount, balance_after, reference_no, description, performed_by)
  VALUES (v_acc.id, 'DEPOSIT', p_amount, p_balance_after, p_reference_no,
          NVL(p_description, 'Cash deposit'), p_user_id)
  RETURNING id INTO p_txn_id;

  COMMIT;
EXCEPTION
  WHEN OTHERS THEN
    ROLLBACK;
    RAISE;
END sp_deposit;
/

-- ---------------------------------------------------------------------
-- SP_WITHDRAW  (teller cash withdrawal)
-- ---------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE sp_withdraw (
  p_account_no    IN  VARCHAR2,
  p_amount        IN  NUMBER,
  p_description   IN  VARCHAR2,
  p_user_id       IN  NUMBER,
  p_ip            IN  VARCHAR2,
  p_txn_id        OUT NUMBER,
  p_reference_no  OUT VARCHAR2,
  p_balance_after OUT NUMBER
) IS
  v_acc accounts%ROWTYPE;
BEGIN
  pkg_app_context.set_context(p_user_id, p_ip);

  IF p_amount IS NULL OR p_amount <= 0 OR p_amount <> ROUND(p_amount, 2) THEN
    RAISE_APPLICATION_ERROR(-20001, 'Amount must be positive with at most 2 decimals');
  END IF;

  BEGIN
    SELECT * INTO v_acc FROM accounts WHERE account_no = p_account_no FOR UPDATE WAIT 10;
  EXCEPTION
    WHEN NO_DATA_FOUND THEN
      RAISE_APPLICATION_ERROR(-20002, 'Account ' || p_account_no || ' not found');
  END;

  IF v_acc.status <> 'ACTIVE' THEN
    RAISE_APPLICATION_ERROR(-20003, 'Account ' || p_account_no || ' is ' || v_acc.status);
  END IF;

  IF v_acc.balance < p_amount THEN
    RAISE_APPLICATION_ERROR(-20004, 'Insufficient funds');
  END IF;

  p_balance_after := v_acc.balance - p_amount;
  p_reference_no  := fn_next_reference('WDL');

  UPDATE accounts SET balance = p_balance_after WHERE id = v_acc.id;

  INSERT INTO transactions (account_id, txn_type, amount, balance_after, reference_no, description, performed_by)
  VALUES (v_acc.id, 'WITHDRAW', p_amount, p_balance_after, p_reference_no,
          NVL(p_description, 'Cash withdrawal'), p_user_id)
  RETURNING id INTO p_txn_id;

  COMMIT;
EXCEPTION
  WHEN OTHERS THEN
    ROLLBACK;
    RAISE;
END sp_withdraw;
/

-- ---------------------------------------------------------------------
-- SP_TRANSFER_FUNDS
-- Atomic internal transfer:
--   1. validates input
--   2. locks BOTH account rows with SELECT ... FOR UPDATE, always in
--      ascending id order so two opposite transfers cannot deadlock
--   3. checks status, currency, balance (amount + fee) and daily limit
--   4. debits sender, credits receiver, writes TRANSFER_OUT / TRANSFER_IN
--      (+ FEE) ledger rows and the TRANSFERS row
--   5. COMMIT, or ROLLBACK everything on any error. Business failures are
--      then recorded as a FAILED transfer row for traceability.
-- ---------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE sp_transfer_funds (
  p_from_account_no IN  VARCHAR2,
  p_to_account_no   IN  VARCHAR2,
  p_amount          IN  NUMBER,
  p_fee             IN  NUMBER,
  p_description     IN  VARCHAR2,
  p_user_id         IN  NUMBER,
  p_ip              IN  VARCHAR2,
  p_transfer_id     OUT NUMBER,
  p_reference_no    OUT VARCHAR2
) IS
  v_from_id     accounts.id%TYPE;
  v_to_id       accounts.id%TYPE;
  v_from        accounts%ROWTYPE;
  v_to          accounts%ROWTYPE;
  v_fee         NUMBER(18,2) := NVL(p_fee, 0);
  v_total_debit NUMBER(18,2);
  v_today_sum   NUMBER(18,2);
  v_from_bal    NUMBER(18,2);
  v_to_bal      NUMBER(18,2);
  v_err_code    NUMBER;
  v_err_msg     VARCHAR2(255);
BEGIN
  pkg_app_context.set_context(p_user_id, p_ip);

  -- 1. Input validation ------------------------------------------------
  IF p_amount IS NULL OR p_amount <= 0 OR p_amount <> ROUND(p_amount, 2) THEN
    RAISE_APPLICATION_ERROR(-20001, 'Amount must be positive with at most 2 decimals');
  END IF;
  IF v_fee < 0 OR v_fee <> ROUND(v_fee, 2) THEN
    RAISE_APPLICATION_ERROR(-20001, 'Invalid fee');
  END IF;
  IF p_from_account_no = p_to_account_no THEN
    RAISE_APPLICATION_ERROR(-20007, 'Cannot transfer to the same account');
  END IF;

  BEGIN
    SELECT id INTO v_from_id FROM accounts WHERE account_no = p_from_account_no;
  EXCEPTION WHEN NO_DATA_FOUND THEN
    RAISE_APPLICATION_ERROR(-20002, 'Source account ' || p_from_account_no || ' not found');
  END;
  BEGIN
    SELECT id INTO v_to_id FROM accounts WHERE account_no = p_to_account_no;
  EXCEPTION WHEN NO_DATA_FOUND THEN
    RAISE_APPLICATION_ERROR(-20002, 'Destination account ' || p_to_account_no || ' not found');
  END;

  -- 2. Lock rows in a fixed order (prevents deadlocks) ------------------
  IF v_from_id < v_to_id THEN
    SELECT * INTO v_from FROM accounts WHERE id = v_from_id FOR UPDATE WAIT 10;
    SELECT * INTO v_to   FROM accounts WHERE id = v_to_id   FOR UPDATE WAIT 10;
  ELSE
    SELECT * INTO v_to   FROM accounts WHERE id = v_to_id   FOR UPDATE WAIT 10;
    SELECT * INTO v_from FROM accounts WHERE id = v_from_id FOR UPDATE WAIT 10;
  END IF;

  -- 3. Business rules (evaluated on the locked, current rows) ----------
  IF v_from.status <> 'ACTIVE' THEN
    RAISE_APPLICATION_ERROR(-20003, 'Source account is ' || v_from.status);
  END IF;
  IF v_to.status <> 'ACTIVE' THEN
    RAISE_APPLICATION_ERROR(-20003, 'Destination account is ' || v_to.status);
  END IF;
  IF v_from.currency <> v_to.currency THEN
    RAISE_APPLICATION_ERROR(-20005, 'Currency mismatch: ' || v_from.currency || ' -> ' || v_to.currency);
  END IF;

  v_total_debit := p_amount + v_fee;
  IF v_from.balance < v_total_debit THEN
    RAISE_APPLICATION_ERROR(-20004, 'Insufficient funds');
  END IF;

  -- Safe from races: the source row is locked, so concurrent transfers
  -- from this account wait here until we commit.
  SELECT NVL(SUM(amount), 0) INTO v_today_sum
    FROM transfers
   WHERE from_account_id = v_from.id
     AND status = 'COMPLETED'
     AND created_at >= CAST(TRUNC(SYSDATE) AS TIMESTAMP);

  IF v_today_sum + p_amount > v_from.daily_transfer_limit THEN
    RAISE_APPLICATION_ERROR(-20006, 'Daily transfer limit of '
      || TO_CHAR(v_from.daily_transfer_limit, 'FM999,999,999,990.00') || ' ' || v_from.currency
      || ' exceeded (already sent ' || TO_CHAR(v_today_sum, 'FM999,999,999,990.00') || ')');
  END IF;

  -- 4. Move the money ---------------------------------------------------
  p_reference_no := fn_next_reference('TRF');
  v_from_bal := v_from.balance - v_total_debit;
  v_to_bal   := v_to.balance + p_amount;

  UPDATE accounts SET balance = v_from_bal WHERE id = v_from.id;
  UPDATE accounts SET balance = v_to_bal   WHERE id = v_to.id;

  INSERT INTO transfers (reference_no, from_account_id, to_account_id, amount, fee, currency,
                         description, status, initiated_by, completed_at)
  VALUES (p_reference_no, v_from.id, v_to.id, p_amount, v_fee, v_from.currency,
          p_description, 'COMPLETED', p_user_id, SYSTIMESTAMP)
  RETURNING id INTO p_transfer_id;

  INSERT INTO transactions (account_id, txn_type, amount, balance_after, reference_no, description, performed_by)
  VALUES (v_from.id, 'TRANSFER_OUT', p_amount, v_from_bal + v_fee, p_reference_no,
          NVL(p_description, 'Transfer to ' || v_to.account_no), p_user_id);

  IF v_fee > 0 THEN
    INSERT INTO transactions (account_id, txn_type, amount, balance_after, reference_no, description, performed_by)
    VALUES (v_from.id, 'FEE', v_fee, v_from_bal, p_reference_no, 'Transfer fee', p_user_id);
  END IF;

  INSERT INTO transactions (account_id, txn_type, amount, balance_after, reference_no, description, performed_by)
  VALUES (v_to.id, 'TRANSFER_IN', p_amount, v_to_bal, p_reference_no,
          NVL(p_description, 'Transfer from ' || v_from.account_no), p_user_id);

  -- 5. Done --------------------------------------------------------------
  COMMIT;
EXCEPTION
  WHEN OTHERS THEN
    v_err_code := SQLCODE;
    v_err_msg  := SUBSTR(SQLERRM, 1, 255);
    ROLLBACK;

    -- Record business-rule failures (not technical ones) for traceability
    IF v_err_code BETWEEN -20999 AND -20000
       AND v_from_id IS NOT NULL AND v_to_id IS NOT NULL
       AND p_amount > 0 AND v_fee >= 0 THEN
      BEGIN
        INSERT INTO transfers (reference_no, from_account_id, to_account_id, amount, fee, currency,
                               description, status, failure_reason, initiated_by)
        SELECT fn_next_reference('TRF'), v_from_id, v_to_id, p_amount, v_fee, a.currency,
               p_description, 'FAILED', v_err_msg, p_user_id
          FROM accounts a WHERE a.id = v_from_id;
        COMMIT;
      EXCEPTION
        WHEN OTHERS THEN ROLLBACK;  -- never mask the original error
      END;
    END IF;

    RAISE_APPLICATION_ERROR(
      CASE WHEN v_err_code BETWEEN -20999 AND -20000 THEN v_err_code ELSE -20099 END,
      REGEXP_REPLACE(v_err_msg, '^ORA-[0-9]+: ', ''));
END sp_transfer_funds;
/

-- ---------------------------------------------------------------------
-- SP_GENERATE_LOAN_SCHEDULE
-- Builds the monthly amortization schedule (equal installments):
--   r   = annual_rate / 12 / 100
--   EMI = P * r / (1 - (1 + r)^-n)          (P / n when r = 0)
-- Each month: interest = remaining * r, principal = EMI - interest.
-- The final installment absorbs rounding so the balance ends at exactly 0.
-- p_commit = 1 commits; 0 lets a calling procedure own the transaction.
-- ---------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE sp_generate_loan_schedule (
  p_loan_id IN NUMBER,
  p_commit  IN NUMBER DEFAULT 1
) IS
  v_loan      loans%ROWTYPE;
  v_rate      NUMBER;
  v_emi       NUMBER(18,2);
  v_remaining NUMBER(18,2);
  v_interest  NUMBER(18,2);
  v_principal NUMBER(18,2);
  v_paid_cnt  NUMBER;
  v_start     DATE;
BEGIN
  BEGIN
    SELECT * INTO v_loan FROM loans WHERE id = p_loan_id FOR UPDATE;
  EXCEPTION WHEN NO_DATA_FOUND THEN
    RAISE_APPLICATION_ERROR(-20010, 'Loan ' || p_loan_id || ' not found');
  END;

  IF v_loan.status NOT IN ('PENDING','APPROVED','ACTIVE') THEN
    RAISE_APPLICATION_ERROR(-20011, 'Cannot build a schedule for a ' || v_loan.status || ' loan');
  END IF;

  SELECT COUNT(*) INTO v_paid_cnt
    FROM loan_repayments
   WHERE loan_id = p_loan_id AND amount_paid > 0;
  IF v_paid_cnt > 0 THEN
    RAISE_APPLICATION_ERROR(-20012, 'Schedule already has payments and cannot be regenerated');
  END IF;

  DELETE FROM loan_repayments WHERE loan_id = p_loan_id;

  v_rate      := v_loan.interest_rate / 1200;
  v_remaining := v_loan.principal;
  v_start     := NVL(v_loan.start_date, TRUNC(SYSDATE));

  IF v_rate = 0 THEN
    v_emi := ROUND(v_loan.principal / v_loan.term_months, 2);
  ELSE
    v_emi := ROUND(v_loan.principal * v_rate / (1 - POWER(1 + v_rate, -v_loan.term_months)), 2);
  END IF;

  FOR i IN 1 .. v_loan.term_months LOOP
    v_interest := ROUND(v_remaining * v_rate, 2);

    IF i = v_loan.term_months THEN
      v_principal := v_remaining;               -- absorb rounding
    ELSE
      v_principal := LEAST(v_emi - v_interest, v_remaining);
    END IF;

    v_remaining := v_remaining - v_principal;

    INSERT INTO loan_repayments (loan_id, installment_no, due_date, principal_part, interest_part,
                                 amount_due, remaining_balance)
    VALUES (p_loan_id, i, ADD_MONTHS(v_start, i), v_principal, v_interest,
            v_principal + v_interest, v_remaining);
  END LOOP;

  UPDATE loans
     SET monthly_installment = v_emi,
         outstanding_balance = principal
   WHERE id = p_loan_id;

  IF p_commit = 1 THEN
    COMMIT;
  END IF;
EXCEPTION
  WHEN OTHERS THEN
    IF p_commit = 1 THEN
      ROLLBACK;
    END IF;
    RAISE;
END sp_generate_loan_schedule;
/

-- ---------------------------------------------------------------------
-- SP_APPROVE_LOAN
-- Approves a PENDING loan: sets it ACTIVE, disburses the principal into
-- the linked account and generates the schedule - all in one transaction.
-- ---------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE sp_approve_loan (
  p_loan_id IN NUMBER,
  p_user_id IN NUMBER,
  p_ip      IN VARCHAR2
) IS
  v_loan    loans%ROWTYPE;
  v_acc     accounts%ROWTYPE;
  v_ref     VARCHAR2(30);
  v_new_bal NUMBER(18,2);
BEGIN
  pkg_app_context.set_context(p_user_id, p_ip);

  BEGIN
    SELECT * INTO v_loan FROM loans WHERE id = p_loan_id FOR UPDATE WAIT 10;
  EXCEPTION WHEN NO_DATA_FOUND THEN
    RAISE_APPLICATION_ERROR(-20010, 'Loan ' || p_loan_id || ' not found');
  END;

  IF v_loan.status <> 'PENDING' THEN
    RAISE_APPLICATION_ERROR(-20011, 'Only PENDING loans can be approved (current: ' || v_loan.status || ')');
  END IF;

  SELECT * INTO v_acc FROM accounts WHERE id = v_loan.account_id FOR UPDATE WAIT 10;
  IF v_acc.status <> 'ACTIVE' THEN
    RAISE_APPLICATION_ERROR(-20003, 'Disbursement account is ' || v_acc.status);
  END IF;

  UPDATE loans
     SET status      = 'ACTIVE',
         start_date  = TRUNC(SYSDATE),
         approved_by = p_user_id,
         approved_at = SYSTIMESTAMP
   WHERE id = p_loan_id;

  sp_generate_loan_schedule(p_loan_id, 0);

  v_ref     := fn_next_reference('LND');
  v_new_bal := v_acc.balance + v_loan.principal;

  UPDATE accounts SET balance = v_new_bal WHERE id = v_acc.id;

  INSERT INTO transactions (account_id, txn_type, amount, balance_after, reference_no, description, performed_by)
  VALUES (v_acc.id, 'LOAN_DISBURSE', v_loan.principal, v_new_bal, v_ref,
          'Loan #' || p_loan_id || ' disbursement', p_user_id);

  INSERT INTO audit_logs (user_id, action, entity, entity_id, old_value, new_value, ip)
  VALUES (p_user_id, 'LOAN_APPROVED', 'LOAN', TO_CHAR(p_loan_id),
          '{"status":"PENDING"}', '{"status":"ACTIVE","reference":"' || v_ref || '"}', p_ip);

  COMMIT;
EXCEPTION
  WHEN OTHERS THEN
    ROLLBACK;
    RAISE;
END sp_approve_loan;
/

-- ---------------------------------------------------------------------
-- SP_REPAY_LOAN
-- Debits the loan's account and applies the payment to the oldest unpaid
-- installments first. Closes the loan when fully repaid.
-- ---------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE sp_repay_loan (
  p_loan_id      IN  NUMBER,
  p_amount       IN  NUMBER,
  p_user_id      IN  NUMBER,
  p_ip           IN  VARCHAR2,
  p_reference_no OUT VARCHAR2
) IS
  v_loan      loans%ROWTYPE;
  v_acc       accounts%ROWTYPE;
  v_left      NUMBER(18,2);
  v_apply     NUMBER(18,2);
  v_principal_paid NUMBER(18,2) := 0;
  v_new_bal   NUMBER(18,2);
  v_unpaid    NUMBER;
BEGIN
  pkg_app_context.set_context(p_user_id, p_ip);

  IF p_amount IS NULL OR p_amount <= 0 OR p_amount <> ROUND(p_amount, 2) THEN
    RAISE_APPLICATION_ERROR(-20001, 'Amount must be positive with at most 2 decimals');
  END IF;

  BEGIN
    SELECT * INTO v_loan FROM loans WHERE id = p_loan_id FOR UPDATE WAIT 10;
  EXCEPTION WHEN NO_DATA_FOUND THEN
    RAISE_APPLICATION_ERROR(-20010, 'Loan ' || p_loan_id || ' not found');
  END;

  IF v_loan.status NOT IN ('ACTIVE','DEFAULTED') THEN
    RAISE_APPLICATION_ERROR(-20011, 'Loan is ' || v_loan.status || ' and cannot be repaid');
  END IF;

  SELECT * INTO v_acc FROM accounts WHERE id = v_loan.account_id FOR UPDATE WAIT 10;
  IF v_acc.status <> 'ACTIVE' THEN
    RAISE_APPLICATION_ERROR(-20003, 'Repayment account is ' || v_acc.status);
  END IF;
  IF v_acc.balance < p_amount THEN
    RAISE_APPLICATION_ERROR(-20004, 'Insufficient funds');
  END IF;

  -- Cannot overpay the remaining schedule
  SELECT NVL(SUM(amount_due - amount_paid), 0) INTO v_left
    FROM loan_repayments WHERE loan_id = p_loan_id AND status <> 'PAID';
  IF p_amount > v_left THEN
    RAISE_APPLICATION_ERROR(-20001, 'Amount exceeds remaining due of '
      || TO_CHAR(v_left, 'FM999,999,999,990.00'));
  END IF;

  v_left := p_amount;
  FOR r IN (SELECT * FROM loan_repayments
             WHERE loan_id = p_loan_id AND status <> 'PAID'
             ORDER BY installment_no
             FOR UPDATE) LOOP
    EXIT WHEN v_left <= 0;
    v_apply := LEAST(v_left, r.amount_due - r.amount_paid);

    -- Interest is settled first inside each installment, then principal
    v_principal_paid := v_principal_paid
      + GREATEST(0, LEAST(r.amount_paid + v_apply - r.interest_part, r.principal_part)
                    - GREATEST(0, r.amount_paid - r.interest_part));

    UPDATE loan_repayments
       SET amount_paid = amount_paid + v_apply,
           paid_at     = SYSTIMESTAMP,
           status      = CASE WHEN amount_paid + v_apply >= amount_due THEN 'PAID' ELSE 'PARTIAL' END
     WHERE id = r.id;

    v_left := v_left - v_apply;
  END LOOP;

  p_reference_no := fn_next_reference('LNR');
  v_new_bal      := v_acc.balance - p_amount;

  UPDATE accounts SET balance = v_new_bal WHERE id = v_acc.id;

  INSERT INTO transactions (account_id, txn_type, amount, balance_after, reference_no, description, performed_by)
  VALUES (v_acc.id, 'LOAN_REPAYMENT', p_amount, v_new_bal, p_reference_no,
          'Loan #' || p_loan_id || ' repayment', p_user_id);

  SELECT COUNT(*) INTO v_unpaid FROM loan_repayments WHERE loan_id = p_loan_id AND status <> 'PAID';

  UPDATE loans
     SET outstanding_balance = GREATEST(0, outstanding_balance - v_principal_paid),
         status = CASE WHEN v_unpaid = 0 THEN 'CLOSED' ELSE 'ACTIVE' END
   WHERE id = p_loan_id;

  INSERT INTO audit_logs (user_id, action, entity, entity_id, new_value, ip)
  VALUES (p_user_id, 'LOAN_REPAYMENT', 'LOAN', TO_CHAR(p_loan_id),
          '{"amount":' || TO_CHAR(p_amount, 'FM9999999999999990.00')
          || ',"reference":"' || p_reference_no || '"}', p_ip);

  COMMIT;
EXCEPTION
  WHEN OTHERS THEN
    ROLLBACK;
    RAISE;
END sp_repay_loan;
/

-- ---------------------------------------------------------------------
-- SP_MARK_OVERDUE_REPAYMENTS  (run nightly)
-- ---------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE sp_mark_overdue_repayments IS
BEGIN
  UPDATE loan_repayments
     SET status = 'OVERDUE'
   WHERE status IN ('PENDING','PARTIAL')
     AND due_date < TRUNC(SYSDATE);

  -- 3+ overdue installments -> loan is DEFAULTED
  UPDATE loans l
     SET status = 'DEFAULTED'
   WHERE status = 'ACTIVE'
     AND (SELECT COUNT(*) FROM loan_repayments r
           WHERE r.loan_id = l.id AND r.status = 'OVERDUE') >= 3;
  COMMIT;
END sp_mark_overdue_repayments;
/

BEGIN
  DBMS_SCHEDULER.CREATE_JOB(
    job_name        => 'JOB_MARK_OVERDUE',
    job_type        => 'STORED_PROCEDURE',
    job_action      => 'SP_MARK_OVERDUE_REPAYMENTS',
    start_date      => SYSTIMESTAMP,
    repeat_interval => 'FREQ=DAILY;BYHOUR=0;BYMINUTE=5',
    enabled         => TRUE,
    comments        => 'Marks overdue loan installments every night at 00:05');
EXCEPTION
  WHEN OTHERS THEN
    IF SQLCODE = -27477 THEN NULL;  -- job already exists
    ELSE RAISE;
    END IF;
END;
/

-- =====================================================================
-- VIEWS (reports)
-- =====================================================================

-- Daily totals per branch, currency and transaction type
CREATE OR REPLACE VIEW vw_daily_transaction_summary AS
SELECT TRUNC(t.created_at)          AS txn_date,
       b.id                         AS branch_id,
       b.branch_code,
       b.name                       AS branch_name,
       a.currency,
       t.txn_type,
       COUNT(*)                     AS txn_count,
       SUM(t.amount)                AS total_amount
  FROM transactions t
  JOIN accounts a ON a.id = t.account_id
  JOIN branches b ON b.id = a.branch_id
 GROUP BY TRUNC(t.created_at), b.id, b.branch_code, b.name, a.currency, t.txn_type;

-- Current deposits held per branch and currency
CREATE OR REPLACE VIEW vw_branch_deposits AS
SELECT b.id            AS branch_id,
       b.branch_code,
       b.name          AS branch_name,
       a.currency,
       COUNT(a.id)     AS account_count,
       SUM(a.balance)  AS total_balance
  FROM branches b
  JOIN accounts a ON a.branch_id = b.id AND a.status <> 'CLOSED'
 GROUP BY b.id, b.branch_code, b.name, a.currency;

-- Overdue installments with customer contact details
CREATE OR REPLACE VIEW vw_overdue_loans AS
SELECT l.id                               AS loan_id,
       c.id                               AS customer_id,
       c.full_name,
       c.phone,
       l.loan_type,
       l.principal,
       l.outstanding_balance,
       a.currency,
       COUNT(r.id)                        AS overdue_installments,
       SUM(r.amount_due - r.amount_paid)  AS overdue_amount,
       MIN(r.due_date)                    AS oldest_due_date,
       TRUNC(SYSDATE) - MIN(r.due_date)   AS days_overdue
  FROM loans l
  JOIN customers c       ON c.id = l.customer_id
  JOIN accounts a        ON a.id = l.account_id
  JOIN loan_repayments r ON r.loan_id = l.id
 WHERE r.status IN ('PENDING','PARTIAL','OVERDUE')
   AND r.due_date < TRUNC(SYSDATE)
 GROUP BY l.id, c.id, c.full_name, c.phone, l.loan_type, l.principal,
          l.outstanding_balance, a.currency;
