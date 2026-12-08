CREATE TABLE IF NOT EXISTS development_tower_unlock (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    target_stage SMALLINT UNSIGNED NOT NULL,
    updated_at DATETIME(6) NOT NULL,
    PRIMARY KEY (player_id, realm_id),
    CONSTRAINT development_tower_owner_fk FOREIGN KEY (player_id) REFERENCES arena_player(id) ON DELETE CASCADE,
    CHECK (target_stage >= 1)
) ENGINE=InnoDB;
