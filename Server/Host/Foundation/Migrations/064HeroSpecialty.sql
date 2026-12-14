-- A form unlock belongs to this exact inventory instance, never to its owner's collection.
CREATE TABLE IF NOT EXISTS inventory_hero_specialty (
    instance_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL PRIMARY KEY,
    skystones_paid INT UNSIGNED NOT NULL,
    unlocked_at DATETIME(6) NOT NULL,
    FOREIGN KEY (instance_id) REFERENCES inventory_hero(instance_id) ON DELETE CASCADE
) ENGINE=InnoDB;
