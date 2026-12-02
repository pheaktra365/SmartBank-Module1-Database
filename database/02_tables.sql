-- =====================================================================
-- SmartBank - 02_tables.sql
-- Run as SMARTBANK. Creates sequences, tables, constraints and indexes.
-- Requires Oracle 12c+ (uses DEFAULT seq.NEXTVAL). Tested target: 19c / 21c.
-- Money is always NUMBER(18,2) - never FLOAT / BINARY_DOUBLE.
-- =====================================================================

-- ---------------------------------------------------------------------
-- SEQUENCES
-- ---------------------------------------------------------------------
CREATE SEQUENCE seq_users           START WITH 1    INCREMENT BY 1 NOCACHE;
CREATE SEQUENCE seq_customers       START WITH 1    INCREMENT BY 1 NOCACHE;
CREATE SEQUENCE seq_branches        START WITH 1    INCREMENT BY 1 NOCACHE;
CREATE SEQUENCE seq_accounts        START WITH 1    INCREMENT BY 1 NOCACHE;
CREATE SEQUENCE seq_transactions    START WITH 1    INCREMENT BY 1 CACHE 50;
CREATE SEQUENCE seq_transfers       START WITH 1    INCREMENT BY 1 CACHE 20;
CREATE SEQUENCE seq_loans           START WITH 1    INCREMENT BY 1 NOCACHE;
CREATE SEQUENCE seq_loan_repayments START WITH 1    INCREMENT BY 1 CACHE 50;
CREATE SEQUENCE seq_beneficiaries   START WITH 1    INCREMENT BY 1 NOCACHE;
CREATE SEQUENCE seq_audit_logs      START WITH 1    INCREMENT BY 1 CACHE 100;
CREATE SEQUENCE seq_refresh_tokens  START WITH 1    INCREMENT BY 1 CACHE 20;
CREATE SEQUENCE seq_otp_codes       START WITH 1    INCREMENT BY 1 CACHE 20;
-- Used to build human-readable account numbers and reference numbers
CREATE SEQUENCE seq_account_no      START WITH 100000001 INCREMENT BY 1 NOCACHE;
CREATE SEQUENCE seq_reference_no    START WITH 1    INCREMENT BY 1 CACHE 50;

-- ---------------------------------------------------------------------
-- USERS  (login identities for Admin, Teller, Customer)
-- ---------------------------------------------------------------------
CREATE TABLE users (
  id               NUMBER(19)     DEFAULT seq_users.NEXTVAL NOT NULL,
  username         VARCHAR2(50)   NOT NULL,
  password_hash    VARCHAR2(100)  NOT NULL,
  role             VARCHAR2(20)   NOT NULL,
  status           VARCHAR2(20)   DEFAULT 'ACTIVE' NOT NULL,
  failed_logins    NUMBER(3)      DEFAULT 0 NOT NULL,
  last_login_at    TIMESTAMP,
  created_at       TIMESTAMP      DEFAULT SYSTIMESTAMP NOT NULL,
  updated_at       TIMESTAMP,
  CONSTRAINT pk_users          PRIMARY KEY (id),
  CONSTRAINT uq_users_username UNIQUE (username),
  CONSTRAINT ck_users_role     CHECK (role IN ('ADMIN','TELLER','CUSTOMER')),
  CONSTRAINT ck_users_status   CHECK (status IN ('ACTIVE','LOCKED','DISABLED'))
);

-- ---------------------------------------------------------------------
-- BRANCHES
-- ---------------------------------------------------------------------
CREATE TABLE branches (
  id           NUMBER(19)    DEFAULT seq_branches.NEXTVAL NOT NULL,
  branch_code  VARCHAR2(10)  NOT NULL,
  name         VARCHAR2(100) NOT NULL,
  address      VARCHAR2(255),
  phone        VARCHAR2(20),
  created_at   TIMESTAMP     DEFAULT SYSTIMESTAMP NOT NULL,
  CONSTRAINT pk_branches      PRIMARY KEY (id),
  CONSTRAINT uq_branches_code UNIQUE (branch_code)
);

