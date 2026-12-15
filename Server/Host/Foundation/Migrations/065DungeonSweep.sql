-- Sweeps unlock once per player, realm and stage. Defeats and explicit abandons
-- interrupt a streak, but cannot undo a previously earned unlock.
CREATE TABLE IF NOT EXISTS dungeon_progress (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    stage_id VARCHAR(80) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    streak TINYINT UNSIGNED NOT NULL,
    unlocked BOOLEAN NOT NULL,
    PRIMARY KEY (player_id,realm_id,stage_id),
    FOREIGN KEY (player_id) REFERENCES arena_player(id) ON DELETE CASCADE,
    CHECK (streak <= 2 AND (streak < 2 OR unlocked = 1))
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS dungeon_sweep (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    request_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    receipt JSON NOT NULL,
    created_at DATETIME(6) NOT NULL,
    PRIMARY KEY (player_id,realm_id,request_id),
    FOREIGN KEY (player_id) REFERENCES arena_player(id) ON DELETE CASCADE
) ENGINE=InnoDB;

-- BattleOutcome.AllyVictory = 1. Only completed attempts participate, in
-- settlement order. Retrying this migration must not rewrite live progress.
INSERT INTO dungeon_progress(player_id,realm_id,stage_id,streak,unlocked)
WITH attempts AS (
    SELECT player_id,realm_id,stage_id,
           outcome=1 AND abandoned=0 AS won,
           LAG(outcome=1 AND abandoned=0,1,0) OVER (
               PARTITION BY player_id,realm_id,stage_id ORDER BY completed_at,created_at,id) AS previous_win,
           ROW_NUMBER() OVER (
               PARTITION BY player_id,realm_id,stage_id ORDER BY completed_at DESC,created_at DESC,id DESC) AS recent
      FROM dungeon_battle
     WHERE outcome<>0 OR abandoned=1
)
SELECT player_id,realm_id,stage_id,
       MAX(IF(recent=1 AND won,1+previous_win,0)),MAX(won AND previous_win)
  FROM attempts
 GROUP BY player_id,realm_id,stage_id
ON DUPLICATE KEY UPDATE streak=dungeon_progress.streak;
