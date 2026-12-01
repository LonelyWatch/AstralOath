# R52 竞技场编队、资料与账号成长

原片为用户提供的 11 月 28 日录屏。在竞技场对照中，画面有效区域约 2464 × 1200。00:10 对照两条五星播报，00:15 对照展开技能和状态说明，00:26–00:28 对照神器原画的两种方向，03:26 对照战前阵型、资源栏、角色卡与队伍操作。战场两侧的 Rank 属于账号，职业图标旁的两位数属于角色。对照采用录像中实际出现的角色，角色、技能和阵容随玩家库存与关卡变化。[原片备战帧](../../.artifacts/arena-visual-rework/reference/formation.png) · [原片、R51 与本轮逐状态对照](../../.artifacts/arena-r52/report.html)

## 行为与数据

- 服务器为新玩家提供「默认队伍1」至「默认队伍10」，起始四个位置均为空。侧栏可滚动、追加、改名；重新进页或重新登录后沿用保存的队伍和位置。[队伍读写](../../Server/Host/ArenaTower/TowerStore.Squads.cs)
- 玩家侧显示账号 Rank、昵称和段位。守方显示 Rank.70、防守队伍与关卡编号。开战前显示当前阵容的总战力及旗帜消耗。普通和快速挑战按相同准入条件、实际对局与结算处理。[服务端玩法](../../Server/Host/ArenaTower/README.md)
- 账号 Rank 采用 E7 账号经验表的累计门槛。首关首次胜利升到 Rank 2；重打胜利按关卡给基础经验。满级为 Rank 70。新手关的敌方角色等级、装备加值仍走关卡配置。[等级表与来源](../../Config/PlayerRank/README.md)
- 英雄列表、模拟战与竞技场的角色栏共用同一英雄卡预制；两位数等级角标、公共头像、技能分条与状态提示使用各自的通用资源。英雄获得播报和神器获得播报仍可点击图标进入公共资料。[通用规则](../Development/ProjectStandards.md) · [频道显示](../Development/ChanSumAnnouncem7903.md)

数据库增量迁移 026、027。既有测试账号在首次读取时可得到默认队伍，已存在的首通信息保留。运行服务使用已应用迁移的测试数据库。对战记录的侧栏入口沿用此前约定，完整回放界面等待用户的后续效果参考。

## 实测

真实 MySQL 的 11 个针对性测试全部通过，覆盖十支空队、改名与选队、断开和重连、重复挑战、快速战斗胜负及回放重算、幂等奖励、Rank 门槛与公开资料。首次胜利只扣一面旗、只给一次首通征服点，重新提交同一请求取得同场战斗。[测试结果](../../.artifacts/arena-r52/final-server.trx)

最终发布后端另以两名新游客调用实际 HTTP 接口。第 2 队改名后保留 1、3、4 号阵位，首通快照也保留这三个位置。对第 1 关的同一请求发送两次，旗帜从 5 变 4，征服点从 0 变 5，当前关变 2。另一位游客按公开 UID 查询，看到的 Rank.2 与本人一致。[脱敏结果](../../.artifacts/arena-r52/published-tower-http.json)

最终源码 EditMode 65/65、PlayMode 6/6。原片坐标归一到相同画布后，竞技场 44 项与频道 14 项布局测量均在各自列明的容差内。神器横竖画廊保留可透出的底栏，英雄资料等级上限使用较暗橙色，技能强化行全部点亮。原片与项目示例的英雄及技能不同，字形覆盖、说明行数和角色待机姿势会随内容变化。[编辑器测试](../../.artifacts/arena-r52/signoff-wide/edit.xml) · [运行测试](../../.artifacts/arena-r52/signoff-wide/play.xml) · [竞技场测量](../../.artifacts/arena-r52/signoff-wide/tower-geometry.json) · [频道测量](../../.artifacts/arena-r52/signoff-wide/channel-layout.json)

最终签名 Windows 客户端以 2464 × 1200、1920 × 1080 分别走完 14 个画面，包括初始空队、改名、追加第 11 队、两个公共资料和神器原画旋转。两档日志均记录 `ASTRAL_CODE_BOOT_OK release=52` 和完整流程成功，逐张核对实际像素尺寸及有效画面。首轮纵向主显示器将窗口宽限制为 1440；保留该轮另行记录，正式采集只调整游戏窗口到目标物理尺寸。此轮修改以静态布局和交互为主，截图用于核对界面；未单独重验既有音轨。[宽屏原生像素](../../.artifacts/arena-r52/native-final/wide/native-pixels.json) · [1080p 原生像素](../../.artifacts/arena-r52/native-final/desktop/native-pixels.json)

## Windows 本机试玩

版本 **0.1.28 / R52**。隔离资源服务使用 5392，游戏服务使用 7852。新母包基线 `4bc3fc1a8d35492697d357f385c98e6d`。归档包含客户端、后端和本机启动器，共 163 个条目，含 109 个签名资源文件；总计 2,477,335,591 字节，SHA-256 为 `438d81cdf8d99875d70266a18a5ffdc925ada2557b0b1ab2eb151ae92680c657`。原开发机直接双击试玩，完整 ZIP 解压后也可从包内启动。旧试玩入口继续使用原端口。[直接试玩](../../.artifacts/windows-r52/%E7%8B%AC%E7%AB%8B%E8%AF%95%E7%8E%A9.cmd) · [Windows 完整包](../../.artifacts/windows-r52/AstralOath-R52-Windows.zip) · [归档回执](../../.artifacts/windows-r52/archive.json) · [启动与重新打包说明](../../Tools/LocalPlay/R52IsolatedTrial.md)

另从「独立试玩.cmd」按普通启动流程进入标题登录页。五次桌面采样均未出现系统错误弹窗，标题页可见 App 0.1.28，测试结束后只关闭了本次启动的游戏进程。[普通启动实拍](../../.artifacts/windows-r52/local/normal-8714efdad90d4baa892317f5253aa379/window-3.png) · [启动回执](../../.artifacts/windows-r52/local/normal-8714efdad90d4baa892317f5253aa379/normal.json)