-- ---------------------------------------------------------------------
-- CUSTOMERS
-- ---------------------------------------------------------------------
CREATE TABLE customers (
  id           NUMBER(19)    DEFAULT seq_customers.NEXTVAL NOT NULL,
  user_id      NUMBER(19),
  full_name    VARCHAR2(150) NOT NULL,
  national_id  VARCHAR2(30)  NOT NULL,
  phone        VARCHAR2(20)  NOT NULL,
  email        VARCHAR2(150),
  address      VARCHAR2(255),
  dob          DATE          NOT NULL,
  kyc_status   VARCHAR2(20)  DEFAULT 'PENDING' NOT NULL,
  kyc_verified_by NUMBER(19),
  kyc_verified_at TIMESTAMP,
  created_at   TIMESTAMP     DEFAULT SYSTIMESTAMP NOT NULL,
  updated_at   TIMESTAMP,
  CONSTRAINT pk_customers          PRIMARY KEY (id),
  CONSTRAINT uq_customers_user     UNIQUE (user_id),
  CONSTRAINT uq_customers_natid    UNIQUE (national_id),
  CONSTRAINT uq_customers_phone    UNIQUE (phone),
  CONSTRAINT fk_customers_user     FOREIGN KEY (user_id)         REFERENCES users(id),
  CONSTRAINT fk_customers_kyc_by   FOREIGN KEY (kyc_verified_by) REFERENCES users(id),
  CONSTRAINT ck_customers_kyc      CHECK (kyc_status IN ('PENDING','VERIFIED','REJECTED')),
  CONSTRAINT ck_customers_email    CHECK (email IS NULL OR REGEXP_LIKE(email, '^[^@[:space:]]+@[^@[:space:]]+\.[^@[:space:]]+$'))
);
CREATE INDEX ix_customers_name ON customers (UPPER(full_name));

-- ---------------------------------------------------------------------
-- ACCOUNTS
-- ---------------------------------------------------------------------
CREATE TABLE accounts (
  id            NUMBER(19)    DEFAULT seq_accounts.NEXTVAL NOT NULL,
  account_no    VARCHAR2(20)  NOT NULL,
  customer_id   NUMBER(19)    NOT NULL,
  branch_id     NUMBER(19)    NOT NULL,
  account_type  VARCHAR2(10)  NOT NULL,
  currency      VARCHAR2(3)   NOT NULL,
  balance       NUMBER(18,2)  DEFAULT 0 NOT NULL,
  daily_transfer_limit NUMBER(18,2) DEFAULT 5000 NOT NULL,
  status        VARCHAR2(10)  DEFAULT 'ACTIVE' NOT NULL,
  opened_at     TIMESTAMP     DEFAULT SYSTIMESTAMP NOT NULL,
  closed_at     TIMESTAMP,
  CONSTRAINT pk_accounts          PRIMARY KEY (id),
  CONSTRAINT uq_accounts_no       UNIQUE (account_no),
  CONSTRAINT fk_accounts_customer FOREIGN KEY (customer_id) REFERENCES customers(id),
  CONSTRAINT fk_accounts_branch   FOREIGN KEY (branch_id)   REFERENCES branches(id),
  CONSTRAINT ck_accounts_type     CHECK (account_type IN ('SAVINGS','CURRENT')),
  CONSTRAINT ck_accounts_currency CHECK (currency IN ('USD','KHR')),
  CONSTRAINT ck_accounts_status   CHECK (status IN ('ACTIVE','FROZEN','CLOSED')),
  CONSTRAINT ck_accounts_balance  CHECK (balance >= 0),
  CONSTRAINT ck_accounts_limit    CHECK (daily_transfer_limit >= 0)
);
CREATE INDEX ix_accounts_customer ON accounts (customer_id);
CREATE INDEX ix_accounts_branch   ON accounts (branch_id);

