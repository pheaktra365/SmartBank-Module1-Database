-- =====================================================================
-- SmartBank - 01_create_schema_user.sql
-- Run as SYS / SYSTEM (or any DBA) connected to your PDB, e.g.:
--   sqlplus sys/<password>@localhost:1521/FREEPDB1 as sysdba
--   (Oracle 19c default PDB is often ORCLPDB1; 21c XE: XEPDB1; 23ai Free: FREEPDB1)
-- Creates the application schema SMARTBANK.
-- =====================================================================

-- Change the password before using this anywhere but a dev machine.
CREATE USER smartbank IDENTIFIED BY "SmartBank#2026"
  DEFAULT TABLESPACE users
  TEMPORARY TABLESPACE temp
  QUOTA UNLIMITED ON users;

GRANT CREATE SESSION   TO smartbank;
GRANT CREATE TABLE     TO smartbank;
GRANT CREATE VIEW      TO smartbank;
GRANT CREATE SEQUENCE  TO smartbank;
GRANT CREATE PROCEDURE TO smartbank;
GRANT CREATE TRIGGER   TO smartbank;
GRANT CREATE TYPE      TO smartbank;
GRANT CREATE JOB       TO smartbank;   -- nightly overdue-loan job (DBMS_SCHEDULER)

PROMPT User SMARTBANK created. Now connect as smartbank and run 00_run_all.sql
