# 装备强化数值源

装备副本使用同一份增量表抽取初始副属性，但下限为该词条最大值的 80% 向下取到合法档。百分比先按整数档位计算，之后换算为基点。上限 8% 可出 6%、7%、8%。仅装备副本新生成的 +0 装备应用此规则，饰品和强化仍使用完整分布。

`EnhanceRules.json` 是普通装备强化的单一作者入口。修改后执行项目 Python 的 `Tools/Config/GeneratEquiEnhan3CEA.py`；`--check` 只检查五份生成输出，不写文件、不读外部原包。生成的三张 CSV、来源收据及服务端 `EquipmentEnhancementSource.g.cs` 不手改。

当前普通掉落范围为 30/44/58/70/75/78/85 级，五品质和六部位；90 级仅保留原有核对曲线，不允许工厂生成或从 +0 普通强化。副本装备与饰品由调用方先按副本配置选定等级、品质、部位和套装，再使用冻结种子的 `DungeonEquipFactory.Make` 生成；结果必须随开场冻结，结算不能重新抽取。

### 竞技场第 1 赛季专属强化

项目第 1 赛季速度套参考原版 2026-2 赛季「荣耀斗士」六件装备。原包 `pack-15-r4262` 的 `equip_item`、`equip_stat` 和 `item_equip_stat_revision` 确定主属性、初始副属性和修正倍率。项目沿用固定主属性先乘 `revise_max` 再向下取整的规则。百分比主属性以整数百分点录入，生成时转为基点。

| 部位 | 原始模板 | 主属性 | +0 | +15 |
| --- | --- | --- | ---: | ---: |
| 武器 | `eah31w` | 攻击 | 103 | 515 |
| 头盔 | `eah31h` | 生命 | 553 | 2765 |
| 铠甲 | `eah31a` | 防御 | 62 | 310 |
| 项链 | `eah31n` | 暴击伤害 | 14% | 70% |
| 戒指 | `eah31r` | 攻击 | 13% | 65% |
| 鞋子 | `eah31b` | 速度 | 9 | 45 |

