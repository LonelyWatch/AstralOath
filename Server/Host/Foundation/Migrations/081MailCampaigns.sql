-- 活动按区服和活动编号标识。仅内置每日任务可以继承本版嵌入的邮件目录。
CREATE TABLE IF NOT EXISTS mail_campaign (
    id VARCHAR(48) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    name VARCHAR(60) NOT NULL,
    version INT NOT NULL,
    enabled BOOLEAN NOT NULL,
    trigger_kind VARCHAR(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    start_utc DATETIME(6) NOT NULL,
    end_utc DATETIME(6) NULL,
    registered_before_utc DATETIME(6) NULL,
    next_run_utc DATETIME(6) NULL,
    draft JSON NULL,
    frozen JSON NULL,
    updated_utc DATETIME(6) NOT NULL,
    PRIMARY KEY (id, realm_id),
    KEY mail_campaign_due (realm_id, enabled, next_run_utc),
    KEY mail_campaign_login (realm_id, enabled, trigger_kind, start_utc),
    CHECK (version > 0 AND enabled IN (0,1)),
    CHECK (trigger_kind IN ('registeredLogin','periodicLogin','once','daily','weekly')),
    CHECK (end_utc IS NULL OR start_utc < end_utc),
    CHECK (registered_before_utc IS NULL OR (trigger_kind='registeredLogin' AND start_utc < registered_before_utc)),
    CHECK ((draft IS NOT NULL AND frozen IS NOT NULL) OR
           (id='dailyQuest' AND trigger_kind='periodicLogin' AND draft IS NULL AND frozen IS NULL))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS mail_campaign_delivery (
    campaign_id VARCHAR(48) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    period_key VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    version INT NOT NULL,
    frozen JSON NULL,
    delivery_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NULL,
    queued_utc DATETIME(6) NOT NULL,
    delivered_utc DATETIME(6) NULL,
    PRIMARY KEY (campaign_id, realm_id, player_id, period_key),
    KEY mail_campaign_pending (realm_id, player_id, delivery_id, queued_utc),
    KEY mail_campaign_queue (realm_id, delivery_id, queued_utc),
    UNIQUE KEY mail_campaign_letter (delivery_id),
    FOREIGN KEY (campaign_id, realm_id) REFERENCES mail_campaign(id, realm_id),
    FOREIGN KEY (player_id) REFERENCES arena_player(id) ON DELETE CASCADE,
    CHECK (delivery_id IS NOT NULL OR frozen IS NOT NULL)
) ENGINE=InnoDB;

-- 尚未人工编辑时，运行时和管理端都按 Config/Mail/DailyQuest.json 解析六项奖励。
INSERT INTO mail_campaign
    (id, realm_id, name, version, enabled, trigger_kind, start_utc, updated_utc)
VALUES ('dailyQuest','undying-memory','每日任务奖励',1,TRUE,'periodicLogin','2000-01-01 19:00:00',UTC_TIMESTAMP(6))
ON DUPLICATE KEY UPDATE id=mail_campaign.id;

-- 已寄出的流水和满箱待补发的旧内容原样保留，升级、重跑迁移都不补发已发奖励。
INSERT INTO mail_campaign_delivery
    (campaign_id, realm_id, player_id, period_key, version, frozen, delivery_id, queued_utc, delivered_utc)
SELECT 'dailyQuest', d.realm_id, d.player_id, DATE_FORMAT(d.service_day,'%Y-%m-%d'), 1, COALESCE(d.frozen, m.frozen),
       d.delivery_id, TIMESTAMP(d.service_day,'19:00:00'), m.delivered_at
FROM daily_quest_mail d
LEFT JOIN mail_delivery m ON m.delivery_id=d.delivery_id AND m.player_id=d.player_id AND m.realm_id=d.realm_id
WHERE d.realm_id='undying-memory'
ON DUPLICATE KEY UPDATE version=mail_campaign_delivery.version;
