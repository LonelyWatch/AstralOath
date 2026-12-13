# 配队切回、奖励长按和黑场验收

2026-12-13，Unity 2022.3.62f3 隔离 PlayMode，R79 签名资源，测试账号与独立游戏服务。旧版基线 `0be78a9fe`。未构建或分发新客户端，未更换用户游戏服务。

[完整截图、叠图、差分和测量明细](../../.artifacts/TeamFlowDec13/Review.html) · [修改前记录](../../.artifacts/TeamFlowDec13/BeforeViews/Flow.log) · [修改后记录](../../.artifacts/TeamFlowDec13/TeamFinalViews/Flow.log)

## 进入配队和切回

从金币副本难度 1 进入，四名队员就绪后依次点队伍 2 和队伍 1。队伍 2 为空。保留服务端选队写入，在选中标记变更后按帧检查四个模型纹理和头像替代状态。每版五轮，第六轮同帧同步读图和编码，仅作截图。计时始于点击事件派发，不含按下至松手时间。离屏画布 2348 × 1320，不将测试驱动帧数折算成设备帧率。

| 指标 | 旧版 | 本次 |
|---|---:|---:|
| 点击切回至四人就绪，中位数 | 1172.30 ms | 37.91 ms |
| 选中后额外等待帧数，中位数 | 103 | 0 |
| 选中首帧四人齐全 | 0/5 次 | 5/5 次 |
| 点击难度至首次四人就绪，单次 | 1858.1 ms | 1798.7 ms |

切回耗时中位数降低约 96.8%。首次加载只有一对样本，无法确认稳定增幅。首次入页、换皮肤、切回已淘汰的模型仍需准备资源。另以两支满编队伍测试换位、暂停相机、加载迟到、容量上限与关页释放。

- `Assets/Game/Modules/Arena/Scripts/FormationPresenter.cs` 的 `BindModels` 按模板及元素皮肤匹配。切换先解绑旧站位，再复用待机角色和渲染面。只保留已完成的预览，当前四位之外至多再留四位。超出四位或暂存渲染纹理超过 32 MiB 时淘汰最早暂存项。
- 同目录 `ArenaDraftPortrait.cs` 的 `ParkFormation` 和 `ResumeFormation` 负责暂停舞台、相机与复挂。暂存项不参加动画更新。32 MiB 只计额外 ARGB32 渲染纹理，不含图集、骨骼与播放器。
- `ArenaHeroSurface.cs` 通过 `Modules/CharacterPresentation/Scripts/CharacterUiArt.cs` 的 `AcquireModelPreviewAsync` 在租约内完成预览准备，租约与播放器共享精简后的源。四个样本的原文共 69,794,072 字符，待机数据共 5,378,614 字符。旧版已精简待机数据，本次消除的是同时保留完整文本的引用。未测进程峰值内存。

## 长按和关页

原弹板边框及全屏关闭区域可接收射线，导致指针静止时原物品格收到移出。旧流程只在按下前测命中，会漏掉此问题。`Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.DungeonBattle.cs` 的 `ShowDungeonHold` 和 `StartupNavigation.Dungeons.cs` 的 `InspectDungeonItem` 让长按弹板实例穿透射线，保留整理模式点选和其他位置的点按关闭。

旧版自动战斗后长按装备，第一次复查命中即丢失目标。第一版修复了射线，但仍将装备塞进了[物品提示框](../../.artifacts/TeamFlowDec13/ExitGreenViews/RewardHeld.png)。加入分流断言后，[四个装备用例都失败](../../.artifacts/TeamFlowDec13/GearRed/PlayMode.xml)，金币和材料未受影响。

