-- Keep the existing period key. Pre-upgrade non-null periods represent one completed free draw.
SET @free_quota_ddl = IF(EXISTS (
    SELECT 1 FROM information_schema.columns
    WHERE table_schema = DATABASE() AND table_name = 'summon_wallet' AND column_name = 'free_used'
), 'SELECT 1', 'ALTER TABLE summon_wallet ADD free_used INT UNSIGNED NOT NULL DEFAULT 0, ADD free_bonus INT UNSIGNED NOT NULL DEFAULT 0');
PREPARE free_quota_columns FROM @free_quota_ddl;
EXECUTE free_quota_columns;
DEALLOCATE PREPARE free_quota_columns;

UPDATE summon_wallet SET free_used = 1
WHERE free_period IS NOT NULL AND free_used = 0 AND free_bonus = 0;
