-- The bag shows the highest-grade penguin and bloom first. Preserve custom sort positions.
UPDATE hero_growth_item_config
SET sort_order = CASE item_id
    WHEN 'ma_m8031' THEN 10
    WHEN 'ma_m8011' THEN 12
    WHEN 'ma_elemental_3' THEN 20
    WHEN 'ma_elemental_1' THEN 22
END
WHERE (item_id, sort_order) IN (
    ('ma_m8031', 12), ('ma_m8011', 10),
    ('ma_elemental_3', 22), ('ma_elemental_1', 20)
);
