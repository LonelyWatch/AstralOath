# 英雄、召唤与战斗界面核对

## 范围与依据

用户提供两段 2026-12-19 录屏和八张问题截图。文件名是录制时间，原始发布日期与客户端版本未确认。两片均为 2348 × 1320、60 帧。流及帧的亮度范围为 TV，原色、传递函数与矩阵均标记为 BT.709。按原帧时间戳从限幅 YUV 转全范围 RGB，未额外加亮、调色或变速。未确认的游戏倍速不作假设。证据保存在主工作区 `.artifacts/UiDec19/Compare.html`，其中链接到 `Summon/Compare.html`。原片、临时图与日志均未提交。

| 片段 | 对应修改和核对方式 |
| --- | --- |
| 片二 02-15-36，01:39–01:56 | 英雄页手选、自动筛选、收益、二次确认和取消。三星 5 级录像中单只为 800 金币、1 银光传承石和 4 朵下级精灵之花。其他档位暂按 `hero_transfer_config` 配置。 |
| 片二 01:59.75–01:59.875、02:12–02:29、03:01–03:16、03:48 | 原片奖励提示已在 1/8 秒内可见。采用非缩放 100 毫秒，保留拖离取消。核对代表标记、收藏、锁定、数字角标、长标题让位、技能材料和底部操作区。满级验证使用残影的菲奥雷托 S2，原片强化示例为安洁莉卡。 |
| 片一 01-50-26，01:50 起的召唤资料与切换 | 根据活动截止时间、目标英雄和剩余次数填写保底。誓约名字与卡片同步变换。神器对比显示两栏，子弹板不停止预览。固定回执与项目萝菲卡池的对照不代表联网抽取。 |
| 片一 13:14 附近、13:51–14:10 | 页面淡入淡出、准备界面与编队加号落位。录像为副本，入队特效实拍取自共用编队的竞技场。分辨率验证覆盖 1920 × 1080、1280 × 960 和 2560 × 1080 的拖动，另含 1536 × 960 和 2464 × 1200 的技能栏。 |
| 片一 17:24–17:28 | 暗之雷切尔 30 级详情，技能和免疫状态按项目数据绘制。对照录像移动第一排，被动排在普通攻击之前。固定立绘，默认收起免疫列表，展开后按住单项查看详情。 |
| 片一 16:33.7–16:47.45 | 观察末击、阵亡、升级提示、CLEAR 和奖励入场。试听原片 16:40.4 起的胜利乐句与项目 StageClear，另单独试听 StageFail。确认动画、控件和转场时序，不把原片升级停留时间计入固定死亡等待。 |
| 用户描述的残影的菲奥雷托 S3 | 用项目服务端事件回放核对，起手攻击力提升，第五击累计伤害 1638 后显示速攻值提升。该伤害值只针对测试样例。 |

## 实现入口

- 通用交互在 `Assets/Game/Common/GameLongPress.cs`、`HotUI/WindowFade.cs`、`HeroRosterCard.cs`、`HotUI/TeamFormationBinder.cs`。生成器 `Assets/Game/Editor/TeamFormAuthor.cs` 保留通用等级牌的嵌套引用，修复提取编队时丢失预制关联的问题。
- `Assets/Game/Modules/Home/Scripts/AccountHeader.cs` 与 `HeroInventoryBinder.Actions.cs`、`HeroInventoryBinder.Transfer.cs`、`HeroInventoryBinder.GrowthPresentation.cs` 管理顶栏、标记、传送、技能强化。入口 `FoundationDemo/Scripts/StartupNavigation.Transfer.cs` 只展示服务端返回的奖励。
- `Server/Host/Foundation/Migrations/069HeroActions.sql`、`Inventory/InventoryStore.Hero.cs`、`Social/PlayerProfileStore.cs` 与 `Summon/SummonStore.Storage.cs` 负责持久化、队伍和穿戴保护、事务和历史获得。避免初始赠送英雄传送后再次抽到时误报新获得。
- `Modules/Summon/Scripts/SummonWindowBinder*.cs`、`SummonSkillLoop.cs` 和 `Modules/Home/Scripts/ArtifactInformationBinder.cs` 负责倒计时、继续演出、图鉴、姓名、神器对比与保底。持有集合和历史获得集合分开。
- `Modules/Dungeons/Scripts/DungeonReadyBinder.cs`、`FoundationDemo/Scripts/StartupNavigation.DungeonEnemy.cs` 与 `Editor/ArenaUiBuilder.CatalogInformation.cs` 控制敌人信息和免疫折叠区。主菜单可用时按现有入口打开，未实现的通知内容保留项目提示。
- `Modules/BattleScene/Scripts/BattleSimulationPreview.cs`、`DungeonWaveTransition.cs`、`BattleOnlineLaunch.cs` 与 `Modules/Dungeons/Scripts/DungeonRewardBinder.cs` 只改变展示。服务端发奖、退款和判定不依赖动画回调。

## 验证与边界

1. Unity 2022.3.62f3 隔离工程。先复现长按、召唤暂停、强化材料、传送选择、配队位置和敌人技能顺序等问题，再检查实际预制、渲染帧和事件。最终选定的 EditMode 105/105、PlayMode 113/113 通过，零跳过。见 `Runs/Contracts/Tests.xml`、`Runs/Checked/Tests.xml`。对照页展示局部实拍，未进行所有页面的逐像素验收。
2. 服务端在隔离环境完成迁移、并发重试和重新获得验证。见 `Hero/ReacquireGreen.trx` 的 510/510 以及 `Live/Api5/Trial.json`。本机开发服已启用迁移 069，保留原数据库，健康检查通过。未在用户账号执行传送或抽取。
3. 两段录像都缺少完整战败过程，现用项目 FAILED 演出与 4 点返还测试收据合成。外部客户端控制工具初始化失败，未能补录实机战败或在线全程结算。下次用可进入副本的账号对照胜败全程、转场停留和混音。项目暗之雷切尔只有三个技能、三条免疫，未补造录像中的额外技能或状态。未实现银光传承石兑换商店。未打包或部署生产。
