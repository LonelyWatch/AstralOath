CREATE TABLE IF NOT EXISTS merurin_attendance_claim (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    service_day DATE NOT NULL,
    cycle_index INT UNSIGNED NOT NULL,
    day_index TINYINT UNSIGNED NOT NULL,
    consecutive_days INT UNSIGNED NOT NULL,
    reward_id VARCHAR(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    quantity INT UNSIGNED NOT NULL,
    PRIMARY KEY (player_id, realm_id, service_day),
    UNIQUE KEY calendar_day (player_id, realm_id, cycle_index, day_index),
    FOREIGN KEY (player_id) REFERENCES arena_player(id) ON DELETE CASCADE,
    CHECK (day_index BETWEEN 1 AND 28 AND cycle_index >= 1 AND quantity >= 1 AND consecutive_days >= 1)
) ENGINE=InnoDB;
