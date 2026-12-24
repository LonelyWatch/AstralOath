-- 沿用物品表中的简中分类与说明，只覆盖初始文案，运营自定义文案和已发放记录不变。
-- 两种签到券与同星级商店券各自保留物品编号。
UPDATE hero_growth_item_config SET description='被誉为神之点心的天上食材。可换取各种入场券。',
    type_label=IF(type_label='','货币',type_label)
WHERE item_id='leif' AND description='蕴含生命力的叶子，可用于补充行动力。';
UPDATE hero_growth_item_config SET description='所有大陆通用的货币，可用于进行各种交易。',
    type_label=IF(type_label='','货币',type_label)
WHERE item_id='gold' AND description='用于装备强化、购买商品等用途的货币。';
UPDATE hero_growth_item_config SET description='能赋予装备（武器、头盔、铠甲、鞋子）力量的上级强化石',
    type_label=IF(type_label='','强化石',type_label)
WHERE item_id='ma_est4e' AND description='用于提升装备强化等级的材料。';
UPDATE hero_growth_item_config SET description='可帮助继承者翻启特别之页召唤出英雄的书签。',
    type_label=IF(type_label='','召唤',type_label)
WHERE item_id='bookmarks' AND description='用于誓约召唤的书签。';
UPDATE hero_growth_item_config SET description='非常贵重的宝石之一，是交易高级物品时的必需品。',
    type_label=IF(type_label='','货币',type_label)
WHERE item_id='skystones' AND description='可用于兑换召唤书签等物品的宝石。';
UPDATE hero_growth_item_config SET description='蕴含力量的小奖牌，可与欧勒毕斯世界的英雄们结缘，偶尔也会召唤出其他宇宙的缘分。',
    type_label=IF(type_label='','召唤',type_label)
WHERE item_id='mysticMedals' AND description='用于神秘召唤的奖牌。';
UPDATE hero_growth_item_config SET description='可随机召唤1个4-5★神器。',
    type_label=IF(type_label='','召唤券',type_label),
    display_name=IF(display_name='神器召唤券','4-5★神器召唤券',display_name)
WHERE item_id='sp_artibox_3' AND description='用于获得神器的召唤券。';
UPDATE hero_growth_item_config SET description='可随机召唤1名4-5★英雄。',
    type_label=IF(type_label='','召唤券',type_label),
    display_name=IF(display_name='英雄召唤券','4-5★英雄召唤券',display_name)
WHERE item_id='sp_herobox_3' AND description='用于获得英雄的召唤券。';
UPDATE hero_growth_item_config SET description='蕴含宇宙之力的书签，可召唤出本不存在于这个世界的特别英雄。',
    type_label=IF(type_label='','召唤',type_label)
WHERE item_id='galaxyBookmarks' AND description='用于月光召唤的书签。';
UPDATE hero_growth_item_config SET description='升华为协助成长的神秘气息，可提升英雄经验值。',
    type_label=IF(type_label='','英雄升等材料',type_label)
WHERE item_id='ma_m8011' AND description='协助英雄成长，提供5,500经验。';
UPDATE hero_growth_item_config SET description='升华为协助成长的强力气息，可大幅提升英雄经验值。',
    type_label=IF(type_label='','英雄升等材料',type_label)
WHERE item_id='ma_m8021' AND description='协助英雄成长，提供16,500经验。';
UPDATE hero_growth_item_config SET description='可称得上是成长的化身，可大幅提升英雄经验值。',
    type_label=IF(type_label='','英雄升等材料',type_label)
WHERE item_id='ma_m8031' AND description='协助英雄成长，提供49,500经验。';
UPDATE hero_growth_item_config SET description='在凝聚着精灵魔力的地方盛开的神秘花朵，可赋予人超越极限的力量。',
    type_label=IF(type_label='','英雄升级材料',type_label)
WHERE item_id='ma_elemental_1' AND description='用于将英雄提升至3星或4星。';
UPDATE hero_growth_item_config SET description='在凝聚着精灵魔力的地方盛开的神秘花朵，可赋予人超越极限的力量。',
    type_label=IF(type_label='','英雄升级材料',type_label)
WHERE item_id='ma_elemental_2' AND description='用于将英雄提升至5星。';
UPDATE hero_growth_item_config SET description='在凝聚着精灵魔力的地方盛开的神秘花朵，可赋予人超越极限的力量。',
    type_label=IF(type_label='','英雄升级材料',type_label)
WHERE item_id='ma_elemental_3' AND description='用于将英雄提升至6星。';
UPDATE hero_growth_item_config SET description='发出怪声的摇晃草根',
    type_label=IF(type_label='','强化技能材料',type_label)
WHERE item_id='ma_moragora1' AND description='用于强化英雄技能的珍贵材料。';
UPDATE hero_growth_item_config SET description='可展现镌刻于继承者记忆中的英雄史诗的书签'
WHERE item_id='epicBookmarks' AND description='可用于誓约召唤。';
UPDATE hero_growth_item_config SET description='传送初始3★以上的英雄时获得的灵魂结晶。',
    type_label=IF(type_label='传承石','货币',type_label)
WHERE item_id='silverTransmitStones' AND description='通过传送英雄获得的传承石。';
UPDATE hero_growth_item_config SET description='可以变更昵称的神秘道具。',
    type_label=IF(type_label='变更券','特殊道具',type_label)
