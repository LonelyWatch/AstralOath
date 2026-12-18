CREATE TABLE IF NOT EXISTS inventory_hero_flags (
    instance_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL PRIMARY KEY,
    protected_hero BOOLEAN NOT NULL DEFAULT FALSE,
    favorite BOOLEAN NOT NULL DEFAULT FALSE,
    representative BOOLEAN NOT NULL DEFAULT FALSE,
    FOREIGN KEY (instance_id) REFERENCES inventory_hero(instance_id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS hero_transfer_config (
    stars TINYINT UNSIGNED NOT NULL PRIMARY KEY,
    base_gold INT UNSIGNED NOT NULL,
    gold_per_level INT UNSIGNED NOT NULL,
    stones SMALLINT UNSIGNED NOT NULL,
    flower_id VARCHAR(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    flowers SMALLINT UNSIGNED NOT NULL,
    CHECK (stars BETWEEN 1 AND 6),
    CHECK (base_gold BETWEEN 1 AND 1000000 AND gold_per_level <= 100000),
    CHECK (flower_id IN ('ma_elemental_1','ma_elemental_2','ma_elemental_3'))
) ENGINE=InnoDB;

INSERT INTO hero_transfer_config(stars,base_gold,gold_per_level,stones,flower_id,flowers)
VALUES (1,100,10,0,'ma_elemental_1',0), (2,200,25,0,'ma_elemental_1',1),
       (3,600,50,1,'ma_elemental_1',4), (4,3000,100,10,'ma_elemental_2',4),
       (5,10000,200,30,'ma_elemental_3',4), (6,20000,300,30,'ma_elemental_3',8)
ON DUPLICATE KEY UPDATE stars=hero_transfer_config.stars;

INSERT INTO hero_growth_item_config
  (item_id,category,action_id,display_name,description,icon,rarity,effect_value,gold_cost,sort_order,subcategory,type_label)
VALUES ('silverTransmitStones','material','none','银光传承石','通过传送英雄获得的传承石。','token_hero1',3,0,0,202,'currency','传承石')
ON DUPLICATE KEY UPDATE item_id=hero_growth_item_config.item_id;

CREATE TABLE IF NOT EXISTS inventory_hero_transfer (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    request_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    instance_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    template_id CHAR(5) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    level TINYINT UNSIGNED NOT NULL,
    stars TINYINT UNSIGNED NOT NULL,
    PRIMARY KEY (player_id,realm_id,request_id,instance_id),
    FOREIGN KEY (player_id,realm_id,request_id)
        REFERENCES inventory_artifact_operation(player_id,realm_id,request_id) ON DELETE CASCADE
) ENGINE=InnoDB;
