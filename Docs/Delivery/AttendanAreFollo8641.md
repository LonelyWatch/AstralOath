# 签到、竞技场及背包交付记录

## 背包的两排分类

英雄职业和装备部位各七项。两排的按钮、选中底板和图标容器均来自同一嵌套预制，页面只传入分类的图标和键。每项设计尺寸为 112.5 × 87，横向步距 112.5；按钮及选中底板随同一个 CanvasScaler 缩放。预制 GUID 为 `40311bc7989dd1540a723592d205988e`。验收逐项核对父页绑定与嵌套预制来源，并在相同分辨率比较两种状态。[原片参考](../../.artifacts/attendance-visual/bag-tabs-ref.jpg) · [通用页签](../../Assets/Game/Modules/Home/Res/Prefab/BagFilterTab.prefab) · [绑定和尺寸测试](../../Assets/Game/Tests/EditMode/BagFilterTabTests.cs)

## 签到与技能提示

迁移 030 初始化 28 天与 11 种奖励物品。`merurin_attendance_reward_config` 配置每天的物品和数量，`merurin_attendance_item_config` 配置物品定义。日历查询和领奖事务实时读取配置，已领格子的物品和数量读取领用记录。编辑库表生效，无须重打客户端包。原本机 63 张业务表核对一致，保留 310 位玩家和既有领奖记录。[SQL](../../Server/Host/Foundation/Migrations/030_merurin_reward_config.sql) · [服务端规则](../../Server/Host/Attendance/README.md) · [本机迁移回执](../../.artifacts/attendance-db/local-verification.json)

签到图标数量加暗描边，奖励详情使用共用物品提示窗，减弱底板透光。签到与英雄资料技能共用按住显示、松开收起的输入逻辑。领取成功时在当天格子上播放原资源 `ui_calendar_eff` 的动画和粒子。参考片段为 6.6–8.0 秒的领奖和 14.98–15.31 秒的按住动作。[领奖原片帧](../../.artifacts/attendance-visual/claim-ref.jpg) · [长按原片帧](../../.artifacts/attendance-visual/hold-ref.jpg) · [签到绑定](../../Assets/Game/Modules/Home/Scripts/MerurinAttendanceBinder.cs) · [技能绑定](../../Assets/Game/Modules/Home/Scripts/HeroInformationBinder.cs)

## 编队与战斗

编队左侧选中光边、上阵时脚下特效采用原资源。战斗力旁的阵位图标、连胜旁的加号仅供显示。挑战期间编队页继续遮住关卡列表，到战场就绪再关闭。竞技场商店图标保持左对齐，常规字重的按钮文本在自己的内容区居中。[原片编队序列](../../.artifacts/formation-source-r55/source.jpg) · [编队绑定](../../Assets/Game/Modules/Arena/Scripts/ArenaTowerBinder.Formation.cs) · [入场切换](../../Assets/Game/Modules/Arena/Scripts/ArenaTowerBinder.cs)

普通竞技场与模拟战共用行动顺序详情和结算统计。11 月 28 日录像 05:04.5、05:05.6、05:07.4 依次展示「全体」「伤害量和恢复量」「战斗支援」。战斗服务累计双方每名参战者的实际贡献，并随快照发送，客户端按队显示占比、击杀与 MVP。[全体原帧](../../.artifacts/battle-result-stat/reference-304.5.jpg) · [伤害与恢复原帧](../../.artifacts/battle-result-stat/reference-305.6.jpg) · [战斗支援原帧](../../.artifacts/battle-result-stat/reference-307.4.jpg) · [权威计算](../../Shared/ComAstraloathShared/Runtime/Battle/BattleMatch.cs) · [统计视图](../../Assets/Game/Modules/BattleScene/Scripts/BattleResultBinder.cs)

## 核验记录

真实 MySQL 服务端测试 700/700 通过，包含签到在线改表、并发领取、历史已领格子、战斗初始回合和重连统计。在 7855 隔离服创建新账号并通过 HTTP 打完一场，三次手动操作产生 29 个权威事件。独立重算四名角色的伤害、承伤、治疗与击杀，结果与结算快照一致，重连后依旧一致。[服务端测试](../../.artifacts/arena-entry-fix/contribution-full.trx) · [隔离服实战](../../.artifacts/battle-result-stat/isolated-http.json)

