-- Controls the inventory tab of each item independently from its spend/use action.
SET @growth_bag_ddl = IF(EXISTS (
    SELECT 1 FROM information_schema.columns WHERE table_schema=DATABASE()
    AND table_name='hero_growth_item_config' AND column_name='subcategory'),
    'SELECT 1','ALTER TABLE hero_growth_item_config ADD subcategory VARCHAR(16) NOT NULL DEFAULT ''growth''');
PREPARE growth_bag_columns FROM @growth_bag_ddl;
EXECUTE growth_bag_columns;
DEALLOCATE PREPARE growth_bag_columns;
INSERT INTO hero_growth_item_config
    (item_id,category,action_id,display_name,description,icon,rarity,effect_value,gold_cost,sort_order,subcategory)
SELECT item_id,IF(item_id IN ('sp_artibox_3','sp_herobox_3'),'tool','material'),'none',display_name,description,icon,rarity,0,0,200,
       CASE WHEN item_id='ma_est4e' THEN 'enhance' WHEN kind='currency' OR item_id IN ('gold','leif') THEN 'currency' ELSE 'other' END
FROM merurin_attendance_item_config
WHERE item_id NOT IN ('ma_moragora1','ma_elemental_2')
ON DUPLICATE KEY UPDATE item_id=hero_growth_item_config.item_id;
