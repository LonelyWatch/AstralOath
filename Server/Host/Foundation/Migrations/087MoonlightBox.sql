-- 只改背包物品的显示名。沿用 086 的物品键，已有库存、已寄出和待投递邮件、活动版本均保持原样。
UPDATE hero_growth_item_config SET display_name='5★月光英雄自选箱'
WHERE item_id='moonlight_hero_choice' AND display_name='5★月光英雄自选书';