WHERE item_id='nicknameTicket' AND description='用于变更玩家昵称。';
UPDATE hero_growth_item_config SET description='英雄隐藏的力量显现，协助自己前往自己的内心。',
    type_label=IF(type_label='成长材料','自身刻印材料',type_label)
WHERE item_id='potentialShard' AND description='用于英雄潜能开发的材料。';
UPDATE hero_growth_item_config SET description='在精灵之森能让你立即获得养成材料的树叶',
    type_label=IF(type_label='材料','货币',type_label)
WHERE item_id='stigma' AND description='蕴含圣树力量的叶子。';
UPDATE hero_growth_item_config SET description='可随机召唤1名4-5★英雄。'
WHERE item_id='heroTicket45' AND description='随机召唤1名英雄，4★概率85%，5★概率15%。';
UPDATE hero_growth_item_config SET description='可随机召唤1名5★英雄。'
WHERE item_id='heroTicket5' AND description='随机召唤1名5★英雄。';
UPDATE hero_growth_item_config SET description='可随机召唤1个5★神器。'
WHERE item_id='artifactTicket5' AND description='随机召唤1件5★神器。';
UPDATE hero_growth_item_config SET description='能赋予装备（项链、戒指）力量的上级强化石',
    type_label=IF(type_label='强化材料','强化石',type_label)
WHERE item_id='ma_est4j' AND description='用于提升饰品强化等级的材料。';
UPDATE hero_growth_item_config SET description='能赋予装备（项链、戒指）力量的下级强化石',
    type_label=IF(type_label='强化材料','强化石',type_label)
WHERE item_id='ma_est2j' AND description='用于提升饰品强化等级的材料。';
UPDATE hero_growth_item_config SET description=CONCAT('完整保存知识粉末使其不易变质的密封玻璃罐。可作为激发其他神秘宝物潜能的炼金材料使用。',CHAR(10),CHAR(10),'作为除部分神器外的全种类5★神器强化材料使用时，可帮助该神器突破极限。')
WHERE item_id='bottle' AND description='用于突破5★神器的极限。';
UPDATE hero_growth_item_config SET description='随友情加深而绽放的花，被部分收藏家用于交易。'
WHERE item_id='friendship' AND description='可在商店中兑换商品。';

-- 梅露铃独立配置，不从可能由运营改过的背包文案反向覆盖。
UPDATE merurin_attendance_item_config SET description='被誉为神之点心的天上食材。可换取各种入场券。'
WHERE item_id='leif' AND description='蕴含生命力的叶子，可用于补充行动力。';
UPDATE merurin_attendance_item_config SET description='所有大陆通用的货币，可用于进行各种交易。'
WHERE item_id='gold' AND description='用于装备强化、购买商品等用途的货币。';
UPDATE merurin_attendance_item_config SET description='能赋予装备（武器、头盔、铠甲、鞋子）力量的上级强化石'
WHERE item_id='ma_est4e' AND description='用于提升装备强化等级的材料。';
UPDATE merurin_attendance_item_config SET description='可帮助继承者翻启特别之页召唤出英雄的书签。'
WHERE item_id='bookmarks' AND description='用于誓约召唤的书签。';
UPDATE merurin_attendance_item_config SET description='发出怪声的摇晃草根'
WHERE item_id='ma_moragora1' AND description='用于强化英雄技能的珍贵材料。';
UPDATE merurin_attendance_item_config SET description='非常贵重的宝石之一，是交易高级物品时的必需品。'
WHERE item_id='skystones' AND description='可用于兑换召唤书签等物品的宝石。';
UPDATE merurin_attendance_item_config SET description='在凝聚着精灵魔力的地方盛开的神秘花朵，可赋予人超越极限的力量。'
WHERE item_id='ma_elemental_2' AND description='用于英雄升星的精灵之花。';
UPDATE merurin_attendance_item_config SET description='蕴含力量的小奖牌，可与欧勒毕斯世界的英雄们结缘，偶尔也会召唤出其他宇宙的缘分。'
WHERE item_id='mysticMedals' AND description='用于神秘召唤的奖牌。';
UPDATE merurin_attendance_item_config SET description='可随机召唤1个4-5★神器。',
    display_name=IF(display_name='神器召唤券','4-5★神器召唤券',display_name)
WHERE item_id='sp_artibox_3' AND description='用于获得神器的召唤券。';
UPDATE merurin_attendance_item_config SET description='可随机召唤1名4-5★英雄。',
    display_name=IF(display_name='英雄召唤券','4-5★英雄召唤券',display_name)
WHERE item_id='sp_herobox_3' AND description='用于获得英雄的召唤券。';
UPDATE merurin_attendance_item_config SET description='蕴含宇宙之力的书签，可召唤出本不存在于这个世界的特别英雄。'
WHERE item_id='galaxyBookmarks' AND description='用于月光召唤的书签。';

-- 萌新签到表只在存在覆盖项时读取独立说明。
UPDATE rookie_attendance_item_info SET description='可称得上是成长的化身，可大幅提升英雄经验值。'
WHERE item_id='ma_m8031' AND description='升华为协助成长的强力气息，可大幅提升英雄经验值。';
UPDATE rookie_attendance_item_info SET kind_label='强化石'
WHERE item_id='ma_est4e' AND kind_label='装备强化材料';
