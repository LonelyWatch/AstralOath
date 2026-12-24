-- Selection and first successful draw belong to a player, realm and event period.
CREATE TABLE IF NOT EXISTS summon_group_progress (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    period_id CHAR(48) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    heroes JSON NOT NULL,
    selection_version BIGINT NOT NULL,
    first_draw_utc DATETIME(6) NULL,
    coins INT NOT NULL DEFAULT 0,
    PRIMARY KEY (player_id, realm_id, period_id),
    CONSTRAINT summon_group_owner FOREIGN KEY (player_id, realm_id)
        REFERENCES summon_wallet(player_id, realm_id) ON DELETE CASCADE,
    CONSTRAINT summon_group_selection CHECK (JSON_LENGTH(heroes) = 3 AND selection_version > 0),
    CONSTRAINT summon_group_coins CHECK (coins >= 0 AND (first_draw_utc IS NOT NULL OR coins = 0))
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS summon_group_purchase (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    period_id CHAR(48) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    request_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    offer_id VARCHAR(48) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    quantity INT NOT NULL,
    cost INT NOT NULL,
    currency VARCHAR(12) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    purchased_utc DATETIME(6) NOT NULL,
    PRIMARY KEY (player_id, realm_id, request_id),
    INDEX summon_group_limit (player_id, realm_id, period_id, offer_id),
    CONSTRAINT summon_group_period FOREIGN KEY (player_id, realm_id, period_id)
        REFERENCES summon_group_progress(player_id, realm_id, period_id) ON DELETE CASCADE,
    CONSTRAINT summon_group_purchase_cost CHECK (quantity > 0 AND cost > 0 AND currency IN ('coins','powder'))
) ENGINE=InnoDB;
