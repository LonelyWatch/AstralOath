SET @growth_label_ddl = IF(EXISTS (
    SELECT 1 FROM information_schema.columns WHERE table_schema=DATABASE()
    AND table_name='hero_growth_item_config' AND column_name='type_label'),
    'SELECT 1','ALTER TABLE hero_growth_item_config ADD type_label VARCHAR(64) NOT NULL DEFAULT ''''');
PREPARE growth_label_column FROM @growth_label_ddl;
EXECUTE growth_label_column;
DEALLOCATE PREPARE growth_label_column;

INSERT INTO hero_growth_item_config
    (item_id, category, action_id, display_name, description, icon, rarity, effect_value, gold_cost, sort_order, subcategory, type_label)
VALUES ('ma_que006','material','none','亚图斯阿纳克外壳',
    CONCAT('制作夹攻、免疫、愤怒套装时使用', CHAR(10), CHAR(10), '可在讨伐阿吉玛纳克时获得'),
    'ma_que006',5,0,0,140,'craft','外壳')
ON DUPLICATE KEY UPDATE item_id=hero_growth_item_config.item_id;
