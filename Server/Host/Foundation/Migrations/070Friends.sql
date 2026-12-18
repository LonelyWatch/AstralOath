-- One row per unordered pair. A request has a direction until the recipient accepts.
CREATE TABLE IF NOT EXISTS player_friend (
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    low_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    high_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    low_sent BOOLEAN NOT NULL,
    relation_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    requested_at DATETIME(6) NOT NULL,
    accepted_at DATETIME(6) NULL,
    PRIMARY KEY (realm_id, low_id, high_id),
    INDEX friend_by_high (realm_id, high_id, low_id),
    UNIQUE KEY friend_relation_id (relation_id),
    CHECK (low_id < high_id),
    FOREIGN KEY (low_id) REFERENCES arena_player(id) ON DELETE CASCADE,
    FOREIGN KEY (high_id) REFERENCES arena_player(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS player_friend_operation (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    request_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    fingerprint BINARY(32) NOT NULL,
    receipt JSON NOT NULL,
    PRIMARY KEY (player_id, realm_id, request_id),
    FOREIGN KEY (player_id) REFERENCES arena_player(id) ON DELETE CASCADE
) ENGINE=InnoDB;