88 级行使用 `fixedGrade=epic`，每部位只生成一个主属性档案，标识为 `source-88-epic-{slot}-{mainKind}`。原始经验基数为 400，传说倍率为 1.5，+15 累计需要 93,750 经验。初始四条副属性沿用各件的 `ah31_*_s_1..4.val_init`，购买由[竞技场商店](../Shop/README.md)处理。五次升级增量取 [STOVE 公开的 88 级传说表](https://page.onstove.com/epicseven/global/view/7902683)，权重按公告百分数的千分之一记录。该档只对应本套装备。早期赛季存在沿用 72–85 级增量的特例，后续新增来源需另行核对。

生成器把 `fixedGrade` 档排除在普通副本工厂可用等级之外。GM 仍使用独立的等级白名单。检查入口为 `EquipmentExpandTests` 中的两项 `Arena` 回归。

### 通用配置

配置字段：

- `levels`：每档经验基数、六部位合法主词条基值、来源物品身份、支持开关、官方副属性概率档及缺失分布用的原范围。
- `grades`：经验倍率、初始副属性数量、新增副属性的强化时点、缺失分布用的品质倍率。
- `mainPowers` / `cumulativeExperience`：+0 到 +15 主属性倍率与累计经验系数。固定主属性向下取整；百分比主属性先按整数显示百分比四舍五入，再转换 BP；累计经验向上取整。这些沿用项目量化策略，未声称恢复原客户端内部精度。
- `rollBands` 保存公开的强化增量概率。普通档覆盖稀有、英雄、传说三品质，88 级专属档只收录传说。58 档复用官方 58–71，75/78 的本项目普通模板复用 72–85。
- `estimatedRollQuantum`：仅缺少官方分布时，以原范围乘品质倍率后进行等概率定点格采样，再向下取整。当前步长为 0.01；这项是明确推算，不是原版 RNG 事实。
- `materials` / `successes`：材料适用部位、经验、金币和单次互斥成功概率/经验倍率。金币仍是既有录像账号的有效费用，没有把原表价格或未知折扣调用当成普遍费用。
- `allowedSets` 按 `EquipmentSets.Ids` 的顺序登记 24 种套装。新增套装时同步修改 [装备和饰品两组掉落权重](../Dungeons/Catalog.json) 及卡图注册，并重新生成强化目录。套装 ID 限 21 个小写字母或数字，以字母开头，保证副本模板 ID 能写入库存。
- `mainKindWeights` 控制合法主属性的选择权重，默认等权。

白绿装新增副属性时点、初始副属性数值复用强化增量分布，以及低档未公开分布均在 `provenance.estimates` 明示。75/78 显式借用原炼金模板供本项目普通掉落，不代表原版所有同等级活动装备共享曲线；官方 75 级特殊装备可具有不同主/副档，不能套用到本源。

来源为只读 `SevenEpicRaw` 身份及 SHA；外部根通过 `Config/SourceOrigins.json` 和显式参数/环境解析。正常生成无需本机原包。概率依据 [STOVE 公告](https://page.onstove.com/epicseven/global/view/7902683)，+15 超额经验返粉含大成功倍率依据 [2023-11-09 更新](https://page.onstove.com/epicseven/global/view/9855685)。退款按对应装备/饰品粉末的配置经验取整，金币和原材料仍按完整配方扣除。

只读数值回归：`Tools/Config/TestEquipExpand.py`。服务端行为回归：`EquipmentExpandTests`；覆盖七档五品质、六部位合法生成/完整 +15、固定种子重现、错误组合、白绿时点和倍率返粉。没有数据库、Unity、音视频或发行构建验收含义。

## 选择装备卡图

在 [GearCards.gearart](../../Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/GearCards.gearart) 编辑 JSON。背包、奖励和详情读取同一张本体图，品质框和套装标记独立显示。查图顺序如下。

1. `templates` 为特定发放模板指定图。装备实例的模板 ID、等级、套装、部位和品质都要匹配。仅有模板 ID 的邮件和 GM 列表直接查这一组。
2. `overrides` 为已有等级、套装、部位、品质的组合换图。使用与下面示例相同的字段，省略 `templateId`。
3. `groups` 定义各等级六个部位的默认图。导入器按 `sets` 和 `grades` 展开组合，允许多个等级或套装共用同图。不要用可变的强化等级或属性值作键。

`groups[].sets` 可把某一等级的六部位本体图限定给一组套装，省略时适用于该等级的全部套装。`setIcons` 按套装 ID 指定角标，外部角标的哈希放在 `setSources`。普通掉落已覆盖[24 套的件数和权重表](../../Docs/Delivery/EquipmentSets.md)。

例如，要为一件 88 级速度套传说武器登记专属外观，可在 `templates` 数组追加一条记录。

```json
{
  "templateId": "event_speed_88",
  "level": 88,
  "setId": "speed",
  "slot": "weapon",
  "grade": "epic",
  "icon": "IconEqWeaponArena026"
}
```

示例借用项目现有图。使用自定义图时，把独立的单精灵 PNG 放在清单所在的 Equipment 文件夹，以不带扩展名的文件名填写 `icon`。同属性的两件限定装备可用不同的唯一模板 ID。服务端另行登记可发放模板并返回这些字段。只配卡图不会开放掉落、强化或修改存档。

`sources` 保存已核对的外部图名和 SHA-256。首次导入时用 `ASTRAL_SOURCE_ROOT` 或未入库的 `.artifacts/GearCards/SourceRoot.txt` 指定绝对来源根，来源由 [SourceOrigins.json](../SourceOrigins.json) 解析。核对原图后再更新哈希。修复缺失来源后在 Unity 执行 `AstralOath/Inventory/Refresh equipment art`。检查 `GearCardArtTests` 及 Equipment 图集，运行时只读已导入的精灵引用。