-- ---------------------------------------------------------------------
-- TRANSACTIONS  (ledger: one row per balance movement)
-- ---------------------------------------------------------------------
CREATE TABLE transactions (
  id             NUMBER(19)    DEFAULT seq_transactions.NEXTVAL NOT NULL,
  account_id     NUMBER(19)    NOT NULL,
  txn_type       VARCHAR2(20)  NOT NULL,
  amount         NUMBER(18,2)  NOT NULL,
  balance_after  NUMBER(18,2)  NOT NULL,
  reference_no   VARCHAR2(30)  NOT NULL,
  description    VARCHAR2(255),
  performed_by   NUMBER(19),
  created_at     TIMESTAMP     DEFAULT SYSTIMESTAMP NOT NULL,
  CONSTRAINT pk_transactions         PRIMARY KEY (id),
  CONSTRAINT fk_transactions_account FOREIGN KEY (account_id)   REFERENCES accounts(id),
  CONSTRAINT fk_transactions_user    FOREIGN KEY (performed_by) REFERENCES users(id),
  -- FEE / LOAN_DISBURSE / LOAN_REPAYMENT extend the four required types so the
  -- ledger always explains every balance change.
  CONSTRAINT ck_transactions_type    CHECK (txn_type IN ('DEPOSIT','WITHDRAW','TRANSFER_IN','TRANSFER_OUT',
                                                         'FEE','LOAN_DISBURSE','LOAN_REPAYMENT')),
  CONSTRAINT ck_transactions_amount  CHECK (amount > 0)
);
CREATE INDEX ix_transactions_acct_date ON transactions (account_id, created_at DESC);
CREATE INDEX ix_transactions_ref       ON transactions (reference_no);
CREATE INDEX ix_transactions_date      ON transactions (created_at);

-- ---------------------------------------------------------------------
-- TRANSFERS
-- ---------------------------------------------------------------------
CREATE TABLE transfers (
  id               NUMBER(19)    DEFAULT seq_transfers.NEXTVAL NOT NULL,
  reference_no     VARCHAR2(30)  NOT NULL,
  from_account_id  NUMBER(19)    NOT NULL,
  to_account_id    NUMBER(19)    NOT NULL,
  amount           NUMBER(18,2)  NOT NULL,
  fee              NUMBER(18,2)  DEFAULT 0 NOT NULL,
  currency         VARCHAR2(3)   NOT NULL,
  description      VARCHAR2(255),
  status           VARCHAR2(20)  DEFAULT 'PENDING' NOT NULL,
  failure_reason   VARCHAR2(255),
  initiated_by     NUMBER(19),
  created_at       TIMESTAMP     DEFAULT SYSTIMESTAMP NOT NULL,
  completed_at     TIMESTAMP,
  CONSTRAINT pk_transfers        PRIMARY KEY (id),
  CONSTRAINT uq_transfers_ref    UNIQUE (reference_no),
  CONSTRAINT fk_transfers_from   FOREIGN KEY (from_account_id) REFERENCES accounts(id),
  CONSTRAINT fk_transfers_to     FOREIGN KEY (to_account_id)   REFERENCES accounts(id),
  CONSTRAINT fk_transfers_user   FOREIGN KEY (initiated_by)    REFERENCES users(id),
  CONSTRAINT ck_transfers_amount CHECK (amount > 0),
  CONSTRAINT ck_transfers_fee    CHECK (fee >= 0),
  CONSTRAINT ck_transfers_self   CHECK (from_account_id <> to_account_id),
  CONSTRAINT ck_transfers_status CHECK (status IN ('PENDING','COMPLETED','FAILED','REVERSED'))
);
CREATE INDEX ix_transfers_from_date ON transfers (from_account_id, created_at);
CREATE INDEX ix_transfers_to        ON transfers (to_account_id);

