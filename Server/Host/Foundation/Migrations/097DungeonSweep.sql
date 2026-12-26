-- 历史首通永久解锁扫荡。只认同角色、区服、关卡已结算的实战胜利，
-- 即使其后失败或放弃也保留资格。不修改连胜统计、战斗和扫荡回执。
INSERT INTO dungeon_progress(player_id,realm_id,stage_id,streak,unlocked)
SELECT DISTINCT player_id,realm_id,stage_id,0,1
  FROM dungeon_battle
 WHERE outcome=1 AND abandoned=0
ON DUPLICATE KEY UPDATE unlocked=1;
