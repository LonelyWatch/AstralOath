-- 031 created the action check anonymously. Replace that check atomically once.
SET @rookie_action_ddl = IF(EXISTS (
    SELECT 1 FROM information_schema.check_constraints
    WHERE constraint_schema = DATABASE() AND constraint_name='hero_growth_item_config_chk_2'
      AND check_clause LIKE '%action_id%'),
    'ALTER TABLE hero_growth_item_config DROP CHECK hero_growth_item_config_chk_2, ADD CONSTRAINT growth_item_action CHECK (action_id IN (''none'',''level'',''promote'',''ascend'',''awaken'',''choice''))',
    'SELECT 1');
PREPARE rookie_action FROM @rookie_action_ddl;
EXECUTE rookie_action;
DEALLOCATE PREPARE rookie_action;

-- Bag identities are shared with mail. Keep live descriptions and prices on re-entry.
INSERT INTO hero_growth_item_config
  (item_id,category,action_id,display_name,description,icon,rarity,effect_value,gold_cost,sort_order,subcategory,type_label)
VALUES
  ('rookie_hero_choice','tool','choice','5★英雄自选箱','可选择并获得一名5★英雄。','sp_promotion_5starbox',5,0,0,150,'other','活动奖励'),
  ('rookie_artifact_choice','tool','choice','5★神器自选箱','可选择并获得一件5★神器。','sp_promotion_5starbox',5,0,0,151,'other','活动奖励'),
  ('epicBookmarks','material','none','史诗书签','可用于誓约召唤。','token_ticket_rare_2',3,0,0,201,'currency','召唤')
ON DUPLICATE KEY UPDATE item_id=hero_growth_item_config.item_id;

-- These optional labels override the short bag descriptions only on this calendar.
CREATE TABLE IF NOT EXISTS rookie_attendance_item_info (
    item_id VARCHAR(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL PRIMARY KEY,
    kind_label VARCHAR(64) NOT NULL,
    description VARCHAR(1024) NULL,
    FOREIGN KEY (item_id) REFERENCES hero_growth_item_config(item_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

INSERT INTO rookie_attendance_item_info(item_id,kind_label,description) VALUES
  ('ma_m8021','英雄升等材料','升华为协助成长的强力气息，可大幅提升英雄经验值。'),
  ('ma_m8031','英雄升等材料','升华为协助成长的强力气息，可大幅提升英雄经验值。'),
  ('bookmarks','召唤','可帮助继承者翻启特别之页召唤出英雄的书签。'),
  ('ma_moragora1','强化技能材料','发出怪声的摇晃草根'),
  ('ma_gradejump_1','英雄升级材料',NULL),
  ('ma_awakenjump_1','觉醒材料',NULL),
  ('ma_est4e','装备强化材料',NULL),
  ('gold','货币',NULL),
  ('skystones','货币',NULL),
  ('leif','货币','被誉为神之点心的天上食材。可换取各种入场券。')
ON DUPLICATE KEY UPDATE item_id=rookie_attendance_item_info.item_id;

-- Day zero contains the two additional rewards earned starting at streak two.
CREATE TABLE IF NOT EXISTS rookie_attendance_reward_config (
    day_index TINYINT UNSIGNED NOT NULL,
    slot_index TINYINT UNSIGNED NOT NULL,
    item_id VARCHAR(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    quantity INT UNSIGNED NOT NULL,
    required_rank SMALLINT UNSIGNED NOT NULL,
    PRIMARY KEY(day_index,slot_index),
    FOREIGN KEY (item_id) REFERENCES hero_growth_item_config(item_id),
    CHECK (quantity BETWEEN 1 AND 1000000),
    CHECK ((day_index BETWEEN 1 AND 14 AND slot_index=1 AND required_rank BETWEEN 1 AND 1000)
        OR (day_index=0 AND slot_index IN (1,2) AND required_rank=0))
) ENGINE=InnoDB;

INSERT INTO rookie_attendance_reward_config(day_index,slot_index,item_id,quantity,required_rank) VALUES
  (0,1,'leif',1,0),
  (0,2,'epicBookmarks',20,0),
  (1,1,'ma_m8021',10,1),
  (2,1,'bookmarks',30,4),
  (3,1,'ma_moragora1',10,8),
  (4,1,'ma_est4e',12,12),
  (5,1,'gold',300000,16),
  (6,1,'ma_gradejump_1',1,20),
  (7,1,'rookie_hero_choice',1,24),
  (8,1,'ma_m8031',4,24),
  (9,1,'ma_moragora1',10,24),
  (10,1,'bookmarks',30,24),
  (11,1,'ma_est4e',12,24),
  (12,1,'skystones',500,24),
  (13,1,'ma_awakenjump_1',1,24),
  (14,1,'rookie_artifact_choice',1,24)
ON DUPLICATE KEY UPDATE day_index=rookie_attendance_reward_config.day_index;

-- A row records the login even if rewards are deferred. Only sent days have a frozen grant.
CREATE TABLE IF NOT EXISTS rookie_attendance_login (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    service_day DATE NOT NULL,
    day_index TINYINT UNSIGNED NOT NULL,
    consecutive_days TINYINT UNSIGNED NOT NULL,
    delivery_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NULL,
    item_id VARCHAR(24) CHARACTER SET ascii COLLATE ascii_bin NULL,
    quantity INT UNSIGNED NULL,
    required_rank SMALLINT UNSIGNED NULL,
    PRIMARY KEY(player_id,realm_id,service_day),
    UNIQUE KEY rookie_day(player_id,realm_id,day_index),
    FOREIGN KEY (player_id) REFERENCES arena_player(id) ON DELETE CASCADE,
    FOREIGN KEY (item_id) REFERENCES hero_growth_item_config(item_id),
    CHECK (day_index BETWEEN 1 AND 14 AND consecutive_days BETWEEN 1 AND day_index),
    CHECK ((delivery_id IS NULL AND item_id IS NULL AND quantity IS NULL AND required_rank IS NULL)
        OR (delivery_id IS NOT NULL AND item_id IS NOT NULL AND quantity IS NOT NULL AND required_rank IS NOT NULL))
) ENGINE=InnoDB;
