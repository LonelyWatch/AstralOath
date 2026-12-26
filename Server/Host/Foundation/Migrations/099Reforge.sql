-- 将熔晶登记到现有制作材料目录，余额仍沿用背包流水。仅登记新物品，不改动玩家已有余额。
INSERT INTO hero_growth_item_config
    (item_id,category,action_id,display_name,description,icon,rarity,effect_value,gold_cost,sort_order,subcategory,type_label)
VALUES ('reforge_crystal','material','none','星辉熔晶',
    '用于将强化至 +15 的 85 级装备重铸至 90 级。可在装备或饰品副本的难度 6、7 获得。',
    'reforge_crystal',5,0,0,141,'craft','重铸材料')
ON DUPLICATE KEY UPDATE item_id=hero_growth_item_config.item_id;
