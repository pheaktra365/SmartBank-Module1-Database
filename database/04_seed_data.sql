-- =====================================================================
-- SmartBank - 04_seed_data.sql
-- Run as SMARTBANK after 03_plsql.sql. Demo data for development.
--
-- Default logins (BCrypt, work factor 11 - compatible with BCrypt.Net-Next):
--   admin      / Admin@123     (ADMIN)
--   teller1    / Teller@123    (TELLER)
--   dara       / Customer@123  (CUSTOMER)
--   sreyneang  / Customer@123  (CUSTOMER)
--
-- On a fresh schema the account numbers are deterministic:
--   001100000001  Sok Dara        SAVINGS  USD
--   001100000002  Sok Dara        CURRENT  KHR
--   002100000003  Chan Sreyneang  SAVINGS  USD
--   003100000004  Vann Sophea     CURRENT  USD   (walk-in, no app login)
-- =====================================================================

SET SERVEROUTPUT ON

DECLARE
  v_admin_id     users.id%TYPE;
  v_teller_id    users.id%TYPE;
  v_u_dara       users.id%TYPE;
  v_u_srey       users.id%TYPE;

  v_br_pp        branches.id%TYPE;
  v_br_sr        branches.id%TYPE;
  v_br_bb        branches.id%TYPE;

  v_c_dara       customers.id%TYPE;
  v_c_srey       customers.id%TYPE;
  v_c_sophea     customers.id%TYPE;

  v_acc_dara_usd accounts.account_no%TYPE;
  v_acc_dara_khr accounts.account_no%TYPE;
  v_acc_srey_usd accounts.account_no%TYPE;
  v_acc_sophea   accounts.account_no%TYPE;
  v_acc_id       accounts.id%TYPE;

  v_loan_id      loans.id%TYPE;
  v_txn_id       NUMBER;
  v_ref          VARCHAR2(30);
  v_bal          NUMBER;
  v_trf_id       NUMBER;

  FUNCTION open_account(p_customer NUMBER, p_branch NUMBER, p_type VARCHAR2,
                        p_ccy VARCHAR2, p_limit NUMBER) RETURN VARCHAR2 IS
    v_no accounts.account_no%TYPE := fn_generate_account_no(p_branch);
  BEGIN
    INSERT INTO accounts (account_no, customer_id, branch_id, account_type, currency, daily_transfer_limit)
    VALUES (v_no, p_customer, p_branch, p_type, p_ccy, p_limit);
    RETURN v_no;
  END;
