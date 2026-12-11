ALTER TABLE dungeon_squad_rule ADD COLUMN max_count SMALLINT UNSIGNED NULL;

-- Generated from Config/Dungeons/Squads.json by Tools/Dungeons/TestSquads.py.
UPDATE dungeon_squad_rule SET max_count=GREATEST(squad_count,20);
UPDATE dungeon_squad_rule SET squad_count=5,max_count=20,name_pattern=CONVERT(0xE9989FE4BC8D7B6E756D6265727D USING utf8mb4) WHERE realm_id='undying-memory';

ALTER TABLE dungeon_squad_rule MODIFY COLUMN max_count SMALLINT UNSIGNED NOT NULL;
ALTER TABLE dungeon_squad_selected ADD COLUMN squad_count SMALLINT UNSIGNED NULL;
INSERT IGNORE INTO dungeon_squad_selected(player_id,realm_id,number)
SELECT DISTINCT player_id,realm_id,1 FROM dungeon_squad;
UPDATE dungeon_squad_selected p JOIN dungeon_squad_rule r ON r.realm_id=p.realm_id
SET p.squad_count=GREATEST(r.squad_count,p.number,COALESCE((SELECT MAX(s.number) FROM dungeon_squad s
WHERE s.player_id=p.player_id AND s.realm_id=p.realm_id),0));
ALTER TABLE dungeon_squad_selected MODIFY COLUMN squad_count SMALLINT UNSIGNED NOT NULL;
ALTER TABLE dungeon_squad ADD COLUMN name VARCHAR(64) NULL;
