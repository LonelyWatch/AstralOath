# R60 本地新母包

母包根目录只分类并排除 Unity 明确的 `AstralOath_BurstDebugInformation_DoNotShip` 调试输出，保留其原文件在构建树中但不装入试玩包；未知根成员继续拒绝，不能删除文件来掩盖分类错误。新构建前的已撤回候选空间清理保留源码、清单和小文件SHA证据，不影响当前R59；详见[当前实施与清理回执](../../Docs/Delivery/EntryUiReview.md)。

R60 使用 app0.2.0 新母包、独立 baseline 缓存和 content60 签名内容。本轮历史回放证明采用新 `player-v59-<id>` Minimal 母包，再以同一个 baseline 构建真实 `hot-v60-<id>`；种子59不是正在分发的 app0.1.28 R59。应用版本0.2.0、内容序号60和schema38是三个独立字段；本轮仅应用版本升段，不改种子59→当前60及新baseline要求，Host的MinimumAppVersion固定来自新pin.appVersion。Switch用System.Version比较实际旧0.1.28与新0.2.0，不能用字符串比较或改写旧包版本绕过升级条件。当前工具支持明确的源 R59/schema37 → R60/schema38 演练迁移，038BattleReplay.sql 仅新增 battle_record、battle_replay_step；原37份迁移不改。PackTrialR60 接受这组明确的母包/当前内容，或保留单 `player-v60` 路径；两路都要求当前60签名 release、干净后端 publish 和真实旧 DLL 兼容证明，不修改历史母包。实际包身份和服务交付状态见 [R60交付记录](../../Docs/Delivery/R60UiFollowup.md)，不能用本文或夹具代替实际分发验收。

## 准备与检查

使用 Tools/ProjectEnvironment.ps1 初始化本机工具。Prepare 必须显式给 Repository、BuildRoot、SignedRelease、BackendPublish、BaselineId；分离构建时额外给 ContentBuildRoot。BuildRoot 是原始完成的 player-v59 母包目录，ContentBuildRoot 是原始完成的 hot-v60 目录；省略后者仅允许实际单 player-v60。OldCompatibilityProof 默认为 .artifacts/hero-ui-followup/R60SchemaReview/OldCompatibility.json，可显式传入同格式真实证明。TrialRoot 默认 .artifacts/windows-r60。既有目标不覆盖；旧 format2/3 未分发候选由协调者留证后重新 Prepare，不能修改 pin 假装升级。Archive/Verify 仍需相同两构建参数，不允许改目录名、ID或内容版本拼包。

新 trial-identity.json 固定 formatVersion4，另存 motherBuildId、motherContentVersion 和 separateContentBuild。client 运行文件、player-baseline 和可信公钥来自真实母包；签名 Foundation/ReplayArchive、ReplayIdentity 和代码快照来自当前60。local/proofs/mother 保留母包 package.complete/baseline.complete 原字节，local/proofs/current 保留当前 package.complete/code-manifest 原字节，并纳入全包文件摘要。母包初始 metadata 必须被当前 metadata 全部包含；当前允许增加 metadata，但每项名称/长度/SHA必须等于该母包完整 strippedAssemblies 对应项，并实核原 stripped-aot 目录集合和字节，不能取现 Editor 的另一次 strip。两份回执、代码入口、baseline、平台和 x64 必须一致。

format4 继续冻结 sourceSchemaVersion37、schemaVersion38、原73张业务表名、38条迁移文件身份及归一化 SQL SHA256、实际旧 R59 DLL 证明，并封存全包/依赖 SHA。来源名通过命名桥接还原；SQL 的原内部身份和校验值保持。新后端三个 DLL 的程序集名、SHA、签名资源与母包闭包均验证。DetachedHostLauncher.cs 仍在 cold 启动依赖锁中。私有 CutoverState format3、ServiceState format2 是不同合同，本次不随 trial pin 变化。

```powershell
# 两目录必须取各次 ASTRAL_BUILD_OK；seed 另有 ASTRAL_PLAYER_BASELINE。
& .tools/powershell/pwsh.exe -NoProfile -File Tools/LocalPlay/PackTrialR60.ps1 -Action Prepare `
  -Repository D:/UnityProjects/AstralOath -BuildRoot $actualPlayer59 -ContentBuildRoot $actualHot60 `
  -BaselineId $actualBaselineId -SignedRelease $actualSignedHot60 -BackendPublish $newCleanPublish
```

先签入种子59并在隔离QA账号正常完成两模式记录，再以相同母包构建 Hot60；不得改用另一个全量母包或将同版60不同ID冒充历史版本。HotWindows 的 ContentVersion 必须大于该母包归档 contentVersion，所以不能以 mother60→Hot60 代替本链。Hot 构建不传 Minimal/下载端点/公钥参数，它们属于母包构建；复用原公钥和 stripped AOT。图形同母包双包加载与最终 Player 只读历史回放仍须另行实测。

