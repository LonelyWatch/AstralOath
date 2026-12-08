# 12 月 9 日资源、界面与云端回放修复

## 状态与版本

本记录随任务持续更新。当前源码和 Editor 验收大部分完成，正式新母包、资源 70、同源服务和原生完整战斗上下文尚待执行，不能把以下截图称为已分发。此前真正分发的是 Windows 0.2.1／R67；用户六份未提交字体、材质及导入设置保留，不混入新包。

本轮仅由当前聊天的内部代理分工，已停止与另一个聊天的协调。Root 独占 Git、工程设置、构建和真实服务操作。用户要求全部处理、自行验证、整理记录后关机，不再询问。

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

只读实际玩家数据后定位原场景为记录 43：Rank 1→2、恢复 75 点，初始五角色中有执行官维德瑞 `c2007`，磁带正含报错前的 `c_wilderd_m_skill_02`。记录 44 是另一场 Rank 2→4，不能替代。43 的 fixture 是实际数据库快照投影，不冒充 HTTP 原字节；首末完整快照及两帧顺序已核。最终还须自然播这场→真实 Returning→卸载／关闭历史租约→继续观察 Rank。[原场景来源与 SHA](../../.artifacts/RankFix/LiveContext/Provenance43.json)、[调查](../../.artifacts/RankFix/LiveContext/Investigation43.md)。

## 重启、交付与剩余验证

程序集修正后的实际构建通过了 stripped AOT 链接，但在正式母包之前的 release 热更编译又暴露诊断开关合同不一致。`BattleVoice` 现仅在 `UNITY_EDITOR || DEVELOPMENT_BUILD` 内设置 FMOD 采样开关；音效、语音的正常路径不变。真实 release 编译先 RED，修后 11 个热更 DLL、Bootstrap 属性合同及旧延迟测试共 10/10 通过。最终 IL2CPP 母包仍待构建，未把临时 strip Player 当成发行产物。[原始回归](../../.artifacts/Dec9Delivery/ReleaseAudio/Completion.json)。

源码 `3e67eb183891486b04b4ab9ba703e16ca13647e5` 已推送，远端 Foundation [48170737316](https://github.com/LonelyWatch/AstralOath/actions/runs/48170737316) 实际成功。第一轮新母包因隔离 Library 尚未安装固定 HybridCLR 而失败；使用已锁定的离线源码安装 9.0.3／运行时 9.0.1 后独立检查通过，没有升级依赖。第二轮真正进入 CIL Linker，发现延迟提示 helper 虽处 Common 命名空间，却编入 HotUI，令原 AOT CharacterLab 新增对热更 UI 的引用而失败。helper 已连原 meta 移到 Common，程序集归属真实 RED 后与八项旧延迟回归共 9/9 通过；真实 DLL 确认 CharacterLab 不再引用热更 UI。修后原生链接尚待重跑，失败包未分发。[程序集边界证据](../../.artifacts/Dec9Delivery/AotBoundary/Completion.json)。

当前账号库的完整 80 表已逐表取得行数与全值 canonical 摘要，并产生当前用户 DPAPI 加密备份，解密回读 SHA 相同；只完成备份，尚不等于克隆恢复或迁移通过。现运行的 MySQL 为 monitor 3096 与监听子进程 30568，同一 datadir／33591；它仍带首次配置的 `init-file`。新恢复参数明确剔除此项，普通启动不会再执行初始化。原值凭据已另封存为本机 DPAPI，原账号、密码和 SMTP 均未重置。克隆演练脚本暴露的 Task 返回值污染和 mysqldump 不支持的连接超时参数均保留真实失败，再作窄修；它们没有写原库。

普通 Editor 原先只有“读取仍存活的配对”，没有重启服务路径。新增当前激活 starter 的固定描述符入口，交互本机默认 Play 必要时恢复服务；batch、测试隔离、外部地址和不同显式 profile 不启动。localhost／127:7728 受限别名可复用相同签名配对，保显式地址。20 项真实 RED 后，专项及旧启动共 29 通过、7 项有明确现配对前提而跳过。新 helper 不会初始化、迁移或重置数据库，普通启动只核既有 051；真实激活和重启循环尚待执行。

最终计划为 App 0.2.2 的新最小母包（内部构建 69）与同源签名资源 70，保原玩家库与 SMTP。源码提交、实际 freeze、80 AOT、最终签名、ZIP、同源服务、冷／暖启动、原 43 与云端 44 的原生截图、完整门禁和关机结果将在完成时补到本节。当前以上未执行项均不得称已分发。

R68 签名曾因临时复制峰值而真实失败，原失败及正常续签证据保留。自动审批拒绝删除失败 pending，未绕过；更窄的 unsigned 复制和完成缓存经逐 SHA／文件 ID 及严格锁检查退休。所有实际签名历史资源、源、母包和 AOT 保留；详情在 `.artifacts/Dec9Delivery`。本项磁盘故障没有改玩家数据，未以失败产物更新正式入口。
