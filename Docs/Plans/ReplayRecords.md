# 战斗记录与确定事件回放

2026-12-02 用户追加需求。此页记录实现设计，不代表已部署或已完成画面验收。

## 范围与可观察行为

当前真实玩家战斗为竞技场爬塔和双人模拟战。战斗开始分配全服递增 BIGINT 编号，从1开始，展示至少8位（00000001）；回滚可留间隙，不复用编号，超过8位继续完整显示。只列出已结算记录。本人/全服在当前realm内查询，默认每页20条，最大50条，以编号游标分页；不返回内部账号资料或令牌。开发预览不进入公开列表。

原存储的Tower英雄/防守快照和Arena命令能够在同一规则下重演，但均依赖当前catalog，Arena内存历史还截断至2048事件。因此本次不把重连缓存称为回放。新增独立不可变事件磁带，保存开场和每次接受命令后的完整权威快照/事件、命令、seed、规则版本、完整配置快照及其hash、来源阵容/装备/技能和可公开的玩家名字/头像。完成标记与战斗结算、操作审计使用同一事务；source battle唯一键防重试生成重复记录。

模拟战从当前行动方的实际ready回执时间计决策等待，同时保存从该回合创建到操作接受的总等待、presentation时间和是否服务端超时。统一服务器毫秒，回放按记录延迟，客户端不提供可伪造的等待时长。已有战斗没有完整时序，明确不补造可回放数据。

## 数据与兼容

新增038BattleReplay.sql，旧037数据库须先备份、在恢复副库演练再迁移。旧表和玩家进度保留；不删除历史记录。数字SQL前缀属于迁移身份精确保留，不能因UI命名规则改变已执行迁移checksum。客户端新增读取协议；未部署迁移不可声称R60已分发。

规则变动后直接播放已保存的事件及快照，不重新调用最新战斗规则。保存表现配置与签名内容身份；需要原历史签名资源才能保证原视觉。资源历史无法取得时显式拒绝声称原样视觉，不静默改用最新素材。角色模型、配置/表现hash与事件确定性分别验收。

## 顺序与验证

1. 编号、游标/limit、事件连续性、时序与realm/隐私失败测试。
2. 迁移与事务写入、模式结算整合、只读HTTP。
3. 隔离MySQL真实验证幂等/回滚/分页/不同玩家与realm、开场即结算和超时。
4. 客户端列表/结果/事件回放与操作等待、离开取消释放；实现与普通 Unity/Player 验收分别留痕。
5. 最终截图、包与来源版本对应；此处服务器测试不能代替UI/Player或原版画面。

## 2026-12-02 后端实测

实现与HTTP合同见 [BattleRecords](../../Server/Host/BattleRecords/README.md)。本次仅新建独立 `battle_record_<guid>` 库，原连接文件只读，未对主库执行DDL。38份迁移实际应用；开始分配编号、结算事务写完成、回滚不发布、来源幂等、当前realm、本人/全服、逐帧分页、完整对局和重启读取均进入真实SQL验证。

完整.NET服务端回归 **732通过/0失败/0跳过**（`.artifacts/battle-record-review/FullSql.trx/.log`），晚ready丢回放等待的实际先红后绿见TimingRed.trx、TimingGreenVerified.trx。新的接口最初为编译缺失失败，另保留SDK和测试清理失败，不混称运行通过。测试库名和来源hash回执在Database.json/Result.json，不写入凭据。客户端UI、原生回放、历史签名资源实际可加载、主库迁移和分发仍由协调者验证，不能由这些后端结果代替。

## 客户端依据与接入