StartTrialR60 的 ValidateOnly 只验证包/母包/签名/旧 DLL 证明，不访问服务；VerifyOnly 额外验证真实进程、配置回执、7852 readiness/准入、5392签名字节及38条 journal。ServicesOnly/正常启动只接受已到38的主库，绝不隐式 migrate。正常启动 env 的 BattleReplay__PresentationArchiveId 来自实际 pin.buildId（32位小写hex）；HostConfig.json 固定 formatVersion1，只存非敏感设置、SHA与实际 Host PID/start ticks/exe/命令/启动DLL SHA，不写连接串。ServiceState.json 升为 formatVersion2，绑定 schema38 和该配置 SHA。readiness/version 接口未返回回放配置，故验证口径是精确进程身份和其启动配置回执，不冒称接口直接返回了档案ID。

## 切换顺序

切换前正常关闭全部客户端、退出 Editor Play，读取当前 .artifacts/windows-r52/local/Start-R52IsolatedTrial.ps1 的 SHA。SwitchTrialR60 的 Preflight、Activate、Rollback 都必须传 Repository 和 ExpectedEntryHash；后者是原 R59 外部转发入口的已观察 SHA，不是目标入口 SHA。外部历史文件名保持，不能改写旧母包文件。

Preflight 只读核验新包、真实旧 R59 兼容证明、完整 R59 文件、原入口 SHA、7852/5392 的 R59 进程/内容、源37条 journal 与冻结的原 SQL 校验值。不同源、未知 journal 或未闭客户端立即拒绝，不备份、不迁移、不换入口。

Activate 在互斥锁内执行：

1. 封存双入口，建立私有 formatVersion3 CutoverState，停止准确归属 R59 的 Host，读取含签到与 quick 等全部列的原73表摘要，并严格匹配冻结的完整表名集合。
2. 用既有已审 helper 完整备份源37，DPAPI CurrentUser 加密并核验解密 SHA；私有 BackupState.json 固定 formatVersion1，封存源37 journal、原73表名、加密文件名和明文摘要。不能把备份当自动主库恢复分支。
3. 恢复唯一新建 scratch；先比对原37 journal 和73表，再以新 DLL migrate38。精确核验完整38 journal、原73表全部行/列摘要不变、新两表存在且为空。随后在同份恢复副库实际执行准确旧 R59 DLL migrator，要求38 journal和75表再次完全不变。
4. 再核主库仍为原37且73表摘要不变；先持久化 mainMigrateInvoked=true，再且仅再执行一次新 DLL 的主库 migrate38。核验原73表不变、两表为空和完整38 journal。每阶段写入私有状态；失败证据不覆盖为“未迁移”。
5. 停准确旧 feed，启动新 Host/feed，复核同一数据/空表/journal条件；最后才替换原 R52 外部入口并保存实际进程身份，发布 active 状态。客户端仍须退出后重新打开新母包，旧 baseline 缓存不改。

完整摘要按 information_schema 的每一列构造二进制 HEX/JSON 行 SHA，再在客户端按固定64字符哈希排序汇总；不使用旧 Get-R53Progress 会忽略 quick 的投影，也不忽略签到或新表。每表有100万行明确上界，超过即阻断；不会使用截断的 GROUP_CONCAT 摘要。MySQL 只返回固定长度行哈希，避免大型回放 JSON 的服务器排序耗尽 sort memory。

## 失败与回退

Activate 任一步失败都保留原异常和恢复异常，尽力精确停止本次 target，恢复 R59 服务及原入口；状态标 failedSourceRestored 或 failedRecovery 并保留失败 phase。即使新 DDL 已执行，也不 DROP 新表、不删 journal、不从37备份回档玩家数据。失败后不能盲目重跑 Activate；保留主库实际37/部分38/38和状态证据，由协调者审查。

Rollback 接受 active 的私有 format3 状态；不要求损坏目标包或两服务必须健在。按记录的 PID/start ticks/exe/命令/launch hash 识别残存/冷重启进程；陌生端口、重用PID、配置回执不符时，在停止任何服务前拒绝。停止 Host 后冻结当前75表（允许回放已增长）、完整38 journal，恢复 R59服务和双入口，再核75表和38 journal完全不变。不会要求正常运行后的回放表为空。旧 R59 对38的兼容有独立真实 DLL migrate/noop 与正常业务查询证明；回退仍不能当作任何未知未来 schema 的兼容承诺。

Rollback 的旧服务/入口/状态恢复失败时，对称恢复 R60 服务和入口，并保留原/恢复错误；坏目标无法重新启动时明确失败，不吞异常。私有恢复目录禁止继承 ACL，所有输入/输出沿祖先拒绝 reparse/junction，包相对路径继续拒绝 traversal、绝对路径、ADS、空段、首尾空格、尾点和 Windows设备别名。Unity 内置文件 AstralOath_Data/Resources/unity default resources 的内部 ASCII 空格（包括连续空格）原样保留。

