-- New accounts start at Rank 1's configured energy cap.
SET @rank_initial_energy_ddl = IF(EXISTS (
    SELECT 1 FROM information_schema.columns WHERE table_schema=DATABASE()
    AND table_name='player_rank_rule' AND column_name='initial_energy'),
    'ALTER TABLE player_rank_rule DROP CHECK player_rank_rule_chk_2, DROP COLUMN initial_energy',
    'SELECT 1');
PREPARE rank_initial_energy_column FROM @rank_initial_energy_ddl;
EXECUTE rank_initial_energy_column;
DEALLOCATE PREPARE rank_initial_energy_column;
