-- 仅登记可由运营邮件发放的道具。具体收件人和发放数量由注册活动决定。
INSERT INTO hero_growth_item_config
    (item_id,category,action_id,display_name,description,icon,rarity,effect_value,gold_cost,sort_order,subcategory,type_label)
VALUES
    ('moonlight_hero_choice','tool','choice','5★月光英雄自选书',
     '可从第一期月光羁绊的6名5★月光英雄中选择并获得1名。','sp_heromselect_3',5,0,0,152,'other','活动奖励')
ON DUPLICATE KEY UPDATE item_id=hero_growth_item_config.item_id;
