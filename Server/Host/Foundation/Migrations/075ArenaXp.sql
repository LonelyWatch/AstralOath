UPDATE player_rank_rule
SET victory_base = 10,
    victory_per_stage = 0,
    first_clear_base = 0,
    first_clear_stage_squared = 0
WHERE id = 1;
