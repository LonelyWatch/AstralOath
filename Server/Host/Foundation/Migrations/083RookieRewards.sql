-- 第五天的金币升至 120 万。仅放宽萌新签到金币一项，其他物品保留 068 的数量上限。
SET @rookie_quantity_ddl = IF(EXISTS (
    SELECT 1 FROM information_schema.check_constraints
    WHERE constraint_schema=DATABASE() AND constraint_name='rookie_attendance_reward_config_chk_1'
      AND check_clause LIKE '%quantity%'),
    'ALTER TABLE rookie_attendance_reward_config
         DROP CHECK rookie_attendance_reward_config_chk_1,
         ADD CONSTRAINT rookie_reward_quantity CHECK
             (quantity BETWEEN 1 AND IF(item_id=''gold'',1200000,1000000))',
    'SELECT 1');
PREPARE rookie_quantity FROM @rookie_quantity_ddl;
EXECUTE rookie_quantity;
DEALLOCATE PREPARE rookie_quantity;

-- 按 068 的物品及原数量匹配，重跑时不会再乘四。保留自定义格子、天空石、历史账本和已寄出的邮件。
UPDATE rookie_attendance_reward_config
SET quantity = CASE
    WHEN item_id='ma_moragora1' THEN 80
    WHEN item_id IN ('rookie_hero_choice','rookie_artifact_choice') THEN 2
    ELSE quantity * 4
END
WHERE (day_index,slot_index,item_id,quantity) IN (
    (0,1,'leif',1),
    (0,2,'epicBookmarks',20),
    (1,1,'ma_m8021',10),
    (2,1,'bookmarks',30),
    (3,1,'ma_moragora1',10),
    (4,1,'ma_est4e',12),
    (5,1,'gold',300000),
    (6,1,'ma_gradejump_1',1),
    (7,1,'rookie_hero_choice',1),
    (8,1,'ma_m8031',4),
    (9,1,'ma_moragora1',10),
    (10,1,'bookmarks',30),
    (11,1,'ma_est4e',12),
    (13,1,'ma_awakenjump_1',1),
    (14,1,'rookie_artifact_choice',1)
);
