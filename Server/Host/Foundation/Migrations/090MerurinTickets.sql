-- 保留旧库存与已寄出邮件中的物品编号，启用与商店 4-5★ 召唤券一致的随机兑换。effect_value 为五星百分比。
UPDATE hero_growth_item_config
SET action_id = 'choice', effect_value = 15
WHERE item_id IN ('sp_herobox_3', 'sp_artibox_3')
  AND category = 'tool' AND action_id = 'none' AND effect_value = 0;
