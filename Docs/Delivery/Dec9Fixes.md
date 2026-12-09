# 12 月 9 日资源、界面与云端回放修复

## 状态与版本

本记录随任务持续更新。源码 `0f90c2821156a7f46a3ce240da268fd9b2441932` 已完成 App 0.2.2 最小母包 69、同源资源 70 构建、正常签名与独立 Verify；客户端 ZIP、原玩家库 051、同源服务激活及正常入口重启恢复已有实际回执。Native70 冷／暖正在运行，原记录 43 与云端 44 的 Native 组合验收仍待最终结果，当前不把这些待验项称为通过。此前完整验收发行是 Windows 0.2.1／R67；用户六份未提交字体、材质及导入设置保留，不混入新包。用户最新已取消关机，完成后保留配套服务，不执行自动关机。

本轮母包基线为 `ed2b040191a8426f9b3bce1d7aa74716`，资源 70 的已签归档 ID 为 `7e6e5b2ed2df43c481bc9824ef719bb6`。实际 SourceRoot 为 `.artifacts/UnityRankProbe`，SourceFreeze SHA-256 为 `f80d44c76519a3490472dd0f4db217c0c5394d2371dfec7f5a5b992ed460b0af`；Audit69／70 核对 80 份 AOT、58 个实际图集、零缺失输入及七项逐项批准的导入／派生差异，不宣称所有源文件逐字不变。Audit70 SHA-256 为 `8ca59f6a8935b35e36b43efe4d4ffe0212a2cbb2d7e3714687cfab27329899de`。[母包实际退出与包装器边界](../../.artifacts/Dec9Delivery/MotherExit.json)、[热更构建退出](../../.artifacts/Dec9Delivery/HotExit.json)、[母包审计](../../.artifacts/Dec9Delivery/Audit69.json)、[热更审计](../../.artifacts/Dec9Delivery/Audit70.json)。

