CREATE TABLE IF NOT EXISTS battle_record (
    id BIGINT UNSIGNED NOT NULL AUTO_INCREMENT PRIMARY KEY,
    source_id VARCHAR(80) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(48) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    mode VARCHAR(12) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    ally_id VARCHAR(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    enemy_id VARCHAR(64) CHARACTER SET ascii COLLATE ascii_bin NULL,
    metadata JSON NOT NULL,
    initial_snapshot JSON NOT NULL,
    final_snapshot JSON NULL,
    outcome TINYINT UNSIGNED NOT NULL DEFAULT 0,
    turns INT UNSIGNED NOT NULL DEFAULT 0,
    started_at DATETIME(6) NOT NULL,
    completed_at DATETIME(6) NULL,
    UNIQUE KEY record_source (source_id),
    KEY record_realm (realm_id, id, completed_at),
    KEY record_ally (realm_id, ally_id, id, completed_at),
    KEY record_enemy (realm_id, enemy_id, id, completed_at)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS battle_replay_step (
    record_id BIGINT UNSIGNED NOT NULL,
    step_index INT UNSIGNED NOT NULL,
    frame JSON NOT NULL,
    PRIMARY KEY (record_id, step_index),
    CONSTRAINT replay_record_fk FOREIGN KEY (record_id) REFERENCES battle_record(id)
) ENGINE=InnoDB;
