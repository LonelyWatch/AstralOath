CREATE TABLE IF NOT EXISTS summon_preferences (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    draw_total BIGINT NOT NULL DEFAULT 0,
    stone_claimed BIGINT NOT NULL DEFAULT 0,
    auto_mask SMALLINT UNSIGNED NOT NULL DEFAULT 0,
    PRIMARY KEY (player_id,realm_id),
    FOREIGN KEY (player_id,realm_id) REFERENCES summon_wallet(player_id,realm_id) ON DELETE CASCADE,
    CHECK (stone_claimed >= 0 AND draw_total >= stone_claimed * 20),
    CHECK (auto_mask < 4096)
) ENGINE=InnoDB;

-- 只统计已提交的召唤回执。重跑迁移不覆盖领过的奖励和已有设置。
INSERT INTO summon_preferences(player_id,realm_id,draw_total)
SELECT player_id,realm_id,SUM(JSON_LENGTH(receipt,'$.results'))
FROM summon_receipt GROUP BY player_id,realm_id
ON DUPLICATE KEY UPDATE draw_total=summon_preferences.draw_total;
