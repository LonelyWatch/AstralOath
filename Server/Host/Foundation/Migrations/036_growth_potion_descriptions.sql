-- Existing operators can supply their own descriptions. Only replace the two original defaults.
UPDATE hero_growth_item_config
SET description = CONCAT('据说，这是一种能以不明魔力大幅提升能力的秘药。是高价的稀有物品，目前尚未发现副作用。',
                         CHAR(10), CHAR(10), '可以将英雄一次性升级至6★的秘药。')
WHERE item_id = 'ma_gradejump_1' AND description = '使英雄直接升至6星，保留当前等级。';

UPDATE hero_growth_item_config
SET description = CONCAT('据说，这是一种能以不明魔力使人精神焕发的秘药。是高价的稀有物品，目前尚未发现副作用。',
                         CHAR(10), CHAR(10), '可以将英雄一次性觉醒至第6阶段的秘药。')
WHERE item_id = 'ma_awakenjump_1' AND description = '使符合条件的英雄直接觉醒至第6阶段。';