- `StartupNavigation.DungeonBattle.cs` 按发奖实例 ID 读取回执中的 `EquipmentInventoryItem`，直接使用已预载的 `HeroInventory → gearBrowser → singleSlot`。该处嵌套的 `SingleSlotEquipment.prefab` GUID 为 `52b9bcf0fa9d81e418f292935efb04bc`。无需加载物品地址或再次请求背包。金币和材料仍用通用物品弹板。
- `Modules/Home/Scripts/SingleSlotEquipmentBinder.cs` 的 `ShowPreview` 与 `EquipmentInventoryBinder.SingleSlot.cs` 在装备详情中共用 `Details.PaintPopup`。`EquipmentInventoryBinder.cs` 共用图标、装备名称、评分、属性与套装格式。副本生成装以套装和部位命名。结算仅预览未穿戴单件，隐藏操作按钮和点击关闭提示，背包保留原交互。
- 参考[已穿戴鞋子录像帧](../../.artifacts/equipment-reference/local-pack/cn-worn-slot-details-00m45s850.png)及[项目已有装备详情](../../.artifacts/equipment-enhancement-review/after/equipment-equipped-detail.png)。录像文件标记 2026-11-17 22:28，取帧 00:45.850，发布日期、倍速未确认。原片中这一帧没有展示结算长按，按用户要求复用项目的装备弹板。已穿戴和未穿戴状态、品质、视口、物品及账号数据分别列出，不据此断言与原版像素相同。
- 实现期间的[30 级暴击套装武器](../../.artifacts/TeamFlowDec13/GearLiveViews/RewardHeld.png)保持 512 帧。保留原装备列表绑定入口、调整图标按需取用后，最终版本再跑独立装备副本。[按住 30 级高级头盔](../../.artifacts/TeamFlowDec13/EquipmentFinalViews/RewardHeld.png)显示生命值 270、防御力 3%、装备分数 5 和速度套装 0/4。弹出后 1.35 秒内连续 521 个测试帧命中原格，[松手后](../../.artifacts/TeamFlowDec13/EquipmentFinalViews/RewardUp.png)关闭，直接退出没有销毁异常。输入由测试驱动派发，[逐步记录](../../.artifacts/TeamFlowDec13/EquipmentFinalViews/Flow.log)可查。
- [背包宽屏](../../.artifacts/TeamFlowDec13/FinalInventory/followup-detail-wide.png)及[窄屏](../../.artifacts/TeamFlowDec13/FinalInventory/followup-detail-narrow.png)保留原装备详情的四个副属性、评分和按钮。另以 30 级鞋子回执样本验证主属性、百分比、评分、套装、无额外背包请求、移出和关页清理。

旧版和仅处理射线的版本在结果页直接退出时还会在清理阶段报 `MissingReferenceException`。战斗场景先卸载，`Modules/Dungeons/Scripts/DungeonUiBits.cs` 的 `Clone` 随后解引用已销毁的 BindingMap。改为在创建时取得 GameObject，释放时复用已有销毁检查。独立回归和同路径直接退出均已通过。

## 黑场

- `Modules/FoundationDemo/Scripts/ScreenFadeTransition.cs` 和 `StartupNavigation.Dungeons.cs` 让难度与配队双向即时盖黑，并行请求预制、目录和文案，布局完成后揭开，不加固定时长。原有渐变路径遇到单帧跨过整个淡出时仍绘制中间帧，处理输入、失败与重试。
- `Assets/Game/Bootstrap/EntryScreen.cs`、`Editor/FoundationBuilder.cs`、`Editor/CharacterLabSceneBuilder.cs`、`Modules/BattleScene/Editor/BattleSceneBuilder.cs` 同步备用底色。使用隔离 Unity 保存后仅采纳 [四个场景的六个颜色字段](../../.artifacts/TeamFlowDec13/MatteFields.json)，保留序列化对象、GUID、正常背景、世界相机和预览相机。
- 旧版等待期间主页背景为 `#111827`。修复后，从点击到发现配队页的 69 个采样帧均为黑底且上方黑幕完全不透明。再次进入时将黑幕画布单独投影到以洋红色清屏的渲染目标，读回 3,099,360 像素，全部 RGB 为零。场景层的独立截图保留开发按钮，最上层的黑幕覆盖它。

## 覆盖与限制