## 验收证据与未执行项

真实旧后端 SHA 9f97ab3f1d0e789c4e28c9a6efc26ed2255ed16998c3e6666e99d9bf194c4c69 已在授权的 battle_record_0160759d0c334b0582649b7ed8e814c5 副库验证：旧 DLL 自带37份迁移，实际 migrate/noop 和 EchoStore.CheckAsync 查询成功，包含 journal 的76表摘要/38条日志前后相同。证据为 .artifacts/hero-ui-followup/R60SchemaReview/OldCompatibility.json/.log。探针曾因 MySQL 对大型投影排序耗尽 sort memory 失败，保留 OldCompatSortFailure.log；改为客户端固定哈希排序后通过，没有改变 MySQL 设置。该证明没有接触主库或启动服务。

R60Failures 在项目 .artifacts 内执行实际脚本控制流和文件/junction行为，以明确替身阻止真实服务、进程、网络、ACL与数据库操作。原30项保持，新增 journal/checksum、完整列和表集、旧DLL证明、archiveID/配置、preflight只读、备份格式、scratch失败、主库唯一迁移、数据漂移阻断、非空回放回退等回归。真实红/绿及准确源 SHA 见 R60SchemaReview/SchemaRed.json、SchemaFlowRed.json、TableSetRed.json、BackupReceiptRed.json 与 Final.json。运行命令：

```powershell
. Tools/ProjectEnvironment.ps1
& .tools/powershell/pwsh.exe -NoProfile -File Tools/LocalPlay/R60Failures.ps1 -Receipt .artifacts/hero-ui-followup/R60SchemaReview/Final.json
```

本轮工具作者未执行真实 Unity 新包的 Prepare、真实备份恢复、主库 migrate38、服务接管、入口切换或新包下载登录；这些由协调者按实际新包继续验收。夹具与既有副库证明不能代替这些实测。UI截图/音效/特效对照对本工具改动不适用，使用行为/数据/异常与字节身份验收；客户端画面另在交付报告验收。

母包/内容分离回归先取得 BuildSourcesRed.json：原59通过、新17失败；实现后 BuildSourcesFirstGreen.json 为76/76。随后补两路实际 Pack Prepare→Verify 的 artifact 隔离夹具，使用真实脚本、真实RSA签名及现有三DLL程序集身份，运行文件/资源是明确的内存和文件夹具。BuildSourcesPackGreen2.json 为78/78，无跳过；前次两个失败是夹具数组拼接错误生成非法签入路径，BuildSourcesPackGreen.json 原回执保留，不冒称产品回归。夹具未启动进程、服务或SQL，不能代替真实 Unity 包的 Prepare。每份回执保存本次脚本 SHA；最终采用源码变化须重新执行。该次 format4 不兼容旧未分发测试候选是明确取舍，不保留虚假的旧证明转换分支。

用户随后将本轮候选应用版本升为0.2.0；之前0.1.29的工具回执保留为历史，不回写原失败/绿态。先仅更新夹具的新候选，R60VersionReview/VersionRed.json 实际78项37过41失败，错误明确来自旧Host/母包合同仍要求0.1.29。Core/Pack/Switch目标合同、Start提示与最终命令稿统一0.2.0后，VersionGreen.json 实际78/78。Host准入明确断言0.2.0，并拒绝0.1.28；母包错误app负例仍用0.1.28，原R59源版本和动态System.Version升级比较保留。六个PS文件Parser无误，最终命令稿只读Plan与真实夹具Inspect通过；R60VersionReview/Ready.json保存当前准确SHA。未运行真实包Prepare、服务、数据库或Unity，之前失败未完成的seed也不能当新0.2.0母包复用。

历史首次 Prepare 的 Unity空格路径失败独立保留在 .artifacts/hero-ui-followup/PackSpaceFailure.log；修复的 SpacePathTrueRed/ControlRed/FinalGreen 原始回执不重写。

## 受信任历史资源只读feed

5392改用本包local/ArchiveFeed.py，保留当前 `/manifest.json`、`/manifest.sig` 与签入payload路径；历史固定 `/archives/<32位小写hex>/manifest.json`、`manifest.sig`、`ReplayIdentity.json`、`yooasset/...`。不会按战斗记录接受服务器地址，不redirect、不退回当前包、不开目录列表或写接口。只绑定127.0.0.1。Root实际执行前须重新Prepare，不能使用早期不含独立ReplayArchive/FeedTrust的未分发候选。

