CREATE TABLE IF NOT EXISTS player_rank_progress (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    experience BIGINT UNSIGNED NOT NULL DEFAULT 0,
    PRIMARY KEY(player_id, realm_id),
    FOREIGN KEY(player_id) REFERENCES arena_player(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS arena_tower_player (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    squad_count SMALLINT UNSIGNED NOT NULL DEFAULT 10,
    selected_squad SMALLINT UNSIGNED NOT NULL DEFAULT 1,
    flags TINYINT UNSIGNED NOT NULL DEFAULT 5,
    flag_clock DATETIME(6) NOT NULL,
    win_streak INT UNSIGNED NOT NULL DEFAULT 0,
    PRIMARY KEY(player_id, realm_id),
    FOREIGN KEY(player_id) REFERENCES arena_player(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS arena_tower_squad (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    number SMALLINT UNSIGNED NOT NULL,
    name VARCHAR(24) NOT NULL,
    PRIMARY KEY(player_id, realm_id, number),
    FOREIGN KEY(player_id, realm_id) REFERENCES arena_tower_player(player_id, realm_id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS arena_tower_squad_member (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    number SMALLINT UNSIGNED NOT NULL,
    slot TINYINT UNSIGNED NOT NULL,
    instance_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    PRIMARY KEY(player_id, realm_id, number, slot),
    UNIQUE KEY squad_hero(player_id, realm_id, number, instance_id),
    CHECK (slot BETWEEN 1 AND 4),
    FOREIGN KEY(player_id, realm_id, number) REFERENCES arena_tower_squad(player_id, realm_id, number) ON DELETE CASCADE,
    FOREIGN KEY(instance_id) REFERENCES inventory_hero(instance_id) ON DELETE CASCADE
) ENGINE=InnoDB;
