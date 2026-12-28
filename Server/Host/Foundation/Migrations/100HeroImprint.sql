-- 一次原子 DDL 补齐实例数据。若 DDL 已成功但迁移回执尚未写入，可安全重试。
SET @has_imprint = (
    SELECT COUNT(*) FROM information_schema.columns
    WHERE table_schema = DATABASE() AND table_name = 'inventory_hero_growth' AND column_name = 'imprint_rank'
);
SET @add_imprint = IF(@has_imprint = 0,
    'ALTER TABLE inventory_hero_growth
        ADD COLUMN imprint_rank TINYINT UNSIGNED NOT NULL DEFAULT 0,
        ADD COLUMN imprint_unlocked BOOLEAN NOT NULL DEFAULT FALSE,
        ADD COLUMN imprint_self BOOLEAN NOT NULL DEFAULT FALSE,
        ADD CONSTRAINT hero_imprint_valid CHECK (
            imprint_rank <= 7 AND imprint_unlocked IN (0,1) AND imprint_self IN (0,1)
            AND (NOT imprint_unlocked OR imprint_rank > 0)
            AND (NOT imprint_self OR imprint_unlocked)
        )', 'DO 0');
PREPARE imprint_statement FROM @add_imprint;
EXECUTE imprint_statement;
DEALLOCATE PREPARE imprint_statement;

-- 背包、管理邮件和开发 GM 都从该目录读取。仅英雄成长报价为适用材料附加刻印操作。
INSERT INTO hero_growth_item_config
    (item_id,category,action_id,display_name,description,icon,rarity,effect_value,gold_cost,sort_order,subcategory,type_label)
VALUES
    ('imprintSlate','material','none','未知的石板','可用于初始 5★ 英雄的刻印记忆，每个提升 1 个级别。','imprintSlate',5,1,600,230,'other','刻印记忆材料'),
    ('imprintIlyos','material','none','伊利欧斯之力','可用于拉斯和冒险家拉斯的刻印记忆，每个提升 1 个级别。','imprintIlyos',3,1,600,231,'other','刻印记忆材料'),
    ('imprintWorld','material','none','世界碎片','可用于玫勒赛德丝和外太空的玫勒赛德丝的刻印记忆，每个提升 1 个级别。','imprintWorld',4,1,600,232,'other','刻印记忆材料')
ON DUPLICATE KEY UPDATE item_id=hero_growth_item_config.item_id;
