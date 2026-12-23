-- Existing misses are the five-star counter on the mystic banner. The other
-- counter remains frozen until that grade is selected. This ALTER is atomic.
SET @summon_progress_ddl = IF(EXISTS (
    SELECT 1 FROM information_schema.columns
    WHERE table_schema = DATABASE() AND table_name = 'summon_pity' AND column_name = 'four_misses'
), 'SELECT 1', 'ALTER TABLE summon_pity
    ADD four_misses INT UNSIGNED NOT NULL DEFAULT 0,
    ADD selected_five VARCHAR(24) CHARACTER SET ascii COLLATE ascii_bin NULL,
    ADD selected_four VARCHAR(24) CHARACTER SET ascii COLLATE ascii_bin NULL,
    ADD guarantee_stars TINYINT UNSIGNED NOT NULL DEFAULT 5,
    ADD selection_version BIGINT NOT NULL DEFAULT 0,
    ADD bonus_progress INT UNSIGNED NOT NULL DEFAULT 0,
    ADD CONSTRAINT summon_guarantee_grade CHECK (guarantee_stars IN (4,5))');
PREPARE summon_progress_columns FROM @summon_progress_ddl;
EXECUTE summon_progress_columns;
DEALLOCATE PREPARE summon_progress_columns;

-- The selectable banner keeps one key across changes to its candidate list.
UPDATE summon_pity
SET banner_id = LEFT(SHA2('moonlight||2026-12-02T19:00:00.0000000+00:00', 256), 48)
WHERE banner_id = LEFT(SHA2('moonlight|c2049|2026-12-02T19:00:00.0000000+00:00', 256), 48);
