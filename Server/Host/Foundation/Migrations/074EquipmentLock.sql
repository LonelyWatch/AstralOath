CREATE TABLE IF NOT EXISTS inventory_equipment_lock (
    instance_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL PRIMARY KEY,
    FOREIGN KEY (instance_id) REFERENCES inventory_equipment(instance_id) ON DELETE CASCADE
) ENGINE=InnoDB;