同一源码的远端 Foundation [48183932336](https://github.com/LonelyWatch/AstralOath/actions/runs/48183932336) 已实际成功；[当前公开状态回执](../../.artifacts/Dec9Delivery/ReleaseAudio/RemoteCiPublic.json) 与旧的进行中查询快照分开保留。母包包装器曾因成功的进程内 PS1 未设置 `$LASTEXITCODE` 返回 1；真实 Unity 退出、输出及日志另核为 0，恢复判定记在 MotherExit，不把包装器失败抹掉。

本轮仅由当前聊天的内部代理分工，已停止与另一个聊天的协调。Root 独占 Git、工程设置、构建和真实服务操作。用户最新明确“不用关机了”，取消此前关机安排；完成后保留本轮配套服务。

## 图集与通用资源

目标来自用户明确要求：使用 Unity 可拖入整个文件夹的 SpriteAtlas V2，跨场景货币图归通用目录。现版本已经是 V2 模式，问题是作者仍逐个加入精灵。本轮 58 个 Unity 图集改成独占文件夹收集；228 对纹理／meta 移动，保原像素、GUID、地址及导入设置。字体字形页和骨骼源 atlas 保留各自格式，不混成 UI 图集。

实际 `Dec9EditGreen1` 中图集及依赖八项通过，包括新图自动加入、普通 Image 依赖、独立金币切片和原邮件作者。228 对文件及 58 份 atlas meta 在导入后逐 SHA 保全。完整路径与源依据：[OwnedPaths](../../.artifacts/AtlasReview/OwnedPaths.txt)、[导入后检查](../../.artifacts/AtlasReview/PostUnityPreservation.json)。

## 萝菲与购买提示

裁剪依据为用户提供的萝菲召唤页截图与原始角色动画。实际问题发生在动画海报的方形离屏视口，原右侧超出 0.1213；保中心、1701 高度及视场，只把该海报视口拓展到 1.3。三比例完整 idle 周期均通过，伊赛丽亚取景保持。对照：[原用户图](../../.artifacts/Dec9Fixes/Reference/UserRavi.png)、[萝菲／伊赛丽亚六图](../../.artifacts/RankFix/RaviPosterGreen1)。

S3 使用原 FMOD 日文键 `voc_c1019_sk3_1_1`，实际回调、一次播放、暂停不重起与关闭释放通过；不是人工试听。购买则复用原单项领奖声音，提示独立重取并持有图标，在原窗口释放后仍显示。真实旧图标失效 RED→GREEN，中文自然蓝条的同帧开／关图标像素差通过。[购买真中文蓝条对照](../../.artifacts/PurchaseFix/BlueGreen)、[声音与画面对照边界](../../.artifacts/PurchaseFix/BlueReview.json)。

## GM、等级字与加载提示

GM 按用户要求使用整项方形卡片，图像、名称、持有量分区；添加后保留选中和滚动，补齐三类企鹅。同项重复点击保留输入数量，服务器刷新后仍按当前余额或默认发放量初始化。初版“小方图加长行”未当作完成。实际三比例 21 图复看另发现选中触发通用 disabled tint，仅在 GM Binder 保持卡片可交互、以金框选中；Common 按钮未改。[修改前](../../.artifacts/GmUsability/VisualGridFinal)、[修后 21 图](../../.artifacts/GmUsability/VisualReadable)、[实际 6/6 与逐图记录](../../.artifacts/GmUsability/ReadableGreen.json)。

竞技场跳关只推进本人可挑战关卡，较低目标不撤销解锁，不伪造胜利、不发首通或奖励。独立真实 MySQL 专项 3/3、完整 2794/2794 均零跳过；最终 409 项服务端输入复核相同。主玩家 33591 未用于该测试。[数据库原始记录](../../.artifacts/GmUsability/Database/Run20261208T192915556Z0d9e31/Receipt.json)。

竞技场双方 Rank 使用个人资料相同的前缀图与 `HeroLevelDigits`。三比例 × Rank 2／70／150 九图通过；仅五份原 YAML 对象及八份新图形对象有意变更，其余序列化浮点噪声已排除，原 meta／对象身份保留。[九图](../../.artifacts/RankFix/TowerGreen2)、[精简前后对象收据](../../.artifacts/Dec9Fixes/PrefabCleanup/Receipt.json)。

业务模块与稳定启动层均采用 350 ms 延迟提示，读取立即开始，快读不闪文字，关闭／完成／新请求后旧计时不能覆盖当前显示；错误即时显示。共享 helper 八项、稳定启动两项实际通过，规范已写入 AGENTS 和通用规范。游戏和角色实验室启动均使用同一稳定层实现。

## 资源校验与回放

保留每次发行的完整 RSA、路径、树、大小及每文件 SHA；没有以大小、mtime 或旧校验标记代替摘要。Windows 使用 BCrypt 流式 SHA256，同一 1043 文件、7,330,569,576 字节，Unity Mono 由 42,879.493 ms 降至 4,132.4944 ms，安全回归 15 项通过。原生重开时间须另列，不把 Editor 数字冒充 Native。[测量](../../.artifacts/Dec9Replay/HashBench)、[决策](../Architecture/Adr/WindowsContentHash.md)。

记录 44 原本已经在 MySQL；客户端本地资源门槛、Editor profile 的默认端口排除导致入口禁用／无历史 provider。本轮解除该错误门槛，下载交给正式可信历史归档提供器，关闭取消不再迟到开场。两独立实际 HTTP 客户端取得相同完整磁带；逐完整快照、相邻操作双箭头及终局退一步在真实 R67 媒体下通过。最初四项 Cloud 合同是真 RED，采用后四项通过；生产磁盘空间委托新增一项也已 RED→GREEN。[双 HTTP](../../.artifacts/Dec9Replay/Live/CloudReceipt.json)、[Editor 回放](../../.artifacts/PreviewApiFix/Dec9PlayFinal1/Results.xml)。

## 升级原生报错的调查边界

原 R67 日志确有持续 `RankUpPlayback.Step` 空引用。Editor 普通播放、清理后重开、场景卸载、真实禁用 Home Canvas 下的 SocialPanel／Binder，以及 2.5／5／20 秒大帧跨 intro→loop 均通过。场景卸载初测两项失败仅是额外的 scene 身份断言；隐藏舞台与五个网格实际存活，不能把它写成 NRE 复现或随意加入 SceneMove／null guard。

旧 R67 母包的 R68 诊断仅增加阶段记录，实际 Native Rank 2／70／150 三项通过、三幅实拍已逐张查看，原 67 指针、完整 payload 和服务已恢复。它仍不能证明原战斗上下文已修。[真实原生回执](../../.artifacts/RankFix/Packaging/NativeRun72ef1183c3984550912b15737b570034/Completion.json)。

只读实际玩家数据后定位原场景为记录 43：Rank 1→2、恢复 75 点，初始五角色中有执行官维德瑞 `c2007`，磁带正含报错前的 `c_wilderd_m_skill_02`。记录 44 是另一场 Rank 2→4，不能替代。43 的 fixture 是实际数据库快照投影，不冒充 HTTP 原字节；首末完整快照及两帧顺序已核。[原场景来源与 SHA](../../.artifacts/RankFix/LiveContext/Provenance43.json)、[调查](../../.artifacts/RankFix/LiveContext/Investigation43.md)。

Editor 已自然播放记录 43，以同一资源 provider 经真实 `RankUpBinder`／SocialPanel 执行 Returning→生产退出与场景清理→自然观察 3.5 秒→实际 Continue；舞台和输出纹理仍存活，继续只回调一次并释放舞台，未复现原 NRE。该用例未关闭历史资源租约，3.5 秒也不是 SDK 全局卸载的显式完成屏障；不能据此替代最终 Native 的历史租约关闭及 44 冷归档流程。[真实 Binder 回执](../../.artifacts/Dec9Delivery/RankCombined1/Return/Receipt.json)。

RankCombined1 实际四项中三项通过、一项因初始 intro 的近透明帧像素断言失败；没有 NRE，原生图形对象仍存活，原失败保留。RankCombined2 只重跑这一项，保持原错误及存活断言，按原时钟自然等待 2200 ms 进入 loop 后通过 1/1；没有 seek、改透明度或产品修复。这是夹具时点纠正，不能合并写成一次 4/4 或宣称原故障根因已修。[首轮 XML](../../.artifacts/Dec9Delivery/RankCombined1/Run.xml)、[单项复测与边界](../../.artifacts/Dec9Delivery/RankCombined2/Completion.json)。

## 重启、交付与剩余验证

程序集修正后的实际构建通过了 stripped AOT 链接，但在最终母包之前的 release 热更编译又暴露诊断开关合同不一致。`BattleVoice` 现仅在 `UNITY_EDITOR || DEVELOPMENT_BUILD` 内设置 FMOD 采样开关；音效、语音的正常路径不变。真实 release 编译先 RED，修后 11 个热更 DLL、Bootstrap 属性合同及旧延迟测试共 10/10 通过。此后已从修后 `0f90c282` 完整构建母包 69 和热更 70；临时 strip Player 仍不是发行产物，完整构建也不替代签名和 Native 运行。[原始回归](../../.artifacts/Dec9Delivery/ReleaseAudio/Completion.json)。

较早源码 `3e67eb183891486b04b4ab9ba703e16ca13647e5` 的远端 Foundation [48170737316](https://github.com/LonelyWatch/AstralOath/actions/runs/48170737316) 实际成功；它不替代本节当前 `0f90c282` 的 CI 回执。第一轮新母包因隔离 Library 尚未安装固定 HybridCLR 而失败；使用已锁定的离线源码安装 9.0.3／运行时 9.0.1 后独立检查通过，没有升级依赖。第二轮真正进入 CIL Linker，发现延迟提示 helper 虽处 Common 命名空间，却编入 HotUI，令原 AOT CharacterLab 新增对热更 UI 的引用而失败。helper 连原 meta 移到 Common 后，程序集归属真实 RED 与八项旧延迟回归共 9/9 通过，真实 DLL 确认 CharacterLab 不再引用热更 UI；后续完整母包已经通过。失败包未分发。[程序集边界证据](../../.artifacts/Dec9Delivery/AotBoundary/Completion.json)。

当前账号库的 80 张表、11,382 行与 49 条迁移历史已取得列定义摘要、行数及全值 canonical 摘要，并生成当前用户 DPAPI 加密备份、解密回读 SHA 相同。独立 33594 的真实克隆恢复、051 迁移及再次幂等执行已通过：SourceBefore＝SourceAfterDump＝CloneRestored＝SourceFinal 的旧表和迁移记录逐项一致；克隆迁移后只新增空的 `development_tower_unlock` 表，迁移历史 49→50，原 49 条校验和与时间不变，再次执行完全一致。该演练使用新实例自己的管理身份和唯一 named pipe，克隆已停止；不把它称为 Ops strict3 恢复通过，也不把列定义摘要称为完整 DDL／触发器审计。此后原库 051 已在新 scope 下实际应用并幂等复跑通过，账号、口令及 SMTP 未重置。[克隆保全回执](../../.artifacts/Dec9Delivery/Database/Run20261208T231655709Z88fb45/CloneGreen.json)。

此前 TCP 引导、Task 返回值污染及 mysqldump 不支持的连接超时参数造成的演练失败均保留，没有据此写原库。较新一轮克隆也实际通过，但原库 Apply 在写入前把新鲜证据误判为 stale：PowerShell 7 已反序列化的 UTC DateTime 又被转成字符串解析并二次转时区，偏移八小时。共用时间 guard 的真实 RED 与 19/19 GREEN 保留，Upgrade／StopSource 均使用修后 guard；此后以新脚本 scope 重新克隆并完成原库 Apply，没有拿修前 CloneGreen 越过 scope pin。[新一轮克隆](../../.artifacts/Dec9Delivery/Database/Run20261209T003025744Zaeddee/CloneGreen.json)、[时间守卫失败](../../.artifacts/Dec9Delivery/Database/TimeEvidenceRed.json)、[19 项修后守卫](../../.artifacts/Dec9Delivery/Database/TimeEvidenceGreen.json)。日常恢复参数剔除首次初始化 `init-file`，凭据按原值封存为本机 DPAPI；最终原库 Apply 已核同一备份、SourceBefore、Host、脚本 scope 和执行后摘要，具体保全结果如下。

普通 Editor 原先只有“读取仍存活的配对”，没有重启服务路径。新增当前激活 starter 的固定描述符入口，交互本机默认 Play 必要时恢复服务；batch、测试隔离、外部地址和不同显式 profile 不启动。localhost／127:7728 受限别名可复用相同签名配对，保显式地址。20 项真实 RED 后，专项及旧启动共 29 通过、7 项有明确现配对前提而跳过。新 helper 不会初始化、迁移或重置数据库，普通启动只核既有 051。本次已实际激活 70，随后真实停止本轮配套进程，经正式 `Tools/LocalPlay/EnsureServices.ps1` 恢复并完成 VerifyRestarted；新进程仍为同一 datadir、相同身份和当前 Editor 配对，不带 init-file。[本机激活](../../.artifacts/Dec9Delivery/Activation.json)、[真实停止与正常入口恢复回执](../../.artifacts/Dec9Delivery/RestartCheck64a13a3bd18b437ba10beb34a4876a83.json)。

正常 PackageUnity 主包与 Replay 子包签名、随后独立 Release Verify 均实际退出 0。最终资源 70 为 1,043 个签名文件、7,462,521,434 字节；SignedReceipt SHA-256 为 `8ce866047beac4d5a6ac2c0c7e6f21bb3220744aaaf7ca114580a1ee4e3d4b41`，manifest SHA-256 为 `1ca6731e7d3116131d4eee4e5273cf1d639e03daa620aeceac06c96f9f2ee0a8`。来源仍为实际隔离工程，不手换 DLL、manifest 或 payload。[签名输入](../../.artifacts/Dec9Delivery/SigningInput.json)、[签名回执](../../.artifacts/Dec9Delivery/SignedReceipt.json)、[正常签名日志](../../.artifacts/Dec9Delivery/Sign.log)、[独立验签日志](../../.artifacts/Dec9Delivery/Verify.log)。

客户端为 32 个运行文件、180,445,724 字节；ZIP 共 34 项（含 README 和 StartClient）、70,967,438 字节，SHA-256 为 `1f5bca888a7ff6e631a2203c6ea876e2868330d6926331648ab653bd60a60c47`，CRC／逐项 SHA 与二次解压核对均通过。ZIP 不含后端、凭据或私钥。工作区入口为 [StartR70.cmd](../../.artifacts/windows-r70/StartR70.cmd)，[ZIP](../../.artifacts/windows-r70/AstralOathR70.zip) 与[完整交付身份](../../.artifacts/windows-r70/Delivery.json)可打开；此处只声明制作与身份检查完成，Native 冷／暖尚待结果。

最终新 scope 的克隆通过后，原玩家库已实际应用 051 并幂等复跑：80 张旧表的列定义摘要与引擎保持，79 张业务表的行数和全部 canonical 值摘要保持；`foundation_migrations` 的原 49 条校验和与时间逐条保持，新增一条 051，不能把该表的整体摘要也称为不变。只增加空的 `development_tower_unlock`，表数 80→81、迁移数 49→50。原实例通过自己的既有 shutdown event 正常退出，monitor／server 均 exit0；随后同 data 恢复并激活配套 R70。没有重建 schema、重置账号凭据、创建账号或补发奖励；完整 DDL／索引／外键定义未独立比对的限制仍保留。[原库 SourceGreen](../../.artifacts/Dec9Delivery/Database/Run20261209T004508217Z3510fe/SourceGreen.json)、[正常停止](../../.artifacts/Dec9Delivery/Database/Run20261209T004508217Z3510fe/StopSourceGreen.json)、[独立最终保全审查](../../.artifacts/Dec9Delivery/Database/FinalReview.json)。

尚待 Root 补齐的最终项：

- Native70 普通 Windows 桌面冷安装、暖重开、实际 active／healthy／pending、错误日志、进程退出与下载／时间口径。
- Native 原记录 43→Rank→场景和历史租约关闭→继续观察→记录 44 空历史缓存下载的真实回执与截图；未复现不能改写为 NRE 根因修复。
- 最终源码／提交／签名／ZIP／原生证据对应关系、实际视听限制、最终空间及配套服务保留状态。关机已取消，不再列关机为待办。

R68 签名曾因临时复制峰值而真实失败，原失败及正常续签证据保留。自动审批拒绝删除失败 pending，未绕过；更窄的 unsigned 复制和完成缓存经逐 SHA／文件 ID 及严格锁检查退休。所有实际签名历史资源、源、母包和 AOT 保留；详情在 `.artifacts/Dec9Delivery`。本项磁盘故障没有改玩家数据，未以失败产物更新正式入口。

## 修改位置短附录

本附录行号对应源码 `0f90c2821156a7f46a3ce240da268fd9b2441932`。下列每个入口均以当前 Main 原字节／仅 CRLF→Git LF 规范化与本轮 SourceFreeze 校验；精确 SHA、行内容与路径在[KeyLocations.json](../../.artifacts/Dec9Delivery/DocDraft/KeyLocations.json)，不是已发布包或 Native 通过声明。只读源码核对，不执行 SDK／服务／凭据或 Git。

[原3e67完整暂存路径清单](../../.artifacts/Dec9Delivery/StagedPathsFinal.txt)共1,170条，含移动前后路径；[原3e67提交回执](../../.artifacts/Dec9Delivery/Commit.log)按Git重命名统计为714个变更文件，不把两种口径互换。其后AOT helper移位和release声音guard分别见[AOT移位收据](../../.artifacts/Dec9Delivery/AotBoundary/MoveReceipt.json)与[release编译修复收据](../../.artifacts/Dec9Delivery/ReleaseAudio/PatchReceipt.json)。

- **萝菲海报**：[ArenaUiBuilder.Summon.cs 28行](../../Assets/Game/Editor/ArenaUiBuilder.Summon.cs) 定义1.3宽高比，[SummonWindow.cs 149行](../../Assets/Game/Modules/Summon/Scripts/SummonWindow.cs) 保1701高度，[HeroRosterPortrait.cs 257行](../../Assets/Game/Modules/Home/Scripts/HeroRosterPortrait.cs) 令离屏视口匹配承载比例。
- **萝菲原语音**：[SummonBattlePreviewBuilder.cs 88行](../../Assets/Game/Modules/BattleScene/Editor/SummonBattlePreviewBuilder.cs) 装配当前英雄JP bank，[BattleSkillPreviewSession.cs 66行](../../Assets/Game/Modules/BattleScene/Scripts/BattleSkillPreviewSession.cs) 创建独立声音owner，[同文件 198行](../../Assets/Game/Modules/BattleScene/Scripts/BattleSkillPreviewSession.cs) 转发暂停；释放沿既有Dispose。
- **购买提示**：[ShopGrant.cs 16行](../../Assets/Game/Modules/Shop/Scripts/ShopGrant.cs) 保存quote的Resource／OfferId；[StartupNavigation.TowerShop.cs 319行](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.TowerShop.cs) 在提示自己的scope重取sprite资源，[同文件 294行](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.TowerShop.cs) 加载原SingleReward声音。
- **竞技场Rank字**：[ArenaUiBuilder.TowerFormation.cs 32行](../../Assets/Game/Editor/ArenaUiBuilder.TowerFormation.cs) 共用HeroLevelDigits与RankPrefix，原预制局部刷新入口在同文件55行。
- **GM整卡／滚动**：[GmIconAuthor.cs 51行](../../Assets/Game/Editor/GmIconAuthor.cs) 生成180方形Grid，[GmRowLayout.cs 20行](../../Assets/Game/Common/GmRowLayout.cs) 是无业务引用的通用card配置；[DevelopmentGmWindowBinder.cs 324行](../../Assets/Game/Modules/FoundationDemo/Scripts/DevelopmentGmWindowBinder.cs) 保存／恢复scroll和选中，[同文件 363行](../../Assets/Game/Modules/FoundationDemo/Scripts/DevelopmentGmWindowBinder.cs) 同项点击不重置输入，[同文件 398行](../../Assets/Game/Modules/FoundationDemo/Scripts/DevelopmentGmWindowBinder.cs) 保选中卡亮度。真实图装配见[StartupNavigation.cs 255行](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.cs)。
- **GM权威跳关**：[Server/Host/Program.cs 108行](../../Server/Host/Program.cs) 限dev＋loopback，[InventoryEndpoints.cs 79行](../../Server/Host/Inventory/InventoryEndpoints.cs) 从认证owner取本人身份；[SummonStore.DevelopmentGm.cs 45行](../../Server/Host/Summon/SummonStore.DevelopmentGm.cs) 校验bounds并在事务内幂等／审计，[GmTowerProgress.cs 30行](../../Server/Host/ArenaTower/GmTowerProgress.cs) 只提升本人解锁，[TowerStore.cs 126行](../../Server/Host/ArenaTower/TowerStore.cs) 用于挑战准入。表入口为[051GmTowerUnlock.sql 1行](../../Server/Host/Foundation/Migrations/051GmTowerUnlock.sql)；真实owned查询在[SummonStore.DevelopmentGm.cs 151行](../../Server/Host/Summon/SummonStore.DevelopmentGm.cs)。
- **58图集／Common图标**：[CommonAtlases.cs 38行](../../Assets/Game/Editor/CommonAtlases.cs) 同步独占folder packables，[UiAtlasPackRule.cs 41行](../../Assets/Game/Editor/UiAtlasPackRule.cs) 展开folder实际sprite依赖。完整58atlas／62folder／零重叠归属见[归属manifest](../../.artifacts/AtlasReview/AfterStandalone.json)，228对移动与独立资源保留见[本域路径清单](../../.artifacts/AtlasReview/OwnedPaths.txt)。跨页Energy映射示例见[Config/NameMap.json 65189行](../../Config/NameMap.json)，导入器保持同一归属：[ImportCommerce.py 102行](../../Tools/Shop/ImportCommerce.py)、[ImportMailAssets.py 21行](../../Tools/Mail/ImportMailAssets.py)；SourceKeys未改身份。
- **延迟提示／AOT归属**：[Common/DelayedLoadingHint.cs 9行](../../Assets/Game/Common/DelayedLoadingHint.cs) 物理编入Common AOT，保namespace／API／GUID；[EntryHintDelay.cs 15行](../../Assets/Game/Bootstrap/EntryHintDelay.cs) 独立维护稳定层350ms门槛，分别由[FoundationBootstrap.cs 64行](../../Assets/Game/Bootstrap/FoundationBootstrap.cs)与[CharacterLabBootstrap.cs 51行](../../Assets/Game/Bootstrap/CharacterLabBootstrap.cs)接入，不静态依赖热更UI。
- **Windows完整摘要**：[ContentHash.cs 31行](../../Shared/ComAstraloathShared/Runtime/Updates/ContentHash.cs) 用BCrypt流式SHA256，[ContentStorage.cs 256行](../../Shared/ComAstraloathShared/Runtime/Updates/ContentStorage.cs) 仍逐项比较签名清单摘要；不是按大小或mtime跳过校验。
- **云端回放／相邻箭头**：[BattleRecordsBinder.cs 148行](../../Assets/Game/Modules/Arena/Scripts/BattleRecordsBinder.cs) 不因本地未装archive禁用合法记录，关闭取消在[同文件 143行](../../Assets/Game/Modules/Arena/Scripts/BattleRecordsBinder.cs)；[StartupNavigation.Records.cs 103行](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.Records.cs) 经正式历史provider挂载，[StartupContent.cs 208行](../../Assets/Game/Bootstrap/StartupContent.cs) 为签名Editor profile装配可信来源；[ReplayBarBinder.cs 38行](../../Assets/Game/Modules/BattleScene/Scripts/ReplayBarBinder.cs) 四箭头均按相邻操作step，未更改原磁带。
- **Editor／本机服务恢复**：[EditorPlayStartup.cs 109行](../../Assets/Game/Editor/EditorPlayStartup.cs) 限默认本机、非batch及无显式外部配置，[同文件 134行](../../Assets/Game/Editor/EditorPlayStartup.cs) 受控调用；[Tools/LocalPlay/EnsureServices.ps1 7行](../../Tools/LocalPlay/EnsureServices.ps1) 复核激活描述符／路径／SHA，失败不继续Play。普通starter不初始化或迁移数据库。
- **发布编译音频guard**：[BattleVoice.cs 103行](../../Assets/Game/Modules/BattleScene/Scripts/BattleVoice.cs) 仅给诊断属性赋值加UNITY_EDITOR／DEVELOPMENT_BUILD条件，正常音效和语音路径不改；[LoadingAssemblyTests.cs 26行](../../Assets/Game/Tests/EditMode/LoadingAssemblyTests.cs) 使用真实非development热更编译约束该合同。

本附录只定位源码；签名、ZIP、原库051与服务恢复已取得独立回执，Native70与Cloud最终运行结果仍由Root另补。用户最新取消关机，完成后保留配套服务；不执行自动关机。
