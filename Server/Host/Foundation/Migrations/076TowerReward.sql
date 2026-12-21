-- Old battles have no per-battle reward breakdown. Keep their receipts NULL.
SET @tower_reward_ddl = IF(EXISTS (
    SELECT 1 FROM information_schema.columns
    WHERE table_schema = DATABASE() AND table_name = 'arena_tower_battle' AND column_name = 'reward_receipt'),
    'SELECT 1',
    'ALTER TABLE arena_tower_battle ADD COLUMN reward_receipt JSON NULL');
PREPARE tower_reward_column FROM @tower_reward_ddl;
EXECUTE tower_reward_column;
DEALLOCATE PREPARE tower_reward_column;
