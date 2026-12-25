-- 065 的匿名约束将连胜限制为 2，且两胜必定解锁。一次 ALTER 原子替换，允许 DDL 提交后重试。
SET @sweep_progress_ddl = IF(EXISTS (
    SELECT 1 FROM information_schema.table_constraints
    WHERE table_schema=DATABASE() AND table_name='dungeon_progress'
      AND constraint_type='CHECK' AND constraint_name='dungeon_progress_chk_1'),
    'ALTER TABLE dungeon_progress
         DROP CHECK dungeon_progress_chk_1,
         ADD CONSTRAINT dungeon_sweep_progress CHECK (streak<=3 AND (streak<3 OR unlocked=1))',
    'SELECT 1');
PREPARE sweep_progress FROM @sweep_progress_ddl;
EXECUTE sweep_progress;
DEALLOCATE PREPARE sweep_progress;

-- 仅按结算顺序统计同关实战。最近一场决定当前进度，历史任意一次三连胜决定永久资格。
-- 进行中和扫荡不计入，旧的两连胜仍保留两次进度。回填不改历史回执。
INSERT INTO dungeon_progress(player_id,realm_id,stage_id,streak,unlocked)
WITH attempts AS (
    SELECT player_id,realm_id,stage_id,
           outcome=1 AND abandoned=0 AS won,
           LAG(outcome=1 AND abandoned=0,1,0) OVER timeline AS previous_win,
           LAG(outcome=1 AND abandoned=0,2,0) OVER timeline AS earlier_win,
           ROW_NUMBER() OVER (
               PARTITION BY player_id,realm_id,stage_id ORDER BY completed_at DESC,created_at DESC,id DESC) AS recent
      FROM dungeon_battle
     WHERE outcome<>0 OR abandoned=1
    WINDOW timeline AS (PARTITION BY player_id,realm_id,stage_id ORDER BY completed_at,created_at,id)
), progress AS (
    SELECT player_id,realm_id,stage_id,
           MAX(IF(recent=1 AND won,1+previous_win*(1+earlier_win),0)) AS current_wins,
           MAX(won AND previous_win AND earlier_win) AS ever_unlocked
      FROM attempts
     GROUP BY player_id,realm_id,stage_id
)
SELECT player_id,realm_id,stage_id,current_wins,ever_unlocked FROM progress
ON DUPLICATE KEY UPDATE streak=progress.current_wins,unlocked=progress.ever_unlocked;
