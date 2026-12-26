-- 连接活动和登录时间分开存放，旧数据在首次活动前仍可读取。
CREATE TABLE IF NOT EXISTS player_presence (
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    last_seen_at DATETIME(6) NOT NULL,
    PRIMARY KEY(realm_id, player_id),
    CONSTRAINT fk_presence_player FOREIGN KEY(player_id) REFERENCES arena_player(id) ON DELETE CASCADE
) ENGINE=InnoDB;

-- 仅标记被新会话替换且原来尚未过期的会话。永不存放明文令牌。
CREATE TABLE IF NOT EXISTS entry_replaced_session (
    token_hash BINARY(32) NOT NULL PRIMARY KEY,
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    expires_at DATETIME(6) NOT NULL,
    KEY ix_replaced_expiry(expires_at),
    CONSTRAINT fk_replaced_player FOREIGN KEY(player_id) REFERENCES arena_player(id) ON DELETE CASCADE
) ENGINE=InnoDB;
