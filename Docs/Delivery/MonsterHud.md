# 资源副本的行动者横图

2026-12-17

旧版在怪物回合额外生成一套骨骼并播放待机动画。[旧版实拍](../../.artifacts/CameraDec14/FinalCheckWaves/MonsterTurn.png)与[原片 12 分 24.5 秒](../../.artifacts/CameraDec14/Monster/RefMonster.png)的构图不同。现在怪物与英雄共用 `BattleActivePortrait`，保留交接时的淡入和滑动，只显示静态半身图。战场内的骨骼动画照常播放。

## 来源

12 个可出战定义共用 8 张原始横图。对应关系及来源文件哈希保存在 [MonsterArt.json](../../Assets/Game/Modules/CharacterPresentation/Res/Monsters/MonsterArt.json)，导入与生成步骤见[怪物导入说明](../../Tools/Monsters/README.md)。

| 来源横图 | 使用的怪物定义 |
|---|---|
| `m0131_su.png` | `skeleton_f_e` |
| `m0132_su.png` | `skeleton_i_e`、`skeleton_i_c` |
| `m0133_su.png` | `skeleton_w_n`、`skeleton_w_c` |
| `m0135_su.png` | `skeleton_d_n_mon1`、`skeleton_d_c_mon`、`skeleton_d_c` |
| `m0282_su.png` | `undeadcd_i_e` |
| `m0283_su.png` | `undeadcd_w_n` |
| `m0285_su.png` | `undeadcd_d_n_mon1` |
| `m9185_su.png` | `spirit_d_b_mon1` |

## 核验

- [导入测试](../../.artifacts/ImpactAudio/Monster/Green.txt) 17 项、[规则测试](../../.artifacts/ImpactAudio/Monster/Rules.txt) 8 项、[来源骨骼测试](../../.artifacts/ImpactAudio/Monster/SourceSpine.txt) 1 项通过。生成战斗配置只增加 12 个横图引用。[逐项核验](../../.artifacts/ImpactAudio/Monster/AssetCheck.txt)确认引用的 GUID 与来源一致。
- Unity EditMode 的 `EachPlayableMonsterHasTheMatchingStaticTurnPortrait` 在[旧配置](../../.artifacts/ReplayDec17/Runs/IdleRed/Tests.xml)失败，在[新配置](../../.artifacts/ReplayDec17/Runs/IdleGreen/Tests.xml)通过。覆盖全部可出战定义，检查独立横图引用、对应关系与宽高方向。
- [Unity PlayMode 副本换波测试](../../.artifacts/ReplayDec17/Runs/MixGreen/Tests.xml)通过。[修复后实拍](../../.artifacts/ReplayDec17/Runs/MixGreen/Captures/MonsterTurn.png)为阴影骸骨术士，测试同时验证切回英雄时横图随之切换。另在隔离工程用生铁骸骨士兵替换行动者，核验 [M0132Su 半身横图](../../.artifacts/ReplayDec17/Runs/FinalUI/Captures/MonsterTurn.png)、生命和切回英雄。未对全部 12 个定义逐一录屏。
- 单独运行 `CompileMonsters.py --presentation-only --check` 通过。全量 `--check` 报告已有数值表与当前 `Config/Dungeons/Enemies.json` 的等级锚点和来源哈希存在[差异](../../.artifacts/ImpactAudio/Monster/RulesDiff.txt)。本次保留原数值配置。
