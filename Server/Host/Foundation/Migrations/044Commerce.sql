-- Purchased flags may exceed their natural recovery cap; never truncate that stock.
ALTER TABLE arena_tower_player MODIFY flags INT UNSIGNED NOT NULL DEFAULT 5;

CREATE TABLE IF NOT EXISTS commerce_exchange (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    request_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    category VARCHAR(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    offer_id VARCHAR(48) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    period_key VARCHAR(12) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    purchase_quantity INT UNSIGNED NOT NULL,
    cost_currency VARCHAR(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    cost_quantity INT UNSIGNED NOT NULL,
    grant_resource VARCHAR(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    grant_quantity INT UNSIGNED NOT NULL,
    fingerprint BINARY(32) NOT NULL,
    receipt JSON NOT NULL,
    created_at DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
    PRIMARY KEY(player_id,realm_id,request_id),
    INDEX commerce_quota(player_id,realm_id,offer_id,period_key),
    FOREIGN KEY(player_id) REFERENCES arena_player(id) ON DELETE CASCADE
) ENGINE=InnoDB;
