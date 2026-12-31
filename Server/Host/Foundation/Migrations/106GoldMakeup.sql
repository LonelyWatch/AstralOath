-- 每个角色档案只登记一次。余额含已经寄出但尚未领取的部分，分期只动已核对的金额。
CREATE TABLE IF NOT EXISTS dungeon_gold_makeup (
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    total_gold DECIMAL(28,0) NOT NULL,
    unclaimed_gold DECIMAL(28,0) NOT NULL,
    battles BIGINT UNSIGNED NOT NULL,
    sweeps BIGINT UNSIGNED NOT NULL,
    sweep_runs BIGINT UNSIGNED NOT NULL,
    delivery_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NULL,
    created_at DATETIME(6) NOT NULL,
    PRIMARY KEY (realm_id,player_id),
    UNIQUE KEY ux_gold_makeup_delivery (delivery_id),
    CONSTRAINT fk_gold_makeup_owner FOREIGN KEY (player_id) REFERENCES arena_player(id) ON DELETE CASCADE,
    CHECK (total_gold>0 AND unclaimed_gold BETWEEN 0 AND total_gold),
    CHECK (unclaimed_gold>0 OR delivery_id IS NULL)
) ENGINE=InnoDB;