- [常规 EditMode 30/30](../../.artifacts/TeamFlowDec13/EditVerified/EditMode.xml) 和 [配对环境 3/3](../../.artifacts/TeamFlowDec13/LiveEdit/EditMode.xml)。第一次在空镜像中启动要求 7728 实际配置的两例失败，另一例缺显式服务开关而跳过。分组后在镜像使用已有对应配置和服务验证，已移出临时配置。用户 Play 仍用 7879 及 R79。
- [最终 PlayMode 75/75](../../.artifacts/TeamFlowDec13/EquipmentPlay/PlayMode.xml)。首轮慢帧导致渐变采样失败，显式登录截图也未启用。修正渐变后开启截图重跑全部适用用例。测试入口为 `Assets/Game/Tests/EditMode/{CharacterUiArtTests,EditorPlayStartupTests}.cs` 及 `PlayMode/{DungeonOwnedTests,FormationModelTests,HomeStartupPreparationTests}.cs`。
- [装备 EditMode 10/10](../../.artifacts/TeamFlowDec13/SlotVerified/EditMode.xml)。初次附加检查有 7 项失败。原 `Tests/EditMode/EquipmentCombatPowerQuoteTests.cs` 反射构造少传两张星级图的参数，已按现有签名补齐。`SingleSlotEquipmentTests.cs` 曾用固定锚点的差值代替按钮高度，改在克隆的 1920 × 1080 页面调用真实布局，要求穿戴和卸下按钮的高度均为父级的 11%。保留[首轮失败记录](../../.artifacts/TeamFlowDec13/EquipmentEdit/EditMode.xml)。
- [切队和返回](../../.artifacts/TeamFlowDec13/TeamFinal/PlayMode.xml)、[战斗至正常离开](../../.artifacts/TeamFlowDec13/LootGreen/PlayMode.xml)在先前迭代通过，早于退出清理修正和装备分流。最终使用[真实掉落、松手、停留在结算时退出](../../.artifacts/TeamFlowDec13/EquipmentFinal/PlayMode.xml)验证本次装备修改。隔离测试服务已停止。核对[26 个客户端、场景和测试文件](../../.artifacts/TeamFlowDec13/PassedFiles.json)与验证工程一致，换行统一后计算散列。
- 以用户提供的配队与 30 级鞋子截图核对故障。用户录像 2026-12-10 21-55-49 的 10:20.000 为备战构图，13:49.050 为整理状态金币详情，发布日期、该帧倍速与角色形态未确认。账号、动作相位、掉落与状态不同，图册保留完整差分，不作像素一致声明。未变更音效、技能特效，未试听。未执行新 Windows 包或安卓设备验收。

## 单件装备数量

在 `e92e5e7d1` 上追加。用户明确单件装备无需数量。`Assets/Game/Modules/Dungeons/Scripts/DungeonUiBits.cs` 的 `Item` 在装备数量为 1 时清空数量文本，保留等级、套装标识和右上角总数，不改发奖数据。录像同场景 [13:44.000](../../.artifacts/FormationFixDec12/NativeGallery/Frames77Plus/Frame13m44s0.png) 为普通材料和金币，保留这些物品的数量。

`Assets/Game/Tests/PlayMode/DungeonResultTests.cs` 增加真实预制回归，旧版[复现多余的 1](../../.artifacts/TeamFlowDec13/CountRed/PlayMode.xml)，修复后[22 项通过](../../.artifacts/TeamFlowDec13/CountGreen/PlayMode.xml)。覆盖单件、多件、单个材料、金币和原始发奖数量。隔离 PlayMode 加载 R79 资源实际完成装备副本，[30 级铠甲](../../.artifacts/TeamFlowDec13/CountLiveViews/Reward.png)保留等级与套装，右上角显示 +1。[长按看装备](../../.artifacts/TeamFlowDec13/CountLiveViews/RewardHeld.png)连续 544 帧命中原格，[松手](../../.artifacts/TeamFlowDec13/CountLiveViews/RewardUp.png)关闭。[实战记录](../../.artifacts/TeamFlowDec13/CountLiveViews/Flow.log)及[结果](../../.artifacts/TeamFlowDec13/CountLive/PlayMode.xml)。

[修改前头盔](../../.artifacts/TeamFlowDec13/EquipmentFinalViews/Reward.png)和修改后的铠甲均为 2348 × 1320 实际全帧。[叠图](../../.artifacts/TeamFlowDec13/ItemCountMix.png)与[差分](../../.artifacts/TeamFlowDec13/ItemCountDiff.png)包含物品、经验、动画相位差异。未改预制、音效或特效，未重新打包。
