# 资源副本与原版强化规则

本文为上一轮记录。用户否定其界面与背景效果后，已撤回视觉通过结论；当前共享队伍、真实怪物／双波、固定背景及未完成边界以[重做记录](DungeonRedo.md)和[新完整图录](DungeonRedo.html)为准。下述单波Slime、星空及旧截图只保留为历史证据，不代表当前源码状态。

本轮为源码交付，不打包、不切换现用服务、不迁移现有玩家库。登录顺序已独立提交，见 [登录记录](LoginFlow.md)。副本入口、强化扩档、权威结算和本轮范围内的Editor画面已完成下述检查；未验收的完整Player及还原边界单独列出。

## 需求与依据

使用用户提供的 `2026-12-10 21-55-49.mp4`，2348×1320、60fps、954.583秒。核对8:20之后：8:35目录、9:05难度、9:20–9:35备战、9:50首领、13:44奖励、13:52统计、14:00战后动作。录像前段战斗可见2倍速，约10:50后1倍速；用户说明录制音效异常重复两遍，不能据此发两次音频事件。图录和来源摘要保存在 `.artifacts/DungeonReference`。

原规格文档摘要为 `f625a9034b98f82006c7125160cb75a40d811a0ebdf6bea2c478f2675868e372`；七种类型各七档，合计49关，旧档持续可选。装备／饰品和两类强化石分别独立；金币、企鹅、精灵花保持独立副本。当前不掉符文、催化剂、觉醒药剂或魔罗，觉醒继续只通过药剂一次完成六星。

