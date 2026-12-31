-- Optional presentation for operator-issued equipment. A sale or account reset removes it with the instance.
CREATE TABLE IF NOT EXISTS inventory_equipment_display (
    instance_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL PRIMARY KEY,
    display_name VARCHAR(40) CHARACTER SET utf8mb4 NULL,
    display_description VARCHAR(240) CHARACTER SET utf8mb4 NULL,
    display_icon VARCHAR(64) CHARACTER SET ascii COLLATE ascii_bin NULL,
    CONSTRAINT equipment_display_item_fk FOREIGN KEY (instance_id)
        REFERENCES inventory_equipment(instance_id) ON DELETE CASCADE
) ENGINE=InnoDB;
