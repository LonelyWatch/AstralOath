CREATE TABLE IF NOT EXISTS inventory_ticket_receipt (
    player_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    realm_id VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    request_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    template_id VARCHAR(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    stars TINYINT UNSIGNED NOT NULL,
    PRIMARY KEY (player_id, realm_id, request_id),
    FOREIGN KEY (player_id, realm_id, request_id)
        REFERENCES inventory_artifact_operation(player_id, realm_id, request_id) ON DELETE CASCADE,
    CHECK (stars IN (4,5))
) ENGINE=InnoDB;

-- For random summon tickets, effect_value is the percentage chance of a five-star award.
INSERT INTO hero_growth_item_config
  (item_id,category,action_id,display_name,description,icon,rarity,effect_value,gold_cost,sort_order,subcategory,type_label)
VALUES
  ('voucher','material','none','代金券','可在天空石商店使用，1张抵扣1元。','voucher',4,0,0,203,'currency','代金券'),
  ('nicknameTicket','tool','none','昵称变更券','用于变更玩家昵称。','ma_coupon_name',3,0,0,204,'other','变更券'),
  ('potentialShard','material','none','潜能开发碎片','用于英雄潜能开发的材料。','ma_devotion1',5,0,0,205,'other','成长材料'),
  ('stigma','material','none','雌蕊圣叶','蕴含圣树力量的叶子。','token_stigma',3,0,0,206,'currency','材料'),
  ('heroTicket45','tool','choice','4-5★英雄召唤券','随机召唤1名英雄，4★概率85%，5★概率15%。','sp_herobox_3',4,15,0,207,'other','召唤券'),
  ('heroTicket5','tool','choice','5★英雄召唤券','随机召唤1名5★英雄。','sp_herobox_5',5,100,0,208,'other','召唤券'),
  ('artifactTicket5','tool','choice','5★神器召唤券','随机召唤1件5★神器。','sp_artibox_5',5,100,0,209,'other','召唤券'),
  ('ma_est4j','material','none','上级饰品强化石','用于提升饰品强化等级的材料。','icon_eq_stone_acce_2',4,0,0,210,'enhance','强化材料'),
  ('ma_est2j','material','none','下级饰品强化石','用于提升饰品强化等级的材料。','icon_eq_stone_acce_1',2,0,0,211,'enhance','强化材料'),
  ('bottle','material','none','知识罐','用于突破5★神器的极限。','bottle',5,0,0,212,'enhance','强化材料')
ON DUPLICATE KEY UPDATE item_id=hero_growth_item_config.item_id;