-- ---------------------------------------------------------------------
-- LOANS
-- ---------------------------------------------------------------------
CREATE TABLE loans (
  id                  NUMBER(19)    DEFAULT seq_loans.NEXTVAL NOT NULL,
  customer_id         NUMBER(19)    NOT NULL,
  account_id          NUMBER(19)    NOT NULL,   -- disbursement / repayment account
  loan_type           VARCHAR2(20)  NOT NULL,
  principal           NUMBER(18,2)  NOT NULL,
  interest_rate       NUMBER(5,2)   NOT NULL,   -- annual %, e.g. 12.50
  term_months         NUMBER(4)     NOT NULL,
  monthly_installment NUMBER(18,2),
  outstanding_balance NUMBER(18,2),
  status              VARCHAR2(20)  DEFAULT 'PENDING' NOT NULL,
  purpose             VARCHAR2(255),
  start_date          DATE,
  approved_by         NUMBER(19),
  approved_at         TIMESTAMP,
  rejection_reason    VARCHAR2(255),
  created_at          TIMESTAMP     DEFAULT SYSTIMESTAMP NOT NULL,
  CONSTRAINT pk_loans            PRIMARY KEY (id),
  CONSTRAINT fk_loans_customer   FOREIGN KEY (customer_id) REFERENCES customers(id),
  CONSTRAINT fk_loans_account    FOREIGN KEY (account_id)  REFERENCES accounts(id),
  CONSTRAINT fk_loans_approver   FOREIGN KEY (approved_by) REFERENCES users(id),
  CONSTRAINT ck_loans_type       CHECK (loan_type IN ('PERSONAL','HOME','AUTO','BUSINESS','EDUCATION')),
  CONSTRAINT ck_loans_principal  CHECK (principal > 0),
  CONSTRAINT ck_loans_rate       CHECK (interest_rate >= 0 AND interest_rate <= 100),
  CONSTRAINT ck_loans_term       CHECK (term_months BETWEEN 1 AND 360),
  CONSTRAINT ck_loans_status     CHECK (status IN ('PENDING','APPROVED','REJECTED','ACTIVE','CLOSED','DEFAULTED'))
);
CREATE INDEX ix_loans_customer ON loans (customer_id);
CREATE INDEX ix_loans_status   ON loans (status);

-- ---------------------------------------------------------------------
-- LOAN_REPAYMENTS  (amortization schedule + actual payments)
-- ---------------------------------------------------------------------
CREATE TABLE loan_repayments (
  id                NUMBER(19)    DEFAULT seq_loan_repayments.NEXTVAL NOT NULL,
  loan_id           NUMBER(19)    NOT NULL,
  installment_no    NUMBER(4)     NOT NULL,
  due_date          DATE          NOT NULL,
  principal_part    NUMBER(18,2)  NOT NULL,
  interest_part     NUMBER(18,2)  NOT NULL,
  amount_due        NUMBER(18,2)  NOT NULL,
  remaining_balance NUMBER(18,2)  NOT NULL,
  amount_paid       NUMBER(18,2)  DEFAULT 0 NOT NULL,
  paid_at           TIMESTAMP,
  status            VARCHAR2(20)  DEFAULT 'PENDING' NOT NULL,
  CONSTRAINT pk_loan_repayments      PRIMARY KEY (id),
  CONSTRAINT uq_loan_repayments_inst UNIQUE (loan_id, installment_no),
  CONSTRAINT fk_loan_repayments_loan FOREIGN KEY (loan_id) REFERENCES loans(id) ON DELETE CASCADE,
  CONSTRAINT ck_loan_repayments_amt  CHECK (amount_due >= 0 AND amount_paid >= 0),
  CONSTRAINT ck_loan_repayments_stat CHECK (status IN ('PENDING','PARTIAL','PAID','OVERDUE'))
);
CREATE INDEX ix_loan_repayments_due ON loan_repayments (status, due_date);