强化采用只读原包的主属性、经验、材料与原有官方分布。官方资料为 [副属性强化概率](https://page.onstove.com/epicseven/global/view/7902683)及 [2023-11-09更新](https://page.onstove.com/epicseven/global/view/9855685)。后者确认大／超大成功的超额经验也纳入+15返粉。原表不足的白绿与低档增量分布、初始掉落主词条权重、普通75／78模板映射依本轮授权推算，均标记于 `Config/Equipment/EnhanceRules.json`，不能当作原版普遍规则。特殊活动75装备不套用本项目普通75模板。

## 数值及配置入口

- [数值方案](../Plans/DungeonEconomy.md)和 `.artifacts/DungeonBalance/StageYields.csv` 给出49行收益；Catalog 的门槛、体力、经验、固定掉落、装备概率和部位／套装权重可独立修改。关卡ID不随解锁等级改变。
- 无额外奖励、全胜且最高开放难度均可通关时，理论即时结算第1／2／4天上界为27／36／45级；60秒一场为27／35／44级。它不是普通游玩时长保证，第一天60秒模型需约5.78小时战斗。
- 一天360自然体力的高档基准：12次两族石本、33次金币本，合计360；两件已有85传说装备各+15，包含金币，不重复把同一预算分给其他资源，也不假定随机成功。材料、经验与金币仍可单源调整。
- `Config/Dungeons/Enemies.json` 为本项目自定敌人数值；`Squads.json` 为独立队伍规则；`Config/Equipment/EnhanceRules.json` 为35个等级／品质组合的强化单源。生成物通过所属工具更新。

## 实际行为

服务端 `/api/dungeons` 读取区服数据库配置。新开战校验账号／等级／所属角色／同角色唯一性，冻结关卡、阵型、种子和完整装备结果，再扣一次体力。同请求重试返回原场；开场后的配置删除、修改或服务重建不改变原场奖励。装备与饰品采用独立于战斗的确定性随机流；胜利结算、库存、账号经验、升级返体和审计在同一事务完成。

独立队伍默认五组，保留四个位置及空槽，不复用竞技场队伍；队伍数和名称模板可配置。新记录云端保存为 `dungeon`，放弃保留最后真实快照和终止原因，不伪造胜负。回放沿现有签名历史资源链与只读控制。

界面只新增副本专用布局，复用顶栏、返回／确认按钮、角色卡、头像、物品卡、提示、搜索筛选和战斗统计预制。准备、战斗、奖励、返回战场后再次／下一难度按录像顺序组合；奖励只读服务器收据，不在动画中发奖。怪物不冒用英雄ID或头像。

## 已有证据

- 装备扩档真RED后，49项新增与29项旧邻接服务端测试78／78；Python5／5。原70／85及90核对曲线6240行、原459概率行和材料文件指纹保持。`.artifacts/DungeonBalance/EnhanceDone.json` 列21路径及来源／推算界限。
- 副本工具67项实际通过；强化规范生成 `--check` 输出不变。可选 `--verify-sources` 会额外指出策划时固定的旧强化CSV摘要与本轮合法扩档后的文件不同；它是历史来源审计，默认运营校验不把该摘要当数值锁。
- 真实MySQL窄组39／39、装备结算单项1／1、纯掉落16／16（14装备关×100种子复现、49门槛及白绿可达性）。记录在 `.artifacts/DungeonBalance/Database/Case43a5aeedfef6/EquipmentCompletion.json`，数据与纯测试分开计数。
- Slime共享水合／客户端独立路由17／17在Rules28下通过；旧模式数值保留、回放不通知实时完成、不显示模拟战双方栏／狂热／倒计时。真实四元素Spine及技能网格另有证据，不代表整场还原。

## 最终检查与对照

- 完整Server对独立MySQL一次执行3138项，3136通过、2失败、0跳过。失败原因是两处旧测试仍发送扩档前的规则版本；仅将这两处请求版本改为当前单源后，原两项定向复跑2／2通过，其余产品及测试输入未改变。合计覆盖3138项，**不是第二次完整执行3138项全绿**。原失败、源码指纹和复跑证据均保留于 `.artifacts/DungeonBalance/Database/Case43a5aeedfef6/FinalServerCoverage.json`。
- Unity 2022.3.62f3隔离Editor、D3D11：53／53覆盖选择、预制、流程、在线模式、统计及主页入口。最后奖励页底部遮罩／名字颜色调整后，13／13预制契约复跑；最后导航取消令牌修正后，4／4组合及主页入口复跑。各轮范围不重复相加冒充独立用例总数，详见 `.artifacts/DungeonUi/Completion.json`、`.artifacts/DungeonDelivery/LastGlueCompletion.json`。
- 最后只读审查发现：服务器已接受开场而客户端入场失败时，旧代码会留下副本返回标识。新增用例实际RED，修正为失败清除活动路由、保留同次请求号后，组合与主页5／5通过；用例连续两次模拟已接受后的失败，确认请求号复用。证据为 `.artifacts/DungeonDelivery/LaunchFailureRed.xml`、`LaunchFailureGreen.xml`；没有据此声称真实断网整场人工验收。
- [原片与当前画面对照](Dungeons.html)包含目录、准备、奖励的同视口对照及30张Editor状态截图；覆盖1280×960、1920×1080、2560×1080及2348×1320。截图使用显示夹具，不是在线账户的真实奖励录像。最终2348目录／准备／奖励图已经实际查看；其余实际查看范围按图片收据记录，不将所有生成图片都称为人工复核。
- 最后核对发现旧隔离Editor的两份字体数据与已提交版本不同；已仅在隔离工程换回提交 `615cec305` 的原始字体资产及meta，重新生成全部30图，并复跑预制13／13通过。原始TTF、face／style和既有字形行不变；运行时正常追加动态字形与hash／图集缓存，未把缓存变化冒称原始文件不变。对照页现已切到这组图片，默认2348三页再次逐张查看；旧图和旧收据仍保留。最终图片、字体前后指纹及用例见 `.artifacts/DungeonDelivery/CommittedVisualCompletion.json`，没有将主工程原有字体WIP混入提交。
- 新页实际嵌套引用现有 `AccountHeader`、`HeaderBackButton`、`HeroRosterCard`、`HeroAvatar`、`HeroLevelBadge`、`EquipmentItemCard` 和按钮变体，具体GUID、实例数量见UI收据。资源收集连续两次执行幂等；主工程仅新增副本的5条collector，旧组内容保留，见 `.artifacts/DungeonDelivery/CollectorAdopt.json`。
- 隔离MySQL已正常停止，所属端口和进程退出，仅其可重建Data目录清理；103份证据文件摘要不变，未控制原玩家库、现用服务或用户Unity。清理结果见同一数据库Case的 `StopCompletion.json`。

完整变更路径、暂存检查、提交与推送身份写入本机 `.artifacts/DungeonDelivery/Completion.json`；该运行收据不入库，不把本机真实路径写成产品配置。

## 明确未完成的还原范围

当前采用一波三只原Slime及本项目配置数值，包含首领级标记；不是录像中原副本首领技能或双波机制。分类竖卡来自原素材，但类型映射按本项目五大类重组；背景复用现有星空，不把小竖卡拉伸冒充原全幅背景。完整YooAsset冷装载、真实HTTP到完整战场的人工操作、Player／Android设备、音效听感与连续时序尚未验收。本轮没有发行构建或部署。

## 主要文件

入口及事务在 `Server/Host/Dungeons`，新增迁移054／055；冻结与共享快照在 `Shared/ComAstraloathShared/Runtime/Battle/BattleCatalogData.cs`、`BattleFlowContracts.cs`。云记录放弃语义在 `Server/Host/BattleRecords/BattleRecordStore.cs`。

客户端布局／Binder在 `Assets/Game/Modules/Dungeons`；作者为 `Assets/Game/Editor/DungeonUiAuthor.cs`，增量收集为 `DungeonCollect.cs`；组合在 FoundationDemo 的 `StartupNavigation.Dungeons.cs`、`StartupNavigation.DungeonBattle.cs`。BattleScene新增Dungeon模式和party-only统计入口，Home负责入口显示及人物舞台的UI场景归属。

关键定位：`DungeonStore.Start`（105行）／`Finish`（260行）负责扣费、冻结和一次结算；`DungeonEndpoints.MapDungeons`（11行）统一路由；`DungeonEquipFactory.Make`（14行）生成完整+0装备；`RankEnergy.AwardExperience`（155行）复用账号经验与返体规则。客户端 `StartupNavigation.Dungeons.OpenDungeons`（40行）接主页，`StartupNavigation.DungeonBattle.StartDungeon`（24行）接真实战场，`DungeonFinished`（51行）读取只读收据；`BattleOnlineLaunch.NotifyDungeonFinished`（49行）等待最后演出完成再通知。生成入口 `DungeonUiAuthor.Generate`（33行），强化单源入口为 `Config/Equipment/EnhanceRules.json`。