本包local/FeedTrust.json仅有从真实母包内置配置导出的公开modulus/exponent；它与ArchiveFeed.py均进入全包files哈希，并独立写feedScriptSha256/feedTrustSha256。Validate重核它与母包内置公钥一致。Feed的launchHash绑定当前manifest、脚本、公钥三个SHA，命令精确绑定脚本路径、当前签名根、`.artifacts/releases`与公钥文件；`isolated-feed.json`保存PID/start ticks/exe/命令/launchHash，日常在线校验与停止不借用旧匿名http.server归属判断。坏目标回退仍使用私有activation/service receipt，不重新读取已损坏的目标字节。

启动参数：`python -I <trial>/local/ArchiveFeed.py --bind 127.0.0.1 --port 5392 --current-root <trial>/release --archive-root <repo>/.artifacts/releases --trust <trial>/local/FeedTrust.json`。参数引用和带空格路径已进入实际fixture。没有修改历史R59的静态feed命令或通用LocalUpgradeProcess；新R60识别在TrialCore内单独完成。

历史根只映射已签的纯id目录，或签名工具实际产出的 `(player|hot)-v<正整数>-<id>`；同id有多个匹配时拒绝。签入的ReplayIdentity必须绑定请求id、packageVersion与ReplayArchive contract1；源文件的RSA SHA256/PKCS1签名每请求核验，payload上限与Shared.ContentStorage/ReplayArchiveCopy对齐为8GiB，manifest仍限1MiB、公钥8KiB、ReplayIdentity4KiB。回应前用128KiB块完整核size/SHA，验证和发送共用同一打开句柄，不把整个bundle或Range切片装入内存；GET、HEAD与Range均先完整验证。解析原始请求target，拒绝percent编码/双重编码、双斜杠、query/fragment、反斜杠、ADS、空段、尾点/空格和Windows设备别名；配置根、目录、文件及祖先拒绝reparse/junction，打开前后核文件身份、大小与时间戳，发送期间复核句柄变化，结束复核路径。校验后发生改写则中断响应，客户端最终SHA仍是权威。支持GET/HEAD与单Range续传，其余写方法405。请求URL、头和正文不进入日志。

Pack精确允许 `ReplayIdentity.json + yooasset/Foundation/* + yooasset/ReplayArchive/*`，仍验证内置key签名与全部payload。Foundation及ReplayArchive分别按同份package.complete的packageDirectory/replayPackageDirectory核源字节；Identity是签名时派生，不伪造不存在的BuildOutput文件，其buildId/baseline/Win64/x64/foundation60/contract1/包名逐字段核验。两包version/bytes/hash和Identity缺一即拒绝。

安全/行为证据：ArchiveFeedReview/Red.json先14个真实红（缺实现），Green.json实际18/18、无跳过，包含Windows真实junction、临时loopback HTTP/HEAD/Range和独立.NET签名跨验；测试用RSA每次随机生成，仅存在测试进程内，未读取或持久化项目私钥。验签编码按[RFC8017](https://www.rfc-editor.org/rfc/rfc8017#section-9.2)做严格完整PKCS1编码比较。R60原55保护全保留，新增进程参数、script/trust/manifest hash、Identity和feed回执失败回收后实际59/59；ProcessRed/IdentityRed/ProcessGreen保留。Root实际服务/DB/下载登录仍未由本工具作者操作。

2026-12-02真实新母包种子59的626项清单中，ReplayArchive单bundle实际1,949,158,572字节，旧Feed启动直接拒绝；不是坏签名或需要重建seed。先用合法签名256MiB+17的真实sparse夹具保存21项20过1失败，再修流式访问；最终24/24，包含完整HTTP大文件下载、HEAD、首尾Range、范围外损坏、同大小写入已哈希区域的竞态、打开身份不符、校验后改写和小元数据返回字节二次校验，原18项全部保持。真实只读种子的同一manifest与大bundle完整SHA已通过，约1.5秒；该核验未启动5392、游戏服务或DB。红绿、实际测量、准确源码SHA和剩余项见[大文件交付记录](../../Docs/Delivery/ArchiveFeed.md)。

限制：ThreadingHTTPServer每并发请求有独立128KiB流式缓冲及小元数据；每个Range/HEAD仍完整重哈希，不缓存验证结果。256MiB+17夹具逐请求tracemalloc测得Feed与流式测试客户端合计Python分配峰1,083,221字节，真实seed单次验证峰1,079,135字节；这些值不是进程RSS，不含原生分配或OS文件缓存，并发峰值未测。当前控制在loopback受控本地feed，客户端仍独立执行签名/同母包/hash验证；服务端核验不能替代客户端。旧ArchiveFeedReview/Ready.json仅对应原256MiB实现，本轮准确源码及证据以FeedLargeMetaGreen.json和FeedLargeSeedGreen.json为准；Native实际双包加载与最终分发由协调者另验。
