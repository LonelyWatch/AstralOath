# 副本进场、编队和战斗界面复核

2026-12-14。打开[本机验收画廊](../../.artifacts/CameraDec14/Review.html)可逐张查看原画面、修改前、当前、叠图、RGB 绝对差和试听。另见[音效逐项记录](DungeonSound.md)与[怪物强度和配装](DungeonTuning.md)。大图、音视频、测试日志和原始数据保存在本机工作区，不随 Git 发布。

## 发现和修复

| 症状 | 原因和改动 | 证据 |
|---|---|---|
| Unity Game 显示 No cameras rendering | 异步过场过早停了大厅相机，还停掉了属于大厅的黑幕 Canvas。现在保留遮罩与相机，战斗接管前再同步停止旧相机。没有关闭 Game 窗口的提示。 | [原来 236 次采样中 99 次无显示相机](../../.artifacts/CameraDec14/GapBeforeViews/Camera.csv)，[修正后 240 次无缺口](../../.artifacts/CameraDec14/GapAfterViews/Camera.csv)。再测装备本 241 次、强化石本 246 次均无缺口。只统计指向显示器的活动相机，离屏采样不能代表每个显示帧。 |
| 切换新队时角色逐一出现 | 原来按槽撤下旧纹理，异步完成一个显示一个。现在留着旧队动画，冷模型并行绘制首帧，最后一人就绪才同帧更新队伍。切回优先复用已准备角色，连续切换取消过期任务。 | [四个阶段的 16 张纹理](../../.artifacts/CameraDec14/FinalCheckSwap)。故意延迟第四人，等待期保留原四人，切换时四张图均有像素。缓存回切同步显示单次 0.4851 毫秒，无新增模型读取。此数值不含网络、首次加载或显示刷新。 |
| 左上计数橙色，怪物出手仍显示英雄 | 紧凑计数原来用自带橙色像素的等级字形，改用现有白色数字。原来用结果快照切换面板，批量指令会跨过中间怪物回合。现按实际主行动更新左下角色、血量和状态，普通动作镜头保留怪物显示。 | [原录像 12:24.500](../../.artifacts/CameraDec14/Monster/RefMonster.png)、[修复前](../../.artifacts/CameraDec14/FirstViews/MonsterTurn.png)、[修复后](../../.artifacts/CameraDec14/FinalCheckWaves/MonsterTurn.png)。模型为现有完整怪物骨骼，原参考更接近半身构图，大小与相位有差异。 |
| 召唤时找不到 skeleton_d_c_mon | 名单只覆盖固定出场者。预热时从已知敌人继续查普通与隐藏技能的召唤关系，补上可达的怪物模型，去重并校验引用。 | [强化石本日志](../../.artifacts/CameraDec14/StoneRunViews/Flow.log)记录首波前已具备五个模型，包含报错对象。实战通过[首波](../../.artifacts/CameraDec14/StoneRunViews/WaveOne.png)、[首领](../../.artifacts/CameraDec14/StoneRunViews/BattleBoss.png)和[结算](../../.artifacts/CameraDec14/StoneRunViews/Reward.png)。关卡通过不能证明该次一定触发了召唤。 |
| 首领入场响两遍，上阵无声 | 完整声音已经含警告前段，两条轨道重复播放。现在整段播放一次。补上上阵、换队、开战、阵亡四个原声。 | [重复采样检查](../../.artifacts/CameraDec14/Boss/Overlap.json)、[前后试听及缺口](DungeonSound.md)。离线还原不等于整机扬声器录音。 |

## 验收场景

源录像为用户提供的 2026-12-10 第二段，未确认发布日期。12:00.800 观察白色计数，12:24.500 观察阴影骸骨术士，12:35–12:40 观察首领登场，画面可见 ×1。画廊中按同尺寸完整画面对照，角色阵容、关卡、语言、等级与动画相位不同时保留差异，未判像素一致。

隔离 Unity 2022.3.62f3、Windows Editor 与 R79 签名资源跑真实请求，画面按 2348×1320 离屏采集。用旧 QA 数据验证交互和表现，用新配置独立验证强度，未把旧数据战斗截图算作新难度试玩。装备本从目录、难度、配队、换队、开战、托管、受击到结算，长按装备详情后松手关闭。该轮未再拍离开后返回难度页。强化石本探针首轮误用了子类名，改回目录类别 stone 后通过，产品未因此变动。

- [装备本计时](../../.artifacts/CameraDec14/FullViews/Flow.log)从难度进入到四人显示约 1,568 毫秒，揭幕后未多等一帧。战斗进场从开始采样至画面移交结束约 7.37 秒，其中约 3.85 秒首次采到战斗相机。该时间含编辑器加载和入场演出。这轮修复了缺相机和空位，未达到一秒进场。
- [PlayMode](../../.artifacts/CameraDec14/FinalCheck/PlayMode.xml) 58/58，[EditMode](../../.artifacts/CameraDec14/IntegratedEdit/EditMode.xml) 47/47。新增阵亡音在后续 PlayMode 验证。另有 [装备](../../.artifacts/CameraDec14/Full/PlayMode.xml) 与 [强化石](../../.artifacts/CameraDec14/StoneRun/PlayMode.xml) 各一条完整至结算路径。切队模型用独立场景测，未把纹理当成冷切队的全屏录像。
- 新上阵等通用声音涉及 GameUiFeedback 与 GameHome。阵亡声需要新 DungeonWaveArt，旧资源缺此引用时不会播放。现有已分发程序未变。本轮没有制包、部署生产或迁移用户库。下一次完整分发应构建带新版启动层和场景的新母包。

## 修改位置

| 目录 | 文件与入口 |
|---|---|
| Assets/Game/Modules/BattleScene/Scripts | BattleEntryTransition.cs 第 38 行、BattleOnlineLaunch.cs 第 438、467、602 行交接相机，BattleHudPreview.cs 第 363 行计算预热名单。BattleSimulationPreview.cs 第 596、693、1173、1385 行处理面板和死亡，DungeonWaveHud.cs 的紧凑计数及恢复逻辑，DungeonWaveTransition.cs、DungeonWaveArt.cs 的音效。 |
| Assets/Game/Common 与 Modules/Arena/Scripts | FormationData.cs 与 HotUI/TeamFormationBinder.cs 第 173、238、374 行协调显示和声音。FormationPresenter.cs 第 48 行起处理换队和有界缓存，ArenaDraftPortrait.cs 第 113 行起处理首帧和恢复。 |
| Assets/Game/Tests | EditMode/DungeonOnlineTests.cs 第 192 行起覆盖召唤，PlayMode/DungeonEntryTests.cs 第 22 行起覆盖相机，FormationModelTests.cs 第 128 行起覆盖切换，DungeonWavePlayTests.cs 第 207、436、461、507 行及 EditorContentTests.cs 检查表现，音效及相关测试见独立专题。 |
| 资源、工具、数据库 | [声音与来源清单](DungeonSound.md)及[配置、生成器、迁移与测试](DungeonTuning.md)分别列出。模块 README 和开发变更日志同步维护。[完整路径](../../.artifacts/CameraDec14/Paths.json)包含本次提交范围。 |
