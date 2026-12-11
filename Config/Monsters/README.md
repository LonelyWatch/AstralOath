# 独立怪物配置

`Selection.json` 的 `playableMonsterIds` 是可玩原定义白名单，`monsterIds` 可额外列未开放的素材候选。选中身份必须来自原 monster 表，不使用英雄 ID 或重命名预览 Slime。

`Catalog.json` 由 `Tools/Monsters/CompileMonsters.py` 从只读原表生成，包含原身份、技能原语、召唤和静态免疫；`SourceRules.json` 保留对应原行、来源哈希及明确边界。两者不能手改生成结果。`TextZh.json` 是独立可编辑中文翻译，原日文出处随生成文本保存，未取得的原 ZHS 文案不能声称已复原。

召唤数值的作者入口仍是 `Config/Dungeons/Enemies.json` 的七个普通怪等级模板。生成器抽取为单份 `statProfiles.normal`，召唤只引用 profile；等级之间使用确定性整数插值，超出作者端点按显式 `clamp` 规则处理。修改模板后重跑生成器，配置事务应同时更新 realm 的 `catalog`、`enemies`、`monsters`、`revision`。已经开场的波次、怪物程序和召唤数值随战斗冻结，不读后续现表。

完整程序读取器为纯 C# `BattleMonsterCatalog`，客户端展示使用 CharacterPresentation 的 `MonsterArtIndex`。怪物不进入英雄背包、英雄养成或 `HeroRows`；战斗生成、详情、AI、回放均引用相同原定义和冻结配置。
