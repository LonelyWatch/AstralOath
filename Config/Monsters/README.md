# 独立怪物配置

`Selection.json` 的 `playableMonsterIds` 是原版程序的基础白名单，`monsterIds` 还包含四个精灵素材候选。项目的副本版本在 [SpiritBosses.json](SpiritBosses.json) 中单独选用这些候选。终态的 `Catalog.json` 由基础 12 个定义和 4 个项目变体组成。所有怪物均保留原 monster 表身份。

`SourceRules.json` 保留基础怪物的已核验明文记录、来源摘要及边界。其中的关卡摘要对应原始导入批次。`TextZh.json` 是基础怪物的可编辑中文翻译。四个项目首领的技能槽、攻击倍率、防御穿透、召唤对象、简中名称及技能说明在 `SpiritBosses.json` 维护，生成方式见[工具说明](../../Tools/Monsters/README.md)。禁止手改生成结果。

## 精灵首领与召唤

| 身份 | 项目版本 | 实际生效的主动技能 |
| --- | --- | --- |
| `spirit_f_b_tue1` | 火焰精灵王 | 单体攻击，全体攻击并召唤至多两名红血骸骨士兵 |
| `spirit_i_b_web1` | 寒气精灵王 | 单体降低速度两回合，全体攻击后分别判定五次 8% 速攻值降低 |
| `spirit_w_b_thu1` | 自然精灵王 | 单体和全体攻击 |
| `spirit_l_b_fri1` | 光明精灵王 | 单体穿透 50% 防御，全体穿透 100% 防御 |
| `spirit_d_b_mon1` | 暗之雷切尔 | 沿用已验证的暗精灵技能与两名阴影骸骨士兵 |

四个项目版本保留对应首领模型、技能演出、图标、主动攻击倍率、穿透率及冷却。通用被动复用暗祭坛的回合开始攻击成长，静态免疫也沿用暗祭坛。火系由同属性已验证骸骨士兵替代未导入的火龟。项目版本未接入原版的额外被动、无克制、协击、前置增伤、部分目标选择和特殊状态规则，详情只展示实际生效内容。四个项目名称及文案采用简中项目命名。

`SpiritBosses.json` 的 `summonBudget` 保存共享目录的七档召唤物等级预算，生成 `statProfiles.normal`。共享目录仍保留 092 时的数值，以保持规则标识兼容。096 起，[副本配置](../Dungeons/README.md)单独恢复上调前的七档数值。服务器在新开局时冻结该配置。等级之间使用确定性整数插值，超出端点按 `clamp` 规则处理。主阵容的八档模板由 `Dungeons/Enemies.json` 独立维护。

配置事务应同时更新 realm 的 `catalog`、`enemies`、`monsters`、`revision`。已开场的波次、怪物程序和召唤数值随战斗冻结，不读后续现表。

完整程序读取器为纯 C# `BattleMonsterCatalog`，客户端展示使用 CharacterPresentation 的 `MonsterArtIndex`。怪物不进入英雄背包、英雄养成或 `HeroRows`；战斗生成、详情、AI、回放均引用相同原定义和冻结配置。