背包已在 1920×1080 与 2464×1200 的 Unity 图形测试中实际切换和选中。两个交互栏各七个位置的测量偏差均小于 0.05 个设计单位。设计图标框 49.5 × 49.5。图中两种分辨率各自显示选中第三项时的状态。[上下对齐图](../../.artifacts/r55-verification/bag/toolbar-comparison.png) · [英雄栏 1080](../../.artifacts/r55-verification/bag/hero-1920.png) · [装备栏 1080](../../.artifacts/r55-verification/bag/equipment-1920.png) · [英雄栏宽屏](../../.artifacts/r55-verification/bag/hero-2464.png) · [装备栏宽屏](../../.artifacts/r55-verification/bag/equipment-2464.png)

Unity 图形运行验证 29/29，编辑器契约检查 19/19，最后对签到亮帧、编队重试和结算统计补测 7/7。统计板修复了胜利徽章穿透与沙漏遮挡数字。编队实拍分别记录角色上阵时的光柱、选中后的透地细边。行动条展开时，原片三个采样点的遮盖率为 88%、71%、14%，修后为 89%、73%、15%。签到领奖帧中，奖励格中央的 140 × 140 像素均实际增亮；金光中心接近原片的白色。数量已带深描边，白色字面相对原片仍略细。此次未改声音资源。[运行测试](../../.artifacts/r55-verification/play-release.xml) · [编辑器测试](../../.artifacts/r55-verification/edit-final.xml) · [最终取证](../../.artifacts/r55-verification/play-final-render.xml) · [签到对照](../../.artifacts/r55-verification/attendance-comparison.jpg) · [编队对照](../../.artifacts/r55-verification/formation-reference.jpg) · [战斗统计对照](../../.artifacts/r55-verification/result/comparison.jpg) · [开战等待帧](../../.artifacts/r55-verification/formation/08-formation-waiting-for-battle.png)

## Windows 本机包

R55 签名热更沿用 R52 的 Windows 0.1.28 母包。与 R54 的清单比较，110 个资源文件中 19 个有变化，合计 313,325,918 字节。开发机试玩 ZIP 共 165 项、2,482,543,681 字节，SHA-256 为 `b240eef1d7e02572fa4059817d24d838aabe1424be9d6e947912a4c1c86cdcde`。原入口已经切换至 R55 的本地签名源和游戏服，切换前已验证数据备份可恢复。[本机入口](../../.artifacts/windows-r52/%E7%8B%AC%E7%AB%8B%E8%AF%95%E7%8E%A9.cmd) · [R55 压缩包](../../.artifacts/windows-r55/AstralOath-R55-Windows.zip) · [签名与归档回执](../../.artifacts/windows-r55/archive.json) · [原入口升级回执](../../.artifacts/arena-r55/r55-inplace-upgrade.json)

使用原 R52 的 Windows 可执行文件在当前登录用户的缓存上冷启动，签名资源从 R54 升至 R55，随后进程以 R55 代码及内容启动。再次读取实际安装目录，110 个文件的长度与 SHA-256 全部符合签名清单，清单和签名字节也与归档相同。本次自动安装经过开发启动探针，手动点击更新确认弹窗的操作未取证。[原母包冷启动](../../.artifacts/r55-verification/native-cold/receipt.json) · [实际安装文件核对](../../.artifacts/r55-verification/native-cold/installed-files.json)

在原母包的 1920×1080 可见窗口切换背包，实拍两排的第一个高亮底板、七项中心和底线。对照图用相同像素坐标裁取，未缩放。旧装备演练第一次在普通新号等不到七件训练装备，随后在本机临时隔离服务为新的测试账号启用训练装备。隐藏窗口得到的黑帧已排除。可见窗口复跑后核对了实际像素，并验证了装备、卸装和强化到 +15。[实机页签对照](../../.artifacts/r55-verification/bag/native-comparison.png) · [英雄页原图](../../.artifacts/r55-verification/bag/native-hero-1920.png) · [装备页原图](../../.artifacts/r55-verification/bag/native-equipment-1920.png) · [装备验收回执](../../.artifacts/equipment-player/f55a41b5167f480687b1b9f27a9199cd/verified.json)

实机竞技场在第 1 关胜利（2 次手动输入）、第 32 关失败（6 次手动输入），均从备战进入战场，打开战斗统计后返回列表。胜利解锁下一关，失败保留第 31 关通关进度。两场各扣一张入场券。首轮脚本在当天签到动画开始时就检查最终勾选状态，早于定位到的第 11 帧。保留首轮失败回执，当天复用相同账号，重新打开活动验证 28 格，再验证完整战斗。战斗统计原图已目视核对。[首轮回执](../../.artifacts/r55-verification/native-runs.json) · [复验回执](../../.artifacts/r55-verification/native-repeat.json) · [胜利统计](../../.artifacts/r55-verification/native-repeat-win/04-statistics.png) · [失败统计](../../.artifacts/r55-verification/native-repeat-loss/04-statistics.png)
