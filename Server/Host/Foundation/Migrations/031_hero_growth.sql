CREATE TABLE IF NOT EXISTS hero_growth_item_config (
    item_id VARCHAR(24) CHARACTER SET ascii COLLATE ascii_bin PRIMARY KEY,
    category VARCHAR(16) NOT NULL, action_id VARCHAR(16) NOT NULL,
    display_name VARCHAR(80) NOT NULL, description VARCHAR(1024) NOT NULL, icon VARCHAR(96) NOT NULL,
    rarity TINYINT UNSIGNED NOT NULL, effect_value INT UNSIGNED NOT NULL,
    gold_cost INT UNSIGNED NOT NULL, sort_order SMALLINT UNSIGNED NOT NULL,
    CHECK (category IN ('material','tool')), CHECK (action_id IN ('none','level','promote','ascend','awaken')),
    CHECK (rarity BETWEEN 1 AND 6)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
CREATE TABLE IF NOT EXISTS hero_growth_level_config (
    native_stars TINYINT UNSIGNED NOT NULL, level TINYINT UNSIGNED NOT NULL,
    next_xp INT UNSIGNED NOT NULL, PRIMARY KEY (native_stars,level),
    CHECK (native_stars BETWEEN 1 AND 6 AND level BETWEEN 1 AND 60)
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS hero_growth_promotion_config (
    from_stars TINYINT UNSIGNED PRIMARY KEY, item_id VARCHAR(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    quantity INT UNSIGNED NOT NULL, gold_cost INT UNSIGNED NOT NULL,
    FOREIGN KEY(item_id) REFERENCES hero_growth_item_config(item_id),
    CHECK (from_stars BETWEEN 1 AND 5 AND quantity > 0)
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS hero_growth_skill_cost_config (
    skill_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL, step TINYINT UNSIGNED NOT NULL,
    gold_cost INT UNSIGNED NOT NULL, mola_count INT UNSIGNED NOT NULL, material_id VARCHAR(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL DEFAULT 'ma_moragora1', PRIMARY KEY(skill_id,step),
    CHECK (step BETWEEN 1 AND 15)
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS hero_growth_awakening_config (
    hero_id CHAR(5) CHARACTER SET ascii COLLATE ascii_bin NOT NULL, `rank` TINYINT UNSIGNED NOT NULL,
    skill_id VARCHAR(32) NULL, description VARCHAR(2048) NOT NULL, PRIMARY KEY(hero_id,`rank`),
    CHECK (`rank` BETWEEN 1 AND 6)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
CREATE TABLE IF NOT EXISTS inventory_hero_growth (
    instance_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin PRIMARY KEY,
    experience INT UNSIGNED NOT NULL DEFAULT 0, awakenings TINYINT UNSIGNED NOT NULL DEFAULT 0,
    FOREIGN KEY(instance_id) REFERENCES inventory_hero(instance_id) ON DELETE CASCADE,
    CHECK (awakenings <= 6)
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS inventory_hero_skill (
    instance_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL, skill_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    skill_rank TINYINT UNSIGNED NOT NULL, PRIMARY KEY(instance_id,skill_id),
    FOREIGN KEY(instance_id) REFERENCES inventory_hero(instance_id) ON DELETE CASCADE,
    CHECK (skill_rank BETWEEN 1 AND 15)
) ENGINE=InnoDB;
