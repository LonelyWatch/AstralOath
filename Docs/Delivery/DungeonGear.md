# 结算装备详情与英雄神器角标

## 副本结算

在胜利界面按住一件装备时，`StartupNavigation` 把这件装备的实际回执交给 `SingleSlotEquipmentBinder`。背包、已装备物品、候选物品与结算共用 `PaintInformation` 填充图标、名称、描述、稀有度、主副属性、评分与套装。颜色来自配置的稀有度底板。普通装备仍用普通品质的棕色底板。

结算详情只读。按下显示，松手、离开页面或卸载时关闭。原来隐藏操作区后仍会留出几行空白，现在按已有的副属性行数排版，套装说明接在进度下方。普通掉落没有副属性时不会补出虚构词条。

12 月 17 日隔离 Unity PlayMode 的 `GearFinal` 中，`DungeonOwnedTests` 12 例和 `BagToolsTests` 2 例通过。1920×1080 下检查了两条独立测试回执。一般品质护手刺剑显示攻击力 50、装备分数 2、激流套装 0/2 及效果。传说品质样例显示四项副属性和装备分数 28。两个样例复用同一面板，可用来检查前一个物品的数据或空白是否残留。

复测前须按项目已有流程导入装备图标目录。隔离工程初次缺少外部素材根路径，导致 `GearCards.gearart` 导入失败，面板回退到套装通用名和默认图。仅在隔离工程补齐本地导入路径并重新导入后，验证了具体装备名、说明和真实套装图标。测试可通过 `ASTRAL_DUNGEON_GEAR_CAPTURE` 输出面板截图。

## 英雄页神器

英雄页的六边形神器与背包卡片用不同的角标落点。参考已有的原片帧 `original-109-full.png`，角标应贴在六边形右上斜边。只修改 `OwnedBadgeLayout.Placement.RosterArtifact` 相对 123×137 设计框的中心坐标，从 (115.5, 126) 调为 (106.5, 103)，保留原尺寸与其他位置的布局。

`HeroInventoryOnlineTests.RosterArtifactLevelStaysOnTheEmblemAtDifferentAspectRatios` 在旧版实测角标中心横向位置为图像宽度的 94.2%，未通过。修改后已通过并检查 1920×1080、2464×1200、1536×960 三种分辨率的 +13 截图。可通过 `ASTRAL_ROSTER_BADGE_CAPTURE` 输出同一范围的截图。此处改动位于 Common，发布时需更新母包。

以上均为隔离 Unity 中的客户端验证，没有向实际账号发放物品或发布新包。
