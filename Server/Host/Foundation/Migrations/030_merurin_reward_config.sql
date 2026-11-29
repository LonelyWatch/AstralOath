CREATE TABLE IF NOT EXISTS merurin_attendance_item_config (
    item_id VARCHAR(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL PRIMARY KEY,
    kind VARCHAR(12) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    rarity TINYINT UNSIGNED NOT NULL,
    display_name VARCHAR(80) NOT NULL,
    icon VARCHAR(96) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    description VARCHAR(512) NOT NULL,
    CHECK (kind IN ('material', 'currency') AND rarity BETWEEN 1 AND 5),
    CHECK (CHAR_LENGTH(TRIM(item_id)) BETWEEN 1 AND 24 AND CHAR_LENGTH(TRIM(icon)) > 0),
    CHECK (CHAR_LENGTH(TRIM(display_name)) > 0 AND CHAR_LENGTH(TRIM(description)) > 0)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS merurin_attendance_reward_config (
    day_index TINYINT UNSIGNED NOT NULL PRIMARY KEY,
    item_id VARCHAR(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    quantity INT UNSIGNED NOT NULL,
    FOREIGN KEY (item_id) REFERENCES merurin_attendance_item_config(item_id),
    CHECK (day_index BETWEEN 1 AND 28 AND quantity BETWEEN 1 AND 1000000000)
) ENGINE=InnoDB;

INSERT INTO merurin_attendance_item_config (item_id,kind,rarity,display_name,icon,description) VALUES
    ('leif', 'material', 3, '生命之叶', 'token_light', '蕴含生命力的叶子，可用于补充行动力。'),
    ('gold', 'material', 1, '金币', 'token_gold', '用于装备强化、购买商品等用途的货币。'),
    ('ma_est4e', 'material', 4, '上级装备强化石', 'icon_eq_stone_equip_2', '用于提升装备强化等级的材料。'),
    ('bookmarks', 'currency', 3, '誓约书签', 'token_ticket_rare', '用于誓约召唤的书签。'),
    ('ma_moragora1', 'material', 3, '魔罗戈拉', 'ma_moragora1', '用于强化英雄技能的珍贵材料。'),
    ('skystones', 'currency', 3, '天空石', 'token_crystal', '可用于兑换召唤书签等物品的宝石。'),
    ('ma_elemental_2', 'material', 3, '上级精灵之花', 'ma_elemental_2', '用于英雄升星的精灵之花。'),
    ('mysticMedals', 'currency', 4, '神秘奖牌', 'token_ticket_special', '用于神秘召唤的奖牌。'),
    ('sp_artibox_3', 'material', 4, '神器召唤券', 'sp_artibox_3', '用于获得神器的召唤券。'),
    ('sp_herobox_3', 'material', 4, '英雄召唤券', 'sp_herobox_3', '用于获得英雄的召唤券。'),
    ('galaxyBookmarks', 'currency', 5, '银河书签', 'token_ticket_moon', '用于月光召唤的书签。')
ON DUPLICATE KEY UPDATE item_id=merurin_attendance_item_config.item_id;

INSERT INTO merurin_attendance_reward_config (day_index,item_id,quantity) VALUES
    (1, 'leif', 2),
    (2, 'gold', 100000),
    (3, 'ma_est4e', 3),
    (4, 'bookmarks', 10),
    (5, 'ma_moragora1', 1),
    (6, 'skystones', 100),
    (7, 'ma_elemental_2', 4),
    (8, 'leif', 2),
    (9, 'gold', 100000),
    (10, 'ma_est4e', 3),
    (11, 'mysticMedals', 50),
    (12, 'ma_moragora1', 1),
    (13, 'skystones', 100),
    (14, 'sp_artibox_3', 1),
    (15, 'leif', 2),
    (16, 'gold', 100000),
    (17, 'ma_est4e', 3),
    (18, 'bookmarks', 10),
    (19, 'ma_moragora1', 1),
    (20, 'skystones', 100),
    (21, 'sp_herobox_3', 1),
    (22, 'leif', 2),
    (23, 'gold', 100000),
    (24, 'ma_est4e', 3),
    (25, 'mysticMedals', 50),
    (26, 'ma_moragora1', 1),
    (27, 'skystones', 100),
    (28, 'galaxyBookmarks', 5)
ON DUPLICATE KEY UPDATE day_index=merurin_attendance_reward_config.day_index;

-- Retain item definitions for historical receipts if a calendar slot is reassigned.
SET @attendance_claim_item_fk = IF(
    EXISTS (SELECT 1 FROM information_schema.table_constraints
            WHERE constraint_schema = DATABASE() AND table_name = 'merurin_attendance_claim'
              AND constraint_name = 'fk_merurin_claim_item'),
    'SELECT 1',
    'ALTER TABLE merurin_attendance_claim ADD CONSTRAINT fk_merurin_claim_item FOREIGN KEY (reward_id) REFERENCES merurin_attendance_item_config(item_id)'
);
PREPARE attendance_claim_item FROM @attendance_claim_item_fk;
EXECUTE attendance_claim_item;
DEALLOCATE PREPARE attendance_claim_item;