BEGIN
  pkg_app_context.set_context(NULL, 'seed-script');

  -- ---------------- Users ----------------
  INSERT INTO users (username, password_hash, role)
  VALUES ('admin', '$2a$11$M4lBcJ4z5/DUa0XAFL4kCe85phRUxcb4oAvBGFgvPR/gO67M2LkiK', 'ADMIN')
  RETURNING id INTO v_admin_id;

  INSERT INTO users (username, password_hash, role)
  VALUES ('teller1', '$2a$11$fiIeEYusySxuVrCa4FlBZuxSr6W/AmHv814oXjYWvp6eQMplF9N0O', 'TELLER')
  RETURNING id INTO v_teller_id;

  INSERT INTO users (username, password_hash, role)
  VALUES ('dara', '$2a$11$fowTQtdVbY5uXeJG4ZUTH.QVkQzPXlhFNefmMVwgvCxZA0qFA40k6', 'CUSTOMER')
  RETURNING id INTO v_u_dara;

  INSERT INTO users (username, password_hash, role)
  VALUES ('sreyneang', '$2a$11$fowTQtdVbY5uXeJG4ZUTH.QVkQzPXlhFNefmMVwgvCxZA0qFA40k6', 'CUSTOMER')
  RETURNING id INTO v_u_srey;

  -- ---------------- Branches ----------------
  INSERT INTO branches (branch_code, name, address, phone)
  VALUES ('PP001', 'Phnom Penh Head Office', 'No. 12, Preah Monivong Blvd, Daun Penh, Phnom Penh', '023 999 001')
  RETURNING id INTO v_br_pp;

  INSERT INTO branches (branch_code, name, address, phone)
  VALUES ('SR001', 'Siem Reap Branch', 'Sivatha Blvd, Svay Dangkum, Siem Reap', '063 999 002')
  RETURNING id INTO v_br_sr;

  INSERT INTO branches (branch_code, name, address, phone)
  VALUES ('BB001', 'Battambang Branch', 'Street 3, Svay Por, Battambang', '053 999 003')
  RETURNING id INTO v_br_bb;

  -- ---------------- Customers ----------------
  INSERT INTO customers (user_id, full_name, national_id, phone, email, address, dob,
                         kyc_status, kyc_verified_by, kyc_verified_at)
  VALUES (v_u_dara, 'Sok Dara', '010203040', '012345678', 'dara@example.com',
          'Street 271, Toul Kork, Phnom Penh', DATE '1992-05-14',
          'VERIFIED', v_admin_id, SYSTIMESTAMP)
  RETURNING id INTO v_c_dara;

  INSERT INTO customers (user_id, full_name, national_id, phone, email, address, dob,
                         kyc_status, kyc_verified_by, kyc_verified_at)
  VALUES (v_u_srey, 'Chan Sreyneang', '020304050', '098765432', 'sreyneang@example.com',
          'Wat Bo Village, Siem Reap', DATE '1995-11-02',
          'VERIFIED', v_admin_id, SYSTIMESTAMP)
  RETURNING id INTO v_c_srey;

  INSERT INTO customers (user_id, full_name, national_id, phone, email, address, dob, kyc_status)
  VALUES (NULL, 'Vann Sophea', '030405060', '077112233', NULL,
          'Ou Char, Battambang', DATE '1988-01-20', 'PENDING')
  RETURNING id INTO v_c_sophea;

  -- ---------------- Accounts ----------------
  v_acc_dara_usd := open_account(v_c_dara,   v_br_pp, 'SAVINGS', 'USD', 5000);
  v_acc_dara_khr := open_account(v_c_dara,   v_br_pp, 'CURRENT', 'KHR', 20000000);
  v_acc_srey_usd := open_account(v_c_srey,   v_br_sr, 'SAVINGS', 'USD', 5000);
  v_acc_sophea   := open_account(v_c_sophea, v_br_bb, 'CURRENT', 'USD', 3000);
  COMMIT;

  -- ---------------- Opening deposits (through the real procedures) -------
  sp_deposit(v_acc_dara_usd, 2500,    'Opening deposit', v_teller_id, '127.0.0.1', v_txn_id, v_ref, v_bal);
  sp_deposit(v_acc_dara_khr, 4000000, 'Opening deposit', v_teller_id, '127.0.0.1', v_txn_id, v_ref, v_bal);
  sp_deposit(v_acc_srey_usd, 1200,    'Opening deposit', v_teller_id, '127.0.0.1', v_txn_id, v_ref, v_bal);
  sp_deposit(v_acc_sophea,   800,     'Opening deposit', v_teller_id, '127.0.0.1', v_txn_id, v_ref, v_bal);
  sp_withdraw(v_acc_sophea,  50,      'ATM cash',        v_teller_id, '127.0.0.1', v_txn_id, v_ref, v_bal);

  -- ---------------- Sample transfer ----------------
  sp_transfer_funds(v_acc_dara_usd, v_acc_srey_usd, 150, 0, 'Dinner split',
                    v_u_dara, '127.0.0.1', v_trf_id, v_ref);

  -- ---------------- Beneficiary ----------------
  INSERT INTO beneficiaries (customer_id, account_no, nickname)
  VALUES (v_c_dara, v_acc_srey_usd, 'Sreyneang');
  COMMIT;

  -- ---------------- Loans ----------------
  -- Active loan for Dara: applied, then approved (disburses + builds schedule)
  SELECT id INTO v_acc_id FROM accounts WHERE account_no = v_acc_dara_usd;
  INSERT INTO loans (customer_id, account_id, loan_type, principal, interest_rate, term_months, purpose)
  VALUES (v_c_dara, v_acc_id, 'PERSONAL', 1200, 10, 6, 'New laptop')
  RETURNING id INTO v_loan_id;
  COMMIT;
  sp_approve_loan(v_loan_id, v_admin_id, '127.0.0.1');
  sp_repay_loan(v_loan_id, 205.87, v_u_dara, '127.0.0.1', v_ref);   -- first installment

  -- Pending application for Sreyneang (waiting for admin approval)
  SELECT id INTO v_acc_id FROM accounts WHERE account_no = v_acc_srey_usd;
  INSERT INTO loans (customer_id, account_id, loan_type, principal, interest_rate, term_months, purpose)
  VALUES (v_c_srey, v_acc_id, 'BUSINESS', 3000, 12, 12, 'Expand coffee stall')
  RETURNING id INTO v_loan_id;
  COMMIT;
  sp_generate_loan_schedule(v_loan_id);   -- preview schedule for the application

  pkg_app_context.clear_context;

  DBMS_OUTPUT.PUT_LINE('Seed complete.');
  DBMS_OUTPUT.PUT_LINE('  Dara USD     : ' || v_acc_dara_usd || '  balance ' || fn_get_account_balance(v_acc_dara_usd));
  DBMS_OUTPUT.PUT_LINE('  Dara KHR     : ' || v_acc_dara_khr || '  balance ' || fn_get_account_balance(v_acc_dara_khr));
  DBMS_OUTPUT.PUT_LINE('  Sreyneang USD: ' || v_acc_srey_usd || '  balance ' || fn_get_account_balance(v_acc_srey_usd));
  DBMS_OUTPUT.PUT_LINE('  Sophea USD   : ' || v_acc_sophea   || '  balance ' || fn_get_account_balance(v_acc_sophea));
END;
/
