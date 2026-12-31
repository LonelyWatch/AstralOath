-- 北京时间自然日，只有成功进入区服或已验证的在线连接能留下记录，不保存会话凭据。
CREATE TABLE IF NOT EXISTS player_daily_activity (
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    active_day DATE NOT NULL,
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    PRIMARY KEY (realm_id,active_day,player_id),
    KEY ix_activity_player (player_id),
    CONSTRAINT fk_activity_player FOREIGN KEY (player_id) REFERENCES arena_player(id) ON DELETE CASCADE
) ENGINE=InnoDB;

-- 旧服只回填七日趋势可核实的日期。最后在线记录不代表中间所有日期均在线。
INSERT INTO player_daily_activity(realm_id,active_day,player_id)
SELECT seen.realm_id,DATE(seen.at_utc + INTERVAL 8 HOUR),seen.player_id
FROM (
    SELECT subject_id AS realm_id,actor_id AS player_id,occurred_at AS at_utc
    FROM game_operation_audit
    WHERE operation='entry.realm.select' AND actor_type='account' AND subject_type='realm'
      AND occurred_at >= UTC_TIMESTAMP(6) - INTERVAL 7 DAY
    UNION ALL
    SELECT realm_id,player_id,first_entered_at FROM player_realm_membership
    UNION ALL
    SELECT realm_id,player_id,last_entered_at FROM player_realm_membership
    UNION ALL
    SELECT realm_id,player_id,last_seen_at FROM player_presence
) seen
JOIN entry_account a ON a.player_id=seen.player_id
JOIN player_realm_membership m ON m.realm_id=seen.realm_id AND m.player_id=seen.player_id AND m.registered
WHERE seen.at_utc >= DATE(UTC_TIMESTAMP(6) + INTERVAL 8 HOUR) - INTERVAL 6 DAY - INTERVAL 8 HOUR
  AND seen.at_utc <= UTC_TIMESTAMP(6)
GROUP BY seen.realm_id,DATE(seen.at_utc + INTERVAL 8 HOUR),seen.player_id
ON DUPLICATE KEY UPDATE active_day=player_daily_activity.active_day;
