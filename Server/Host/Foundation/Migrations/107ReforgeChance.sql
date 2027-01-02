-- Catalog SHA256 5b4bf6e8f52cd71096625fadd842bde259226ef057913b8e76c49b834486766c
-- Enemies SHA256 0060a4fc16984cfa909247712bdcc06e461ef23e78f1b43cba2a2c898af5a117
-- Monsters SHA256 cca10add4fdaa0edc638336956ff46e69f45b29683b816787a8fc1a36a76dd50
UPDATE dungeon_config AS dest
JOIN (
    SELECT src.realm_id, src.revision, s.pos,
        COUNT(p.stage_id) OVER (PARTITION BY src.realm_id) AS changed,
        JSON_ARRAYAGG(CASE WHEN p.stage_id IS NULL THEN s.stage ELSE
            JSON_SET(s.stage,'$.fixedRewards',JSON_ARRAY(),'$.chanceRewards',p.bonus) END)
            OVER (PARTITION BY src.realm_id ORDER BY s.pos
                  ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) AS stages
    FROM dungeon_config AS src
    JOIN JSON_TABLE(src.catalog,'$.stages[*]' COLUMNS(
        pos FOR ORDINALITY, stage JSON PATH '$', stage_id VARCHAR(80) PATH '$.id',
        kind VARCHAR(80) PATH '$.typeId', difficulty INT PATH '$.difficulty',
        rewards JSON PATH '$.fixedRewards')) AS s ON TRUE
    LEFT JOIN JSON_TABLE(CAST(CONVERT(0x5B5B2265717569706D656E745F3530222C362C5B7B226964223A227265666F7267655F6372797374616C222C227175616E74697479223A347D5D2C5B7B226964223A227265666F7267655F6372797374616C222C2270726F626162696C6974794270223A323030302C227175616E74697479223A337D5D5D2C5B2265717569706D656E745F3630222C372C5B7B226964223A227265666F7267655F6372797374616C222C227175616E74697479223A387D5D2C5B7B226964223A227265666F7267655F6372797374616C222C2270726F626162696C6974794270223A333030302C227175616E74697479223A347D5D5D5D USING utf8mb4) AS JSON),'$[*]' COLUMNS(
        stage_id VARCHAR(80) PATH '$[0]', difficulty INT PATH '$[1]',
        old_fixed JSON PATH '$[2]', bonus JSON PATH '$[3]')) AS p
        ON BINARY s.stage_id=BINARY p.stage_id AND BINARY s.kind='equipment' AND s.difficulty=p.difficulty
        AND (s.rewards=JSON_ARRAY() OR s.rewards=p.old_fixed)
        AND JSON_CONTAINS_PATH(s.stage,'one','$.chanceRewards')=0
    WHERE src.realm_id='undying-memory'
) AS patch ON dest.realm_id=patch.realm_id AND dest.revision=patch.revision AND patch.pos=1
SET dest.catalog=JSON_SET(dest.catalog,'$.stages',patch.stages,
    '$.rewardIdentities',IF(JSON_CONTAINS(dest.catalog,JSON_OBJECT('id','reforge_crystal'),'$.rewardIdentities'),
        JSON_EXTRACT(dest.catalog,'$.rewardIdentities'),
        JSON_ARRAY_APPEND(JSON_EXTRACT(dest.catalog,'$.rewardIdentities'),'$',
            JSON_OBJECT('id','reforge_crystal','family','reforge','tier',NULL)))),
    dest.revision=patch.revision+1
WHERE patch.changed>0;
