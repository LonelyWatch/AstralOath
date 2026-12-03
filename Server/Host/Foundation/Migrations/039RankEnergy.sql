CREATE TABLE IF NOT EXISTS player_rank_rule (
    id TINYINT UNSIGNED NOT NULL PRIMARY KEY,
    initial_energy INT NOT NULL,
    recovery_seconds INT NOT NULL,
    recovery_amount INT NOT NULL,
    absolute_energy_cap INT NOT NULL,
    victory_base INT NOT NULL,
    victory_per_stage INT NOT NULL,
    first_clear_base INT NOT NULL,
    first_clear_stage_squared INT NOT NULL,
    CHECK (id = 1),
    CHECK (initial_energy >= 0 AND initial_energy <= absolute_energy_cap),
    CHECK (recovery_seconds > 0 AND recovery_amount > 0 AND recovery_amount <= absolute_energy_cap),
    CHECK (absolute_energy_cap BETWEEN 1 AND 1000000000),
    CHECK (victory_base > 0 AND victory_per_stage >= 0 AND first_clear_base >= 0 AND first_clear_stage_squared >= 0)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS player_rank_level_config (
    `rank` INT UNSIGNED NOT NULL PRIMARY KEY,
    experience BIGINT UNSIGNED NOT NULL,
    energy_cap INT NOT NULL,
    CHECK (`rank` BETWEEN 1 AND 1000),
    CHECK (experience <= 9223372036854775807),
    CHECK (energy_cap > 0)
) ENGINE=InnoDB;

INSERT IGNORE INTO player_rank_rule
    (id, initial_energy, recovery_seconds, recovery_amount, absolute_energy_cap,
     victory_base, victory_per_stage, first_clear_base, first_clear_stage_squared)
VALUES (1, 75, 240, 1, 1000000000, 300, 100, 600, 100);

INSERT IGNORE INTO player_rank_level_config (`rank`, experience, energy_cap) VALUES
    (1, 0, 150), (2, 900, 150), (3, 1360, 150), (4, 2300, 150), (5, 3800, 161),
    (6, 6070, 161), (7, 9360, 161), (8, 13960, 161), (9, 20200, 161), (10, 28450, 172),
    (11, 39120, 172), (12, 52660, 172), (13, 69560, 172), (14, 90350, 172), (15, 115600, 183),
    (16, 145920, 183), (17, 181960, 183), (18, 224410, 183), (19, 274000, 183), (20, 331500, 194),
    (21, 397720, 194), (22, 473510, 194), (23, 559760, 194), (24, 657400, 194), (25, 767400, 205),
    (26, 890770, 205), (27, 1028560, 205), (28, 1181860, 205), (29, 1351800, 205), (30, 1539550, 216),
    (31, 1746320, 216), (32, 1973360, 216), (33, 2221960, 216), (34, 2493450, 216), (35, 2789200, 228),
    (36, 3110620, 228), (37, 3459160, 228), (38, 3836310, 228), (39, 4243600, 228), (40, 4682600, 240),
    (41, 5154920, 240), (42, 5662210, 240), (43, 6206160, 240), (44, 6788500, 240), (45, 7411000, 252),
    (46, 8075470, 252), (47, 8783760, 252), (48, 9537760, 252), (49, 10339400, 252), (50, 11190650, 264),
    (51, 12093520, 264), (52, 13050060, 264), (53, 14062360, 264), (54, 15132550, 264), (55, 16262800, 276),
    (56, 17455320, 276), (57, 18712360, 276), (58, 20036210, 276), (59, 21429200, 276), (60, 22893740, 288),
    (61, 24728876, 288), (62, 26931039, 288), (63, 30234283, 288), (64, 34638609, 288), (65, 40144017, 300),
    (66, 45814587, 300), (67, 51655274, 300), (68, 57671181, 300), (69, 64000000, 300), (70, 70500000, 312);

CREATE TABLE IF NOT EXISTS player_energy_clock (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    recovery_at DATETIME(6) NULL,
    natural_cap INT NOT NULL,
    absolute_cap INT NOT NULL,
    recovery_seconds INT NOT NULL,
    recovery_amount INT NOT NULL,
    revision BIGINT UNSIGNED NOT NULL DEFAULT 0,
    grant_through_rank INT UNSIGNED NOT NULL,
    PRIMARY KEY (player_id, realm_id),
    CONSTRAINT player_energy_clock_player_fk FOREIGN KEY (player_id) REFERENCES arena_player(id) ON DELETE CASCADE,
    CHECK (natural_cap > 0 AND natural_cap <= absolute_cap),
    CHECK (recovery_seconds > 0 AND recovery_amount > 0 AND recovery_amount <= absolute_cap),
    CHECK (grant_through_rank BETWEEN 1 AND 1000)
) ENGINE=InnoDB;

-- Initialize the clock and reward watermark without rewriting existing XP or wallet balances.
INSERT IGNORE INTO player_energy_clock
    (player_id, realm_id, recovery_at, natural_cap, absolute_cap, recovery_seconds, recovery_amount, grant_through_rank)
SELECT player.id, 'undying-memory',
       CASE WHEN COALESCE(material.balance, 0) < level_config.energy_cap THEN UTC_TIMESTAMP(6) END,
       level_config.energy_cap, rule.absolute_energy_cap, rule.recovery_seconds, rule.recovery_amount, level_config.`rank`
FROM arena_player player
LEFT JOIN (
    SELECT progress.player_id, MAX(eligible.`rank`) AS current_rank
    FROM player_rank_progress progress
    JOIN player_rank_level_config eligible ON eligible.experience <= progress.experience
    WHERE progress.realm_id = 'undying-memory'
    GROUP BY progress.player_id
) existing ON existing.player_id = player.id
JOIN player_rank_level_config level_config ON level_config.`rank` = COALESCE(existing.current_rank, 1)
CROSS JOIN player_rank_rule rule
LEFT JOIN inventory_artifact_material material
    ON material.player_id = player.id AND material.realm_id = 'undying-memory' AND material.material_id = 'energy'
WHERE rule.id = 1;