实际查看只读原资源 `tutorial/help_inforta_10_1_image.png`（原生战斗回放底栏、回合、播放/暂停与前后箭头）和 `help_inforta_10_2_image.png`（记录详情、双方头像、回放入口）。证据原图保存在 `.artifacts/battle-record-review/Reference`，CSB解析在同目录 `Source`：`pvplive_history_item`、`pvplive_battle_history_info`、`pvplive_battle_history_share`、`inbattle_replay`、`replay_bar`。原图教程有占位/混淆文本，只据构图和资源身份，不声称其中文文案是原作实机。官方公开入口为 [Match History](https://epic7.onstove.com/en/gg/rank/server)。本轮本人/全服及游标分页是项目新增组合，尚无原版逐像素同状态实机，不标「画面相符」。

`Tools/BattleScene/ImportReplayArt.py` 只导入5张实际使用的原生回放条/图标，原PNG字节未改；资源 `Replay/Source.json` 记录路径与SHA256，`--check` 实际通过。Arena页复用共享PlayerAvatar、按钮、ChoicePopup（原黑白边框）、原蓝色页签。没有给面板叠加按下变暗，板内阻挡射线，板外关闭交给通用Panels淡入淡出。生成入口 `ArenaUiBuilder.GenerateBattleRecords()`，不修改其他模块预制；生成器分部文件名 `ArenaUiBuilder.BattleRecords.cs` 随类型身份精确保留，是20字符扫描例外。

运行接线：`BattleRecordApi(endpoint,bearer)` 仅GET；`BattleRecords.ForInstance` 或注册后的WindowCoordinator绑定；`BattleRecordLabels.LoadAsync` 加载 `arena/battle-record-text`。`BattleRecordsBinder` 注入头像/名字查询、返回、播放回调及 `canLoadArchive`。列表本人/全服各20条，上一页保存keyset游标链；切页面、关闭与账号取消释放请求、克隆行、回调与弹板。结果读取权威最终贡献，客户端不估算伤害或击杀。

播放回调先取得详情和全部分页磁带，再用 `BattleReplayData.Parse(detailJson,tapeJson,loadedArchiveId)` 校验完整性：签名发布32位身份、catalog/content哈希、记录/初态/每帧规则版本、连续事件、完整终态。网络单页16Mi字符、全磁带64Mi字符/10001帧双重边界，超过限制明确拒绝而不截断假装成功。`BattleOnlineLaunch.LoadReplayAsync` 显式接收已匹配的 `IAssetService` 和 `ISceneAssetService`，以同一BattleScene、角色骨骼、动作音频和事件队列消费原update。加载到的catalog再做SHA256校验；规则使用记录版本，不调用今日算法重新结算。不同历史版本必须由调用方加载对应签名资源服务，不能以仅字符串伪装已归档；现版之外资源提供器尚待协调者接入并实际验收。

Replay模式 `CanSubmit=false`、不轮询/ready、不发送command或结算、不发奖励。仅本地事件磁带推动状态；初态之后的开场NPC事件也顺序播放。每一录制操作的 `decisionMilliseconds` 在前次动作和入场表现完成后开始等待。默认×1；暂停保留剩余等待并冻结现有角色/音频，×2/×4按钮明确标「等待」，只加快人工等待而不修改Unity全局时钟或战斗规则。退出沿同一场景所有权释放，导航层须记住这是只读回放并返回记录页，而非重复调用真实关卡结算。

## 客户端当前验证边界

- 协调者先运行 `ReplayEntryTests`，两项实际失败于缺失普通预制，证据 `ReplayUiRed.xml/.log`；生成后的绿测和普通页面截图尚待Unity实际执行。
- 纯C#源码链接检查真实先红10/14，四个失败分别为错误内容hash、帧规则、初态规则、空catalog hash被接受，修复后 **14/14**。证据 `ClientPureRed.log`、`ClientPureGreen.log`；链接工程仅验证纯数据/等待逻辑，不能代替完整Unity编译或声音观看。
- 跟踪用例 `Assets/Game/Tests/EditMode/ReplayTapeTests.cs` 覆盖上述坏磁带、保存版本、暂停、显式等待快进与释放。最终Unity运行回执、两种真实玩家模式的列表/回放/结果、原片与修改前后截图、视听、历史资源、生产迁移、签名包，仍须协调者逐项核验；当前未声称完成或分发。

## 专用历史资源包补充

归档方案已按[ADR](../Architecture/Adr/BattleReplay.md)改为额外ReplayArchive包，弃用运行时元文件改名。`ReplayArchiveBuild.cs` 经公开Yoo构建API临时启用唯一内部bundle命名，只选battle集合、依赖、shader变体和代码manifest数据，不执行旧DLL；HotUpdateBuilder的完成收据新增replayPackageDirectory，签名工具使用第二份ReplaySources冻结索引审计后合并入同一发布。`PackageUnity.ps1` 还生成真正纳入签名的ReplayIdentity。ReleaseSmoke先实际失败于缺identity，后修复旧脚本路径并完整退出0；专用包合并的完整回执为ArchiveSignGreen.log，不把dummy bundle签名夹具当原生加载。

`ReplayArchiveTests` 的14项真实文件/RSA测试通过（ArchiveRaceGreen.trx/.log）；其中12/14的实际红测暴露已验签对象后来被另一个合法清单/未签身份文件替换的两种竞态，修复是在ContentRelease内部冻结manifestHash，再对identity/version/复制绑定该指纹。原全部内容和代码更新回归实际通过（ContentRegression.log）。这些测试不使用主数据库。

Bootstrap装配接口：`ReplayArchiveCheck.ReadHint(release.DirectoryPath/ReplayIdentity.json)` 只是查找hint，随后必须 `ReadVerified(release,id,baseline,token)`；CurrentPresentation使用后者的ArchiveId。`ReplayArchives(currentAssets,identity,storePath,baseline,pinnedRsaPublicParameters,cacheRoot,protocolVersion,schemaVersion,trustedManifestSource)` 实现Core的IReplayArchives。CanOpen表示当前版本、有本地hint，或已配置pin源且ID格式合法；最后一种不承诺服务器存在档案，Open始终执行完整验证，404/不兼容明确失败且可由用户重试。租约提供Assets/Scenes/ArchiveId/CloseAsync；回放卸场景后await CloseAsync。历史缓存由调用方指定D盘受控位置，不自动轮询或切换全局当前版本。

`ReplayYooTests.ArchiveManifestAndAssetsReleaseWithoutDestroyingCurrentOwner` 需要同时设置ASTRAL_REPLAY_TEST_PACKAGE为真实Foundation root、ASTRAL_REPLAY_TEST_ARCHIVE为专用ReplayArchive root；实际加载TextAsset、历史BattleScene、卸载、独立Close，再读当前TextAsset。不提供这两个输入时明确跳过，不能算通过。最终应使用两次同母包不同签名发行验证。编辑器普通入口、UI截图、Player和真实音画仍由协调者执行。

停止回归已经由协调者取得真实Unity红测：`ClientReview/LifecycleRed.xml/.log` 中，global owner销毁后旧子包Close两秒仍未完成。产品改为明确父owner、DestroyAsync.Completed和父RuntimeStopped纯托管TCS，不阻塞Unity主线程，也不再Yield等待已被销毁的操作。正常关闭先卸场景/释放绑定再await子Close；应用整体销毁同步卸Yoo后完成RuntimeStopped，缓存IO后续用ConfigureAwait(false)，Editor强停不依赖下一播放帧。取消等待初始化时，子包仍等其原Initialize结束再Destroy，避免留在Processing状态。对应两个无需离线大包的PlayMode回归已写；协调者集中绿色仍待回执，不把源码改完写成已通过。

远端按需获取已补 `Shared/Updates/ReplayArchiveFetch.cs`，仅从启动pin源authority推导固定archives路径；HTTPS/开发回环、禁redirect、30分钟操作取消、20秒HTTP、独立ID安装与进程锁、候选验证后原子提交、坏缓存隔离均在代码中。`ArchiveFetchTests` 先为缺API编译失败（FetchRed.log），实现后真实回环HTTP/RSA **11/11**（FetchGreen.trx/.log），覆盖404、redirect不跟随、恶意ID零请求、签名/哈希/身份/母包错误不提交、取消后重试、缓存无网络和主pointer保持。小文件夹具不冒称5GB档案/原生回放已通过。LocalPlay ArchiveFeed/helper与严格R60进程身份由另一执行者接入，最终不同签名发行的真实下载、渲染和视听仍由协调者验收。

## 签名表现版本准入（2026-12-02）

真实玩家开战新增固定请求头 `X-Astral-Presentation`，只能由启动层已经验证 ReplayIdentity 的 CurrentPresentation 注入。服务端以部署配置 BattleReplay:PresentationArchiveId 的实际32位小写构建ID为准：未配置返回503/battle_presentation_unavailable，客户端缺失/旧ID返回409/battle_presentation_changed。查看本人/全服历史、详情和磁带不要求与当前ID一致；历史资源仍按记录自身冻结身份验证。禁止把Yoo字符串foundation-N、邀请内ID或任意目录名当作本机签名身份。

房间创建就在同一事务的 arena_room_draft.state 写 PresentationArchiveId 占位；真正开始选禁时保持顶层字段并保存原ArenaDraft结构，不新增列、不改037或038历史校验。加入房间、选禁设置/ready/start/preview/action/read以及真实battle read/ready/command均在请求头校验后、房间锁内再比较冻结身份，比较早于超时自动推进和幂等早返回。A部署的房间在B部署上必须重开，不能写成B。Leave不受此门槛阻拦。爬塔重复挑战、战斗读取和提交先核 battle_record.metadata 内冻结身份，再恢复或执行；旧版本拒绝先于扣旗。新记录元数据使用房间实际冻结身份。

客户端组合签名：ArenaApi(endpoint,token,account,transport,presentation)；BattleOnlineLaunch.LoadAsync最终可选参数CurrentPresentation，LoadTowerAsync同样最终可选参数；ArenaDraftBinder从api.Presentation透传。HTTP身份加在每条request上，替换http transport也不会丢失。实时战斗遇到身份变更/未配置终止推进；回放不发这些真实战斗请求。稳定中文拒绝文案见ArenaZhHans。

真实隔离MySQL的准入运行先红（AdmissionSqlRed：1通过、2失败），锁内冻结后两模式回归26/26（AdmissionRegression.trx/.log）；完整.NET及真实SQL回归761/761、0跳过（FullAdmission.trx/.log）。数据库仍为Database.json记录的独立battle_record库，未访问主库。客户端AdmissionClientVerified链接实际ArenaApi、BattleOnlineSession、Core和纯共享战斗源码，7/7；Unity序列化/时钟采用桩，不能代替Unity。只读Git HEAD缺identity构造的编译失败在AdmissionClientPrior.log；复制源码仅去发头语句的负向控制实际3通过/4失败在AdmissionClientNegative.log。此负向控制发生在实现后，不能写成先前保存的原版运行红。SourceProof.json保存两类来源hash。Unity三项PresentationTests与最终组合流程由协调者执行。

归档证明夹具另作自审修正：此前active-release.state哨兵不能证明真实主激活指针，已改为ContentStorage实际读取的active-release；重定向陷阱改成不同端口，确保跨源零请求。修正后ReplayArchiveTests+ArchiveFetchTests实际25/25（ArchiveProofVerified.trx/.log），不继续用旧哨兵论证。签名工具夹具、服务端SQL、纯客户端和原生Yoo/Player截图分别列证，未运行原生大包不标完成。

## 最终签名Player验收入口准备

`StartupNavigation.ReplayCheck.cs` 是仅开发Windows图形Player、显式 `-astral-replay-check` 才开启的验收partial；正式交付代码默认不运行。它不创建战斗、不改mode/ID/tape，不启动或迁移服务。私有fixture须提供同一真实ReplayQA账号的bearer/playerId/playerName、实际已完成arenaId/towerId、各自冻结arenaArchive/towerArchive。Arena磁带必须至少有一段真实decisionMilliseconds>=1000用于原生计时，缺失就要求另打一场，不修改旧记录。归档字段由服务端GET结果严格核实，currentArchive来自启动签名内容。

协调层最小hook：LoadHomeAsync在构造ArenaApi前、仅ReplayCheckRequested且loopback时使用ReadReplayCheckAccount；FoundationEntry将ReplayCheckRequested纳入导航条件，并在导航就绪后调用StartReplayCheck。入口使用目录实际records按钮、真实行Result和detailReplay、真实ReplayBar暂停/等待×2/×4/退出；每种模式播放完整磁带、比对完整原生最终Snapshot、再通过行Replay重开和退出。截图覆盖列表入口、结果、原生播放、Arena暂停及等待倍率、完成、返回和重开。时钟证据记录暂停1.1秒未变、恢复×1的墙钟和实际消耗等待。角色网格、技能语音/技能音/命中音计数随证据保存；计数不能代替实际试听。

只读强制边界由 `Tools/LocalPlay/ReplayCheck.py` 提供：它只连接显式7850–7899的隔离loopback游戏服务，拒绝主7728，不创建数据库/服务。在启动自动签到结束并保存钱包/源磁带基线后，Player写ReadOnlyArmed.flag；relay随后允许GET/HEAD，任何写方法都计数并409阻挡，绝不发给上游。日志不记录Bearer、body或query。Player结束后Network.json必须writes=0，且钱包、两份原结果及磁带SHA不变，才能生成Acceptance.json；图片文件SHA不替代人眼核验。relay自身先因缺实现失败（RelayRed.log），补完后7项真实回环HTTP/隐私/写阻断/边界测试通过（RelayGreen.log）。这些测试不运行Unity，不代表最终包验收通过。

执行示例（仅协调者在最终R60签名包和真实新对局就绪后运行，下面路径为占位）：

```powershell
& .tools/character-assets/Scripts/python.exe -I Tools/LocalPlay/ReplayCheck.py `
  --upstream http://127.0.0.1:7855 --relay-port 7869 `
  --fixture .artifacts/battle-record-review/private/FinalFixture.json `
  --isolation-receipt .artifacts/battle-record-review/FinalIsolation.json `
  --player <最终签名Player>/AstralOath.exe `
  --output D:/UnityProjects/AstralOath/.artifacts/battle-record-review/FinalPlayer
```

fixture为私密输入，禁止提交、写进日志或复制到公开报告；runner仅经新Player进程环境传入，客户端读取后移除变量。已有签名内容源/pin等环境由当前正式工具设置继承，不绕更新或签名校验。runner自动设置ASTRAL_FOUNDATION_URL为只读relay并设置2464×1200画面；可重复--player-arg透传所需正常图形启动参数，禁止-nographics。输出目录必须是新建D盘artifacts子目录；复验换目录，不能覆盖旧证据。脚本成功后仍须逐张打开PNG、实际试听/观看原生音画，与原版/修改前对应状态比较，不能只据退出0验收。当前此harness仅准备就绪，最终原生执行、SQL前后精确审计/奖励计数、签名分发仍待协调者。

验收入口进一步采用EventSystem实际Raycast与IPointerClickHandler，按钮中心被遮挡、禁用或在可点击区域外会失败；不会直接Invoke绕过穿透/遮挡。记录行通过真实ScrollRect滚到可见区域。完整回放结尾若普通结果层遮住回放条，使用实际结果确认键退出；重新打开后再测回放条退出。该入口也等待Replay所有权转移完成，避免加载中假测退出。partial文件随StartupNavigation绑定类型保留精确分部名，属于已有类型身份的命名例外。

### 原生harness安全与历史分支补强

独审指出7852才是本机现有主试玩端口，早先仅拒7728错误；不能靠ReplayQA名字证明隔离。补充实际反例先红（RelayMainRed：strict/non-strict均未拒7852），修后8/8（RelayMainGreen）；Python所有模式及Player均明确拒7852，relay也不能占该口或与上游同端口。最终仅用协调者准备的新QA7855独立库。

runner现在必须带--isolation-receipt。Root在真正创建独立库并启动进程后生成私密配置对应的公开收据：kind=ReplayIsolation、gameUrl、processId、databaseName（replay_qa_或battle_record_加32位GUID）、isolatedDatabase=true、startupConfigFile（保留实际启动私密配置原文件）、startupConfigSha256。runner不打印/解析配置凭据，只验原文件hash，再用Get-NetTCPConnection验证该loopback端口实际唯一PID、只绑定127.0.0.1/::1；前后都核验。收据必须由可信Root launcher按真实启动输入生成，不能手填假DB名。这是本机启动来源+实际监听/文件一致性，不能声称从HTTP或PID反推出服务内部数据库连接。缺收据、主DB名、PID/配置/端口变化均拒绝；纯validator先缺API失败后实际9项HTTP/反例测试通过（RelayIdentityGreen）。未操作任何主服务或主库。

最终harness不提供偷换结论的CurrentOnly通过：fixture新增currentArchive须等于Player实际验签CurrentPresentation；两种真实record至少一条冻结archive不同，两个都当前则在runner/Player均拒绝（RelayHistoryRed→RelayHistoryGreen，9项通过）。历史播放后实际核replayLease.ArchiveId、Assets/Scenes与current不是同引用、真实Yoo packageId=ReplayArchive，才写historicalArchiveExercised。runner将ASTRAL_REPLAY_CACHE固定到新输出目录/ReplayCache；Player再反查实际provider缓存路径且要求最初不存在，记录cacheWasFresh。remoteArchiveCached单独报告是否实际产生按ID下载缓存；本地已有已签旧发行可能走本地hint，不能把此false的运行称为远端大包下载验证。Root须额外选择干净current内容store/真实缺历史包场景完成实际远端归档获取。完整真实原生执行仍待最终两次同母包签名发行和新对局，不得改旧ID或mode伪造历史。

补充真实监听验证：`RelayVerified.log` 为最终10/10、零跳过；第10项在Windows新建临时回环HTTP服务，以实际Get-NetTCPConnection返回的PID核对Python当前进程，未用模拟PID代替，也未读取进程命令行或私密配置。前述9项是各阶段原回执，不覆盖。Ready仅刷新本代理harness与此计划文件hash，其他所有者随后改动另由协调者冻结，不能把这份源码收据当最终Player包身份。

最后对照既有TowerBattleVerification发现它要求TowerQA前缀，回放入口原只收ReplayQA。为直接复用真实隔离Tower账号而不改记录/改名，runner和Player显式接受这两个已有前缀，仍拒普通账号；隔离依据始终是Root收据、实际7855监听和新独立DB，前缀不是证明。新实际回归RelayTowerRed（11中1错误）→RelayTowerGreen（11/11、零跳过），7852拒绝、历史分支、新缓存、只读约束保持；初次权限环境错误另存RelayTowerEnvRed。最终母包定为新baseline seed59→Hot60，源输入版本、QA启动字段、实际两模式对局、冷历史下载、两个bundle环境和harness命令汇总`.artifacts/battle-record-review/NativeRunbook.md`。若只回放两条59记录，只能写两模式历史Native分支通过；60新记录的current快路径须另打一场实际60再验，不能借当前包身份推定已播放当前记录。

### 可执行隔离 QA 准备工具

`Tools/LocalPlay/InitReplayQA.ps1` 仅供协调者显式执行：Initialize 先验证真实59/60签名发行、不同archive和同一母包身份，再从既有管理凭据派生唯一 `replay_qa_<32hex>`，替换旧连接中的数据库及凭据后才创建、迁移此新库。固定回环7855，不调用固定主库7852的试玩启动助手。Final 在停自己保存的Seed进程前核对完整publish文件集合/字节、两发行和私密启动配置，再以同一独立库及最终60身份启动新PID；Stop只停止PID、启动时间、可执行文件、精确DLL命令与监听归属均一致的自有进程。失败保留唯一库与私密日志供检查，无DROP或半成品静默续跑。State、SeedIsolation、FinalIsolation和private实际启动环境共同形成来源收据；不是通过HTTP推测数据库身份。

`MakeReplayRecords.py` 必须显式指定同一publish、SeedRelease、FinalRelease和QA输出，并复核实际监听PID、配置SHA、完整publish集合及真实连接数据库。Seed阶段通过普通会话/房间/选禁/编队/ready/command API完成模拟战，双方第一次合法行动前各实际等待约1.15秒；竞技场用账号真实持有的初始英雄正常挑战第一关。所有指令经服务端合法性校验，不本地模拟、不直接写SQL、不补造胜负或时刻。它只把真实已完成记录、完整连续磁带和最终快照一致的GET结果写入private，再生成原生harness输入。若真实对局在预算内不能完成，保留开始标记并明确失败，不能删标记掩盖半场或改tape。Current阶段在同库真实再打60记录，以60模拟战加59爬塔组成第二次输入，单独覆盖当前快路径与历史提供器。

造记录工具最终的真实临时HTTP/反例夹具为9/9，见ProvisionFinal5.log；此前6/6回执ProvisionFinal.log保留。双方都须各有>=1000ms、含command且非serverTimeout的真实落库帧，不能由另一方的等待代替；Make接受与Init相同的两个受控D盘输出子根。回读验证完成后通过正常API guest→host离开自己的已完成房间，再GET复核记录及整份磁带不变，避免Current阶段依赖60秒成员租约偶然过期；未完成/失败仍保留房间及Started标记。对应新真红见ProvisionWaitPathRed、ProvisionAcceptedRed、ProvisionLeaveRed、ProvisionLeaveProofRed；主库连接及完整publish冻结的旧真红ProvisionDbGuardRed、ProvisionPublishRed均保留。初始化工具最终15/15纯夹具见InitFinal.log，实际启动及version就绪探测均为本轮App 0.2.0（InitVersionRed先失败），不能混淆seed59/Hot60内容版本；确切源码SHA分别见InitReady.json、ProvisionReady.json。这些只测试临时HTTP、函数、文件、ACL及进程归属验证，不运行真实签名发行、MySQL、迁移或游戏服务。最终执行命令、私有文件边界和未执行项见NativeRunbook。必须等最终签名构建后由协调者运行并逐张核PNG、实际观看/试听；脚本通过和源码收据不等于最终Player或分发通过。
真实seed59的ReplayArchive单bundle约1.949GB暴露旧本机Feed的256MiB/read_bytes限制，由另一所有者修成8GiB上限、128KiB同handle完整验证/分块发送。本代理对后续源码只读独审未发现指定stream/Range/HEAD边界的新增P1/P2，具体源码指纹和范围见StreamFeedAudit；没有用独审代替该执行者的大sparse/loopback测试或Root真实包测量。Init的Release.Verify本来就是流式Get-FileHash，Make仅读小metadata与backend publish，不会读整Yoo大bundle。Shared响应头20秒、成功块重置的60秒body空闲和30分钟归档操作总限分别存在，不能把完整大包写成仅20秒下载时限。最终Native冷下载尚待执行。
原生runner参数合同补充：已建Debug母包的FoundationBootstrap只由既有`-astral-arena-battle-smoke`关闭交互EntryFlow，单独`-astral-replay-check`会停在新增轻触开始页。源码实际核对确认该Arena标记不属于startup/echo自动Quit路径，热更FoundationEntry又优先verifyReplay分支，所以runner默认同时带两标记，只进只读回放验收，不运行Arena smoke。没有新AOT开关或重建母包。实际runner.main的参数捕获先红(RelayEntryRed)后绿(RelayEntryGreen)，完整回归见RelayEntryAll；参数夹具不启动Player或游戏服务，也不伪造Native Acceptance。真正成功的Acceptance新增entryMode明确记录既有Dev旁路、普通登录/轻触未验证；普通下载、登录和轻触必须另用无QA flags启动的Native单独验收。

2026-12-02紧急只读核验已完成seed59 db79母包的Identity裁剪，而非从Main源码猜测。Main与Mirror的link.xml显式preserve差异由协调者另行处理；本代理没有改源码、mirror或母包。实际seed `stripped-aot/AstralOath.Shared.dll` SHA ecf2095e36ccd1fcdace282b6b3e601abf2c5e8def1c089dccc3f64d74d280b9、78336字节，与该母包baseline.complete的strippedAssemblies行相同。Mono.Cecil直接检查嵌套ReplayArchiveCheck/Identity：七个属性和14个有IL正文的get/set均在，七DataMember的IsRequired=true及类DataContract属性均在。母包自身BackUp文件夹中的Shared.cpp七setter有完整函数体，Shared_CodeGen.c全部列入methodPointers；不只看可变Bee缓存或声明。只读可复验脚本CheckSeedIdentity.ps1及SeedIdentity.json记录DLL、原生备份cpp、CodeGen和baseline收据SHA，实际脚本exit0。因此已排除“七setter因漏link.xml被strip”的前提，无需仅因此重建该母包；这份元数据/生成代码证据不等于最终Native历史冷档案反序列及资源加载实测，后者仍由协调者运行。

回放时钟也作只读复核：服务端DecisionElapsed取当次行动方自己的首次ready，未ready则使用演出fallback边界；TotalElapsed另从turn CreatedAt计入演出。双方ready用于公共超时deadline，不可误写为所有正常decision都从双方ready开始。客户端仅消费decisionMilliseconds，演出/入场未ready时不递减，不把total再相加，未发现重复计入整段演出的新增问题。没有修改规则、磁带或计时实现。
