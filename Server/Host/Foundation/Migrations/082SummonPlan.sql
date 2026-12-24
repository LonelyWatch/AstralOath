-- 版本 0 使用内置配置。发布与历史快照同一事务，防止并发编辑覆盖或半批生效。
CREATE TABLE IF NOT EXISTS summon_plan (
    id TINYINT NOT NULL PRIMARY KEY,
    version_no BIGINT NOT NULL,
    config_json JSON NULL,
    CONSTRAINT summon_plan_single CHECK (id=1 AND version_no>=0)
) ENGINE=InnoDB;
INSERT IGNORE INTO summon_plan (id,version_no) VALUES (1,0);
CREATE TABLE IF NOT EXISTS summon_plan_log (
    version_no BIGINT NOT NULL PRIMARY KEY,
    changed_utc DATETIME(6) NOT NULL,
    banner_id VARCHAR(48) NOT NULL,
    config_json JSON NOT NULL
) ENGINE=InnoDB;
