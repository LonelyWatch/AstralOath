CREATE TABLE IF NOT EXISTS daily_quest_mail (
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    service_day DATE NOT NULL,
    frozen JSON NULL,
    delivery_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NULL,
    PRIMARY KEY (realm_id, player_id, service_day),
    KEY daily_quest_pending (realm_id, player_id, delivery_id, service_day),
    UNIQUE KEY daily_quest_delivery (delivery_id),
    FOREIGN KEY (player_id) REFERENCES arena_player(id) ON DELETE CASCADE,
    CHECK ((delivery_id IS NULL) <> (frozen IS NULL))
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS daily_gold_boost (
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    expires_at DATETIME(6) NOT NULL,
    PRIMARY KEY (realm_id, player_id),
    FOREIGN KEY (player_id) REFERENCES arena_player(id) ON DELETE CASCADE
) ENGINE=InnoDB;

INSERT INTO hero_growth_item_config
  (item_id,category,action_id,display_name,description,icon,rarity,effect_value,gold_cost,sort_order,subcategory,type_label)
VALUES
  ('friendship','material','none','友情点数','可在商店中兑换商品。','token_friendpoint',2,0,0,203,'currency','货币'),
  ('reputation','material','none','声誉','通过每日任务奖励获得的声誉。','token_clan',2,0,0,204,'currency','货币')
ON DUPLICATE KEY UPDATE item_id=hero_growth_item_config.item_id;
