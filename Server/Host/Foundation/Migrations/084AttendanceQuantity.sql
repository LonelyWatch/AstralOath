-- 同 030 梅露铃签到，所有物品统一采用实际背包和召唤钱包能容纳的正整数范围。
-- 仅修改配置约束，不重写任何数量、历史记录或已寄出的邮件。
SET @attendance_quantity_ddl = IF(EXISTS (
    SELECT 1 FROM information_schema.table_constraints
    WHERE table_schema=DATABASE() AND table_name='rookie_attendance_reward_config'
      AND constraint_type='CHECK' AND constraint_name='rookie_reward_quantity'),
    'ALTER TABLE rookie_attendance_reward_config
         DROP CHECK rookie_reward_quantity,
         ADD CONSTRAINT rookie_reward_balance_range CHECK (quantity BETWEEN 1 AND 1000000000)',
    'SELECT 1');
PREPARE attendance_quantity FROM @attendance_quantity_ddl;
EXECUTE attendance_quantity;
DEALLOCATE PREPARE attendance_quantity;