-- ---------------------------------------------------------------------
-- BENEFICIARIES
-- ---------------------------------------------------------------------
CREATE TABLE beneficiaries (
  id            NUMBER(19)    DEFAULT seq_beneficiaries.NEXTVAL NOT NULL,
  customer_id   NUMBER(19)    NOT NULL,
  account_no    VARCHAR2(20)  NOT NULL,
  nickname      VARCHAR2(50)  NOT NULL,
  created_at    TIMESTAMP     DEFAULT SYSTIMESTAMP NOT NULL,
  CONSTRAINT pk_beneficiaries          PRIMARY KEY (id),
  CONSTRAINT uq_beneficiaries_cust_acc UNIQUE (customer_id, account_no),
  CONSTRAINT fk_beneficiaries_customer FOREIGN KEY (customer_id) REFERENCES customers(id) ON DELETE CASCADE,
  CONSTRAINT fk_beneficiaries_account  FOREIGN KEY (account_no)  REFERENCES accounts(account_no)
);

-- ---------------------------------------------------------------------
-- AUDIT_LOGS
-- ---------------------------------------------------------------------
CREATE TABLE audit_logs (
  id          NUMBER(19)    DEFAULT seq_audit_logs.NEXTVAL NOT NULL,
  user_id     NUMBER(19),
  action      VARCHAR2(50)  NOT NULL,
  entity      VARCHAR2(50)  NOT NULL,
  entity_id   VARCHAR2(50),
  old_value   CLOB,
  new_value   CLOB,
  ip          VARCHAR2(45),
  created_at  TIMESTAMP     DEFAULT SYSTIMESTAMP NOT NULL,
  CONSTRAINT pk_audit_logs PRIMARY KEY (id)
  -- No FK to USERS on purpose: audit rows must survive user deletion.
);
CREATE INDEX ix_audit_logs_entity ON audit_logs (entity, entity_id);
CREATE INDEX ix_audit_logs_user   ON audit_logs (user_id, created_at);
CREATE INDEX ix_audit_logs_date   ON audit_logs (created_at);

-- ---------------------------------------------------------------------
-- REFRESH_TOKENS  (used by the API for JWT refresh / logout)
-- ---------------------------------------------------------------------
CREATE TABLE refresh_tokens (
  id            NUMBER(19)    DEFAULT seq_refresh_tokens.NEXTVAL NOT NULL,
  user_id       NUMBER(19)    NOT NULL,
  token_hash    VARCHAR2(128) NOT NULL,   -- SHA-256 of the token, never the raw token
  expires_at    TIMESTAMP     NOT NULL,
  created_at    TIMESTAMP     DEFAULT SYSTIMESTAMP NOT NULL,
  created_ip    VARCHAR2(45),
  revoked_at    TIMESTAMP,
  replaced_by   VARCHAR2(128),
  CONSTRAINT pk_refresh_tokens      PRIMARY KEY (id),
  CONSTRAINT uq_refresh_tokens_hash UNIQUE (token_hash),
  CONSTRAINT fk_refresh_tokens_user FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE
);
CREATE INDEX ix_refresh_tokens_user ON refresh_tokens (user_id);

-- ---------------------------------------------------------------------
-- OTP_CODES  (confirmation of large transfers)
-- ---------------------------------------------------------------------
CREATE TABLE otp_codes (
  id            NUMBER(19)    DEFAULT seq_otp_codes.NEXTVAL NOT NULL,
  user_id       NUMBER(19)    NOT NULL,
  purpose       VARCHAR2(30)  NOT NULL,
  code_hash     VARCHAR2(128) NOT NULL,   -- SHA-256 of the 6-digit code
  payload       CLOB,                     -- JSON of the pending request (e.g. transfer)
  attempts      NUMBER(2)     DEFAULT 0 NOT NULL,
  expires_at    TIMESTAMP     NOT NULL,
  used_at       TIMESTAMP,
  created_at    TIMESTAMP     DEFAULT SYSTIMESTAMP NOT NULL,
  CONSTRAINT pk_otp_codes         PRIMARY KEY (id),
  CONSTRAINT fk_otp_codes_user    FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE,
  CONSTRAINT ck_otp_codes_purpose CHECK (purpose IN ('TRANSFER','PASSWORD_RESET'))
);
CREATE INDEX ix_otp_codes_user ON otp_codes (user_id, purpose);
