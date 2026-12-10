CREATE TABLE dungeon_squad_rule (
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL PRIMARY KEY,
    squad_count SMALLINT UNSIGNED NOT NULL,
    name_pattern VARCHAR(96) NOT NULL,
    CHECK (squad_count > 0)
) ENGINE=InnoDB;

CREATE TABLE dungeon_squad (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    number SMALLINT UNSIGNED NOT NULL,
    PRIMARY KEY(player_id,realm_id,number),
    FOREIGN KEY(player_id) REFERENCES arena_player(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE dungeon_squad_member (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    number SMALLINT UNSIGNED NOT NULL,
    slot TINYINT UNSIGNED NOT NULL,
    instance_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NULL,
    PRIMARY KEY(player_id,realm_id,number,slot),
    UNIQUE KEY dungeon_squad_hero(player_id,realm_id,number,instance_id),
    CHECK (slot BETWEEN 1 AND 4),
    FOREIGN KEY(player_id,realm_id,number) REFERENCES dungeon_squad(player_id,realm_id,number) ON DELETE CASCADE,
    FOREIGN KEY(instance_id) REFERENCES inventory_hero(instance_id) ON DELETE SET NULL
) ENGINE=InnoDB;

CREATE TABLE dungeon_squad_selected (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    number SMALLINT UNSIGNED NOT NULL,
    PRIMARY KEY(player_id,realm_id),
    FOREIGN KEY(player_id) REFERENCES arena_player(id) ON DELETE CASCADE
) ENGINE=InnoDB;

-- Generated from Config/Dungeons/Squads.json by Tools/Dungeons/TestSquads.py.
INSERT INTO dungeon_squad_rule(realm_id,squad_count,name_pattern) VALUES('undying-memory',5,CONVERT(0xE9989FE4BC8D7B6E756D6265727D USING utf8mb4));
