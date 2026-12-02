-- =====================================================================
-- SmartBank - 99_drop_all.sql   !!! DELETES ALL SMARTBANK OBJECTS !!!
-- Run as SMARTBANK to reset the schema, then run 00_run_all.sql again.
-- =====================================================================
BEGIN
  BEGIN DBMS_SCHEDULER.DROP_JOB('JOB_MARK_OVERDUE', TRUE); EXCEPTION WHEN OTHERS THEN NULL; END;
  FOR o IN (SELECT object_name, object_type FROM user_objects
             WHERE object_type IN ('VIEW','TRIGGER','PROCEDURE','FUNCTION','PACKAGE','TABLE','SEQUENCE')
             ORDER BY DECODE(object_type,'VIEW',1,'TRIGGER',2,'PROCEDURE',3,'FUNCTION',4,
                                         'PACKAGE',5,'TABLE',6,'SEQUENCE',7)) LOOP
    BEGIN
      IF o.object_type = 'TABLE' THEN
        EXECUTE IMMEDIATE 'DROP TABLE "' || o.object_name || '" CASCADE CONSTRAINTS PURGE';
      ELSE
        EXECUTE IMMEDIATE 'DROP ' || o.object_type || ' "' || o.object_name || '"';
      END IF;
    EXCEPTION WHEN OTHERS THEN NULL;  -- already dropped by a cascade
    END;
  END LOOP;
END;
/
PROMPT SmartBank schema objects dropped.
