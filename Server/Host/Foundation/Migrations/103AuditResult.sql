-- 旧行保留 NULL。DDL 成功但迁移记录未提交时，下一次启动可安全重试。
SET @audit_result_ddl = IF(EXISTS (
    SELECT 1 FROM information_schema.columns WHERE table_schema=DATABASE()
    AND table_name='game_operation_audit' AND column_name='result_json'),
    'SELECT 1','ALTER TABLE game_operation_audit ADD COLUMN result_json JSON NULL');
PREPARE audit_result_column FROM @audit_result_ddl;
EXECUTE audit_result_column;
DEALLOCATE PREPARE audit_result_column;
