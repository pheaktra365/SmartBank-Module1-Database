-- =====================================================================
-- SmartBank - 00_run_all.sql
-- Run as SMARTBANK from this folder:
--   sqlplus smartbank/"SmartBank#2026"@localhost:1521/XEPDB1 @00_run_all.sql
-- (or open in SQL Developer and press F5 "Run Script")
-- =====================================================================
SET ECHO ON
SET DEFINE OFF
WHENEVER SQLERROR EXIT SQL.SQLCODE ROLLBACK

SPOOL install.log
@@02_tables.sql
@@03_plsql.sql
@@04_seed_data.sql
@@05_verify.sql
SPOOL OFF

PROMPT ===== SmartBank database installed. See install.log =====
