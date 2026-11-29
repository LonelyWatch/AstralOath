-- Preserve all battle seeds, commands, first clears and rewards when retiring the mode.
SET @tower_mode_ddl = IF(
    EXISTS (SELECT 1 FROM information_schema.columns
            WHERE table_schema = DATABASE() AND table_name = 'arena_tower_battle' AND column_name = 'quick'),
    'ALTER TABLE arena_tower_battle DROP COLUMN quick',
    'SELECT 1'
);
PREPARE tower_mode_change FROM @tower_mode_ddl;
EXECUTE tower_mode_change;
DEALLOCATE PREPARE tower_mode_change;
