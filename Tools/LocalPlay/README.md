# Windows 本机试玩入口

## 工作区联调

Windows 编辑器日常 Play 使用当前工作区的整套源码、场景、预制和 Foundation 收集配置。启动器在 `.artifacts/BattleCompat/EditorContent.json` 原子写入 `mode=workspace`、本机 `apiUrl`、`apiPid`、`apiStartUtcTicks` 与独立的 32 位小写十六进制 `presentationId`。仅接受 HTTP IPv4 回环根地址，身份必须与本机 Host 的 `BattleReplay__PresentationArchiveId` 相同。服务退出后由已登记的启动器恢复并重写进程身份。该模式的启动器版本仅标识本机联调配置，不代表签名发行版本。

更新服务端代码或内嵌表时重新发布到本机目录，更新数据库、启动器与配对。用实际账号检查登录、打开英雄与召唤。Unity 的 `LocalWorkspaceReadsCurrentHeroBindingsAndLiveStageWithoutSignedArchive` 验证当前背包预制和实时技能舞台。开发身份只用于同一套开发服务的对局，不提供历史签名回放。不要在工作区配对中混填签名资源字段。需要发行验收时，另选成套的签名配置。

## 本机入口的阶段与检查范围

启动脚本在慢检查之前立即输出阶段信息；正常创建客户端时将其输出写入独立日志，不使终端等待Unity退出。CMD保留真实失败退出码，错误提示的等待须有上限。

版本化starter的普通启动保留实际执行物、签名元数据、所有清单结构／路径、ReplayIdentity的signed-entry SHA和母包／进程／数据库身份检查；资源数据沿Feed的同句柄完整SHA和客户端安装／代码加载校验。普通记录明确`SignedMetadataOnDemand`／`payloadHashesVerified=false`，显式`VerifyOnly`等完整审计才为`FullPayload`／true。不得把mtime或大小相同当作可信SHA，也不能以按需资源检查跳过Host／工具／客户端的真实字节检查。

`Tools/Tests/LocalStarterTests.ps1 -StarterPath <实际版本starter> -ReportRoot <新产物目录>`用真实RSA与函数边界核对两模式；`Tests/LocalPlay/ArchiveFeedTests.py`覆盖缓存损坏数据的GET／HEAD／Range拒绝。[资源72入口修复及真实桌面边界](../../Docs/Delivery/Startup72.md)。

## 签名资源服务的请求成本

`ArchiveFeed.py` 在每个 Store 中仅保留最近一个根目录身份与实际 manifest／signature 字节对应的只读索引。首次选择或根身份、实际签名字节变化时完整预检清单；重复请求不逐项重新检查全部未请求文件。每次请求仍重新读取元数据并验证 RSA；被请求文件的父链、普通文件身份、完整 SHA 与从验证到发送的同一句柄检查保留。未请求文件在预检后缺失不阻塞元数据响应，请求该文件仍拒绝，不把索引命中等同于所有载荷仍然有效。缓存不依赖 mtime／大小建立信任，也不无限保存历史版本索引。

## Unity 与关机后的本机服务恢复

普通交互 Play 在进入场景和修改环境前，检查当前本机 API 与签名资源服务是否仍由配对进程提供。默认地址或明确的 `http://localhost:7728`／`http://127.0.0.1:7728` 可调用 `EnsureServices.ps1` 恢复已经激活的本机版本，再读取刷新后的 `EditorContent.json`；这两个主机名可借用同一配对，但显式 API 原文不会被重写。已有就绪服务不重复启动，batch、隔离测试、其他端口、远端地址或不同显式 profile 不触发恢复。

恢复入口只读取 `.artifacts/BattleCompat/ServiceStarter.json` 的五个字段：`formatVersion=1`、`starterPath`、`starterSha256`、`appVersion`、`contentVersion`。版本对应的本机 starter 由已完成激活的发布流程登记，必须是当前主工作区 `.artifacts` 下无链接的普通 `.ps1`，且完整 SHA-256 相符；不从网络获取脚本。该文件不存在时保留开发者原有的手动服务路径，不初始化数据库，也不自行选择旧版本。实际数据、加密凭据、迁移完成状态和进程归属由版本 starter 核对，普通恢复不执行迁移。

Editor 的恢复等待上限为 120 秒，失败或超时取消本次 Play；超时只结束本次 helper，不结束其可能已经启动的数据库等服务。子进程输出被消费而不写入 Unity Console，私有运维日志由 starter 保存。源码用 fake runner 验证策略，实际关机后恢复与 Player 启动须由对应版本的交付记录证明。

## R60 ArchiveFeed 大文件

只读资源Feed按现有签名合同支持每文件8GiB；manifest仍限1MiB、公开key8KiB、历史ReplayIdentity4KiB。128KiB分块完整核验SHA后，用同一打开句柄发送GET或单Range，HEAD同样先完整验证；保留RSA、签入白名单、严格URL/档案身份、NoReparse与文件变化拒绝。小元数据返回经过SHA核验的不可变字节，不重读未验证内容。

最终`ArchiveFeed.py` SHA256为`8988ca6a1181391fa5ba8728aaddf6883da041aff1395b8ce6d698de1fd92234`。24/24回归见[FeedLargeMetaGreen](../../.artifacts/battle-record-review/FeedLargeMetaGreen.json)；真实新0.2.0母包种子59的1,949,158,572字节bundle由旧Feed拒绝、修后完整SHA通过，见[SeedGreen](../../.artifacts/battle-record-review/FeedLargeSeedGreen.json)。完整256MiB+17 HTTP测试测得Python分配峰1,083,221字节，不含原生分配/OS缓存，也未测RSS与并发峰。测试未运行真实5392、游戏服、DB或Native，不证明原生回放、最终打包或分发。红绿、文件位置及限制见[交付记录](../../Docs/Delivery/ArchiveFeed.md)与[Feed使用合同](R60Trial.md#受信任历史资源只读feed)。

Root的普通冷暖启动与回放前置另有[NativeFullQA准备说明](../../.artifacts/battle-record-review/NativeFullQA.md)，本阶段仅18/18纯测试、未Run。普通title/Home、冷下载和代码60通过不等于全部音验；人工`signInSoundHeard`必须显式bool，暂缺听验如实false，NormalProof标`audioIncomplete`而不阻塞独立回放，全部声音/语音/特效仍由Root实际录音审核。子进程loopback `NO_PROXY`不是QA旁路，不修改父环境；旧NativeFeedQA及controller的SHA/pins保持。

## R59 兼容热更与服务端同步

R59 已签名归档并激活原 R52 入口，37 条迁移与 73 张表恢复比对通过。实际安装退出、重启养成、胜败及开场战败和普通暖启均已执行，110 个原生签名文件通过校验，暖启业务请求 0。[包身份、启动环境问题和回执](../../Docs/Delivery/R59UiReview.md)。

从本轮同一份源码执行 `dotnet publish Server/Host/AstralOath.Server.csproj -c Release --no-restore -o .artifacts/r59-verification/server-publish`。在干净的发布目录生成 Windows Framework-dependent Host 后，`CopyR59TrialBackend.ps1` 按 15 个分发文件逐一校验 SHA-256，并准备 `.artifacts/windows-r59/backend`。已准备好的目录可执行 `-VerifyOnly` 重查。PDB 属于本地调试文件。工具拒绝额外的配置、日志、凭据和与 R58 相同的服务端 DLL。

运行 `TesR59ReleaUpgraEA7B.ps1` 核对 037 迁移全表和未变化的玩家表摘要契约。用 `Pack-R53IsolatedTrial.ps1 -ContentVersion 59 -Action Prepare -BuildRoot <本轮热更输出>` 准备母包、R59 后端和签名资源，再用相同参数执行 `-Action Archive`。归档身份同时记录 Server、Battle 和 Shared 三个程序集的哈希。

关闭游戏后先执行 `Switch-R53ToR54.ps1 -ContentVersion 59 -Mode Preflight`，再以 `-Mode Activate` 从 R58 切换。切换前会备份、恢复演练并核对 37 条原始迁移的 SHA-256 和玩家数据摘要。原试玩入口与端口 7852/5392 继续使用；回退使用同一命令的 `-Mode Rollback`。用户完成更新并重开后执行 `Test-InstalledTrialContent.ps1 -ContentVersion 59` 校验 59/58 安装关系和签名文件。缓存可在隔离目录使用 `Test-R54RollbackCache.ps1 -ContentVersion 59` 演练。

真实战斗和养成另用 `Start-R53GameServer.ps1 -Port 7868` 启动本轮新 Host 的隔离测试服。使用 `Prepare-R54TowerQA.ps1 -ContentVersion 59` 准备专用账号，再以 `Test-R54NativeBattle.ps1 -ContentVersion 59` 分别执行胜利、失败、开场战败和 `-Growth`，按实际回执记录结果。[用户试玩说明](R59IsolatedTrial.md)

## R58 英雄养成界面热更

R58 使用 0.1.28 Windows 母包。运行 `Pack-R53IsolatedTrial.ps1 -ContentVersion 58 -Action Prepare -BuildRoot <本轮热更输出>` 时，工具从 R57 已归档 ZIP 取出游戏服务的 15 个文件，逐项核对 SHA-256。已有 R58 后端目录也会完整校验。随后用同样的构建目录和 `-Action Archive` 生成带校验文件的 ZIP。

切换前执行 `TeR58ClieOnUpgra1768.ps1`。它覆盖迁移 037 的完整校验和、玩家数据摘要、缺少旧迁移、意外新迁移和数据变化。退出游戏后，使用 `Switch-R53ToR54.ps1 -ContentVersion 58 -Mode Preflight` 检查当前 R57 入口，再用 `-Mode Activate` 更新本机 5392/7852。切换时会验证服务端和战斗程序集与 R57 相同、备份的恢复副本与原库一致，再将旧入口指向 R58。

游戏内完成更新、退出、重新打开后，`Test-InstalledTrialContent.ps1 -ContentVersion 58` 逐文件核验已安装的签名内容与 58/57 缓存谱系。原生战斗试验按 `-ContentVersion 58` 创建独立账号，并连接仍使用 R57 后端的 7867 隔离服。[试玩说明](R58IsolatedTrial.md)

### R58 养成前景原生验收

安装并冷启动 R58 后运行 `Test-R54NativeBattle.ps1 -ContentVersion 58 -Growth`，用初始拉斯实测企鹅升至 30 级、花升星以及两种灵药。每次建立新的 7867 隔离游客。输出目录内包含提交前、金光中、结果、返回页和带实际取帧时刻的 `player.log`。使用 `-CaptureDirectory` 可指定新的证据目录。

## R57 英雄养成画面与物品配置

1. 从同一次构建发布 Release 后端至 `.artifacts/windows-r57/backend`，运行 `Pack-R53IsolatedTrial.ps1 -ContentVersion 57 -Action Prepare -BuildRoot <本轮热更输出>`。用相同参数和 `-Action Archive` 校验每个归档条目并生成 ZIP 与 SHA-256。Windows x64 母包仍为 R52 的 0.1.28。
2. 运行 `TestR57ConfigUpgrade.ps1`，在独立恢复库演练 R56 的 034 至 R57 的 037。演练检查前 34 条迁移的校验和、035 至 037 的源文件校验和、配置表逐行投影和所有玩家表的摘要，并再次迁移验证幂等。新外壳配置写入 `craft` 子类和「外壳」类别标签，已自定义的同编码物品保留运营配置。
3. 保持游戏和内容服务在线，关闭游戏客户端，运行 `Switch-R53ToR54.ps1 -ContentVersion 57 -Mode Preflight`，再以 `-Mode Activate` 切换。脚本停写、制作并解密校验 DPAPI 备份、恢复演练并核对库摘要，随后将 R52 至 R56 各试玩入口一起指向 R57。正常游戏和更新端口沿用 7852 与 5392。
4. 按游戏内提示退出并重开后，用 `Test-InstalledTrialContent.ps1 -ContentVersion 57` 核验 57/56 缓存谱系及全部签名文件。需要回退时，`-Mode Rollback` 会校验旧签名并恢复 R56 的服务、入口与缓存指针。已应用的默认配置和物品标签字段继续留在数据库。缓存回滚可先用 `Test-R54RollbackCache.ps1 -ContentVersion 57` 在独立目录演练。

R57 专用的竞技场原生验收服务端口为 7867，原试玩入口使用原有游戏进度。用户端启动说明见[归档内说明](R57IsolatedTrial.md)。

数据库演练从 R56 备份恢复出隔离库，逐项核对 73 张业务及配置表，记录实际迁移数、修改项保护和重复启动结果。独立缓存演练覆盖 110 个 R56 签名文件及 57 → 56 的缓存指针切换。[数据库演练回执](../../.artifacts/arena-r57/config-upgrade-rehearsal.json) · [缓存回滚回执](../../.artifacts/arena-r57/rollback-cache-rehearsal.json)

## R56 英雄养成与竞技场

R56 复用 R52 Windows x64 母包 0.1.28。先将 `Server/Host/AstralOath.Server.csproj` 以 Release 发布到 `.artifacts/windows-r56/backend`，再用 `Pack-R53IsolatedTrial.ps1 -ContentVersion 56 -Action Archive -BuildRoot <本次已完成的热更输出目录>` 组装和校验归档。启动包校验客户端、清单、签名、服务端及共享战斗程序集的 SHA-256。

`Switch-R53ToR54.ps1 -ContentVersion 56 -Mode Preflight` 检查原入口。执行 `-Mode Activate` 时会停止本机 7852 写入、加密备份，再在全新库中演练 031–034；65 张 R55 表的行数和内容摘要均须一致，新增的八张表及迁移校验和须与实机升级结果逐项相同。R52–R55 入口一并指向 R56。用户按安装提示退出后再次启动同一入口即加载新内容。`-Mode Rollback` 恢复 R55 启动器、游戏服务与客户端版本指针，保留最近玩家进度和已添加的养成表。

`TestR56GrowthUpgrade.ps1` 在单独的恢复库中重放 R55 备份并重复验证 R56 迁移。使用 `Test-R54RollbackCache.ps1 -ContentVersion 56` 在隔离目录审核回退到 R55 的 110 份签名资源、并发安装锁及回退幂等性。真实更新后运行 `Test-InstalledTrialContent.ps1 -ContentVersion 56` 核对桌面指针、归档签名和每个已安装文件的长度及 SHA-256。[真库迁移回执](../../.artifacts/arena-r56/growth-upgrade-rehearsal.json) · [缓存回退演练](../../.artifacts/arena-r56/rollback-cache-rehearsal.json)

原生战斗验收使用独立的 7866 游戏服务。运行 `Start-R53GameServer.ps1 -Port 7866`，再运行 `Prepare-R54TowerQA.ps1 -ContentVersion 56 -Outcome win`。普通战败取第 33 关，开场战败取第 32 关，分别用 `-Outcome loss -CheckOpening` 和 `-Outcome opening-loss -CheckOpening` 准备独立账号。使用 `Test-R55BattleStatistics.py --version 56` 比对逐人贡献和服务端回合事件。服务端演练与原生渲染分别验收。[五人战斗统计](../../.artifacts/arena-r56/isolated-http.json) · [普通战败演练](../../.artifacts/arena-r56/qa-loss.json) · [开场战败演练](../../.artifacts/arena-r56/qa-opening-loss.json)

准备大型构建前，`OptimizeArchivedBundles.py --max-version 54 --receipt .artifacts/r56-verification/storage-preview.json` 只估算可合并空间。指定新的回执、`--apply --target-free-gib 16` 后，工具逐一核验旧清单的 RSA 签名及两个落盘文件的 SHA-256，仅将已封卷的相同 Bundle 硬链到同一份内容。分发包可作为只读来源；热缓存、R55、原生日志和玩家资料不在替换目录内。467 个文件路径保留，实测增加约 12.57 GiB 可用空间。[本机储存回执](../../.artifacts/r56-verification/storage-applied.json)

## R55 签到配置与战斗统计

R55 继续使用 R52 母包 0.1.28。将 Host 以 Release 发布至 `.artifacts/windows-r55/backend`，用 `Pack-R53IsolatedTrial.ps1 -ContentVersion 55 -Action Prepare -BuildRoot <本次热更输出>` 验证签名、母包及原始资源，再以 `-Action Archive` 归档。R55 启动器额外核验 `AstralOath.Battle.dll`，与 Host 一起固定权威统计实现。已升级的旧启动入口可在独立目录重新制作归档。

`Switch-R53ToR54.ps1 -ContentVersion 55 -Mode Preflight` 校验现有 R52 和 R53 跳转入口，以及实际运行的 R54 程序、更新源和本机身份。R54 先前已启用签到 SQL 迁移 030，其 Host 取本机已登记的 SHA-256。关闭客户端后，`-Mode Activate` 检查 030、备份并恢复演练、比对迁移和所有业务表摘要，再将 R52、R53、R54 的旧入口一起指向 R55。保留当前玩家进度。维护时使用 `-Mode Rollback` 可恢复已启用迁移 030 的原 R54 本机服务、启动器和原生缓存指针。`Test-R54RollbackCache.ps1 -ContentVersion 55` 在工作区演练从 R55 回到 R54，检查安装锁、版本谱系和全部签名内容。[本机缓存演练](../../.artifacts/arena-r55/rollback-cache-rehearsal.json)

独立对局验收使用 7855 端口和专用验收库。`Start-R53GameServer.ps1 -BackendDirectory <R55后端绝对目录> -Port 7855` 启动同一份发布文件。`TestR55BattlStatF900.py` 通过实际 HTTP 创建单独的验收账号、首次挑战、手动提交攻击，并将逐人统计与回合事件和重连快照逐项对照。正常验收入口使用 `Prepare-R54TowerQA.ps1 -ContentVersion 55 -Outcome win` 准备本轮专用角色。资源源已切换后用 `Test-R54NativeBattle.ps1 -ContentVersion 55 -InstallOnly` 从 R52 母包安装，再用 `-Outcome win` 在新进程录制完整对局。相同脚本也支持 `loss`、`opening-loss`。[R55 实战统计回执](../../.artifacts/battle-result-stat/isolated-http.json)

## R54 竞技场开场与本机升级

R54 沿用 R52 Windows 母包 0.1.28、现有桌面缓存、7852 游戏服务、5392 签名源及原玩家数据库。R52 与 R53 本机试玩入口同时转向 R54。普通玩家打开原入口，按提示安装并退出，再次启动即载入内容 54。新后端提供战斗回执的可选 `openingSnapshot`，使客户端能从敌人行动前的站位开始演出。

用 `Pack-R53IsolatedTrial.ps1 -ContentVersion 54 -Action Prepare -BuildRoot <本次热更输出>` 核对母包内嵌公钥、签名清单、构建原文件及发布文件。 `-Action Archive` 再从生成的 ZIP 逐条解压计算 SHA-256。本机交付目录为 `.artifacts/windows-r54`。本次归档包含 165 项、110 个签名资源，共 2,481,376,149 字节。ZIP 的 SHA-256 为 `775066e8b50600f12ef34a154d098f98507e154cc129d2d499347f78b1834250`。

`Switch-R53ToR54.ps1 -Mode Preflight` 检查原程序进程及入口，`-Mode Activate` 停止旧版游戏服务写入，取 DPAPI 加密备份，恢复到独立校验库，用同版后端检查迁移再切换。R54 保留原库的 29 个迁移版本，63 张业务表、2,900 行记录（含 309 名玩家）在还原和切换前后摘要一致。实际回执见 `.artifacts/arena-r54/r54-inplace-upgrade.json`。维护时可在玩家正常退出后执行 `-Mode Rollback`，恢复原入口和服务，并校验原缓存内的 R53 签名内容后恢复启动指针。玩家库保留当前进度。独立恢复演练可执行 `TestR54RollbackCache.ps1`，结果写入 `.artifacts/arena-r54/rollback-cache-rehearsal.json`。

7853 供单机原生验收单独使用。运行 `StartR54TestServer.ps1` 即可启动，再用 `Prepare-R54TowerQA.ps1 -Outcome win|loss|opening-loss` 准备专用账号。两种败战使用第 32 关，可加 `-CheckOpening` 检查初始快照与真实指令数。胜利使用首次可挑战的第 1 关。配置均使用第 1、3、4 号位，并通过真实逐关挑战建立进度。暖启动验收从普通 Windows 桌面依次执行 `Test-R54NativeBattle.ps1 -Outcome <场景>`，三种场景分别保留开场、结算、统计和返回截图、日志及回执。凭据由当前 Windows 用户的 DPAPI 保存在验收目录的 `private` 下。

## R52 原地升级至签名内容 53

Windows 客户端继续使用 0.1.28 母包。游戏服使用 7852，签名资源使用 5392，登录状态与原玩家库沿用原路径。发布构建后，运行 `Pack-R53IsolatedTrial.ps1 -Action Prepare -BuildRoot <热更构建目录>`，按原母包的基线、公钥和资源 SHA-256 校验，再通过 `-Action Archive` 生成可解压试玩的 ZIP。

`TeR53UpgraRehearD37A.ps1` 读取本机加密备份回执，在专用库实际执行 028、029，逐表核对业务数据，恢复旧战斗模式列，再次迁移并复核。手动执行 `SwitchR52ToR53.ps1` 可预检运行中的旧启动器、两个端口与进程归属。内容 53 验签后加 `-Activate` 执行实际切换。旧服务停止接收写入后会再取一次 DPAPI 加密备份，验证恢复副本与原库逐表内容一致，再迁移原库。启动新服务后的原入口改为转发到 R53。发生迁移或启动错误时，脚本会从升级前的备份恢复旧模式标记、还原原启动器并重新启动 R52。应急副本、备份和完整性回执保存在 `.artifacts/arena-entry-fix`，ZIP 仅收录运行文件和已签名的游戏内容。

## R53 原生验收游戏服务

`StartR53GameServer.ps1` 在本机 7853 启动 R53 后端，用独立的 `astraloath_r53_manual_20261129` 游戏库执行迁移并检查就绪状态。脚本默认从 `.artifacts/windows-r53/backend` 读取 DLL，展开其他位置的试玩包时可传 `-BackendDirectory`。

首次启动为该库建立单独的运行与迁移账号，运行账号仅能读写本库。连接凭据保存在发布目录外，使用当前 Windows 用户的 DPAPI 加密。重启后通过已有本机工具打开原有 3307 MySQL 实例，再校验 7853 监听进程和 DLL 哈希。

## R47 UID后端准备与切换

`PrepareR47Backend.ps1` 将当前.NET Release后端独立发布到 `.artifacts/windows-r47/backend`；清单 `.artifacts/windows-r47/backend-release-manifest.json` 记录MSBuild实际Compile/EmbeddedResource/Content、工程及锁文件的哈希、全部输出、21个迁移和复用助手。默认只准备归档，`sourceCommit=null/readyForActivation=false`，不读取连接串、不连接SQL、不启停服务。Root提交最终源码后用 `-PinSourceCommit <40位提交>` 复核源/助手/产物哈希并钉源；此参数由Root提供，不由脚本操作Git。已有输出拒绝覆盖，失败保留日志，不擅自清理后重发。

迁移校验和严格复用生产 `DatabaseMigrator` 语义：`StreamReader`识别并去掉BOM、CRLF规范为LF后对UTF-8文本求SHA-256；不能用SQL原始字节哈希。R47首次预检因此失败于 `R47_MIGRATION_CHECKSUM_MISMATCH`，尚未停Host或写主库；失败回执和修前清单保留于R47的 `server/results` 与 `backend-preparation`，仅重算清单并撤销旧钉源，二进制不重发。

`EnsureR47GameService.ps1` 默认只恢复已激活R47，`-VerifyOnly`不启动进程。一次性R44→R47必须先 `-SwitchToR47` 只读预检，再用15分钟内同输入回执 `-SwitchToR47 -Execute -PreflightReceipt <结果JSON>`。它复用R44/R38路径、完整命令/PID/启动时间/DLL/监听所有权守卫、现有MySQL数据目录确认、备份和隐藏启动；旧R44助手及其发布树不修改。切换仅停止已核准的R44 Host，不停止MySQL；先冻结写入并创建完整新备份，再运行**新R47 DLL的完整 `migrate`**，使021同时建表、为旧玩家分配UID、补资料幂等回执并记录迁移。SQL文件单独执行不能代替该入口。迁移前后确认原MySQL身份及完整校验和，完成后检查全部旧玩家与回执的UID已初始化，运行身份原有schema级SELECT/INSERT/UPDATE须覆盖新表，助手不自动提权或修改GRANT。

用户本轮明确免回归、要求尽快打包由其验收，因此新R47脚本只作静态语法/代码审查及后端publish编译；**未执行新增回归、恢复演练、主库预检/备份/迁移或服务切换**。执行路径保留必要备份，明确不再跑隔离恢复演练；失败保留备份和主库，不自动恢复、不清空库、不重新抽UID、不停止未知进程。Root负责最终钉源、人工复核、切服及发布；本段与准备归档不能冒称实际部署或实机通过。

```powershell
.\.tools\powershell\pwsh.exe -NoProfile -File Tools/LocalPlay/PrepareR47Backend.ps1
.\.tools\powershell\pwsh.exe -NoProfile -File Tools/LocalPlay/PrepareR47Backend.ps1 -PinSourceCommit '<Root最终40位提交>'
.\.tools\powershell\pwsh.exe -NoProfile -File Tools/LocalPlay/EnsureR47GameService.ps1 -SwitchToR47
# Root确认上一步JSON中的resultId后再执行；准备阶段没有执行这两步。
.\.tools\powershell\pwsh.exe -NoProfile -File Tools/LocalPlay/EnsureR47GameService.ps1 -SwitchToR47 -Execute -PreflightReceipt '<.artifacts/windows-r47/server/results/<resultId>.json>'
```

当前入口为`.artifacts/windows-r46/Play-R46.exe`，普通Limited用户实际启动本体、D3D11、主R44/Feed46/原MySQL身份通过，Root实看无遮挡登录页；此观察不自动登录账号。最终四轮Native业务均46、暖缓存0下载。R44已获后续开发升级授权并完成45表隔离恢复校验、018–020迁移；失败恢复误判修复后实际成功，原备份/失败回执保留。仅自有.6 QA已停止，主服务/MySQL/Feed保留；没有执行全机断电重启演练。[本轮启动、包及限制](../../Docs/Delivery/HomeSocialVisualFix.md)

11/28 R45实际升级演练发现进程包装器把 `CopyToAsync` 的 `VoidTaskResult` 输出到管道，真实导入退出0仍被当作失败。已显式丢弃异步完成值，只返回整数退出码；新增 `TestCapturedProcess.ps1` 运行自有短子进程，512KiB输入的成功/失败和无输入共3项。修前1/3、修后3/3，原24项服务安全契约仍通过。原SQL备份不修改，主库未恢复；实际恢复/迁移/启动结果见R45交付记录。此改动仅本机PowerShell助手，不改变已签名客户端或后端DLL。

R44新增独立`EnsureR44GameService.ps1`和Identity/Common/Test。默认只恢复已激活44；主库迁移与R38替换须先独立`-SwitchToR44`只读预检，再用15分钟内同输入回执显式`-Execute`。执行核准旧Host并只停该Host，保持MySQL，真实备份并只向唯一隔离schema恢复演练，逐表行数/EXTENDED CHECKSUM匹配才应用018/019/020和启动新Host；失败不向主库恢复、不初始化数据目录、不杀未知进程。以Social路由401、Entry0.1.27和实际SHA判断新服，无虚构Version字段。历史R38工具只复用不改动；作用域阻断有真实RED、安全24/24。后续实际切服/隔离恢复已按上文46完成，全机断电后重开未演练；保留原阶段命令和失败记录，不把离线绿当实际通过。[任务依据](../../Docs/Development/HoProfiChReferen9C52.md)

0.1.23 / R22 完整解压后，首次运行双击包根目录的 `启动试玩.cmd`。服务启动后，每次双击同目录的 `AstralOath-Play.exe` 都会另开一个客户端。该版本的游戏、签名内容与数据库端口分别为 7728、5295、5327。[新母包、旧版升级与验证记录](../../Docs/Delivery/WindowsR22.md)

已有 0.1.21 / R18 试玩包可使用 `AstralOath-Play.exe`。先启动本机试玩服务，再从解压目录双击该文件，每次打开一个游戏窗口。多个窗口共用同一套服务，关闭其中一个窗口后，其他窗口和服务可以继续运行。

启动器从自身所在目录查找 `client\AstralOath.exe`，把游戏工作目录设为 `client`。游戏进程继承启动器指定的 `ASTRAL_FOUNDATION_URL=http://localhost:7728`。使用 `localhost` 是因为验收主机的代理例外覆盖该名称，R18 的 UnityWebRequest 对数字地址发起回显时收到 HTTP 502。安装路径及验证参数支持 Unicode 和空格。内容地址随 R18 母包配置，使用本机 5293 端口。

在装有 Visual Studio C++ x64 构建工具的 Windows 主机运行以下命令，将原生 GUI 启动器直接放进已解压的试玩包根目录。

```powershell
pwsh -File Tools/LocalPlay/BuildLauncher.ps1 -OutputDirectory ".artifacts/win-roster70/delivery"
python Tools/LocalPlay/TestLauncher.py ".artifacts/win-roster70/delivery"
```

双击运行依赖 Windows 自带的 Kernel32 和 User32。可向启动器传入 `-astral-demo-echo -logFile "D:\试玩 记录\echo.log"`，从游戏日志核实 `ASTRAL_CONTENT_ACTIVE version=18` 与服务端返回的 `ASTRAL_ECHO_OK sequence=`。普通游戏窗口从无参数启动器进入。

## R41 本机游戏服务启动

R41 邮件客户端继续使用本工作区已激活的 R38 后端（`127.0.0.4:7728`、最低应用版本 `0.1.27`），不复制数据库或另建服务目录。启动前运行 `EnsureR41GameService.ps1`；`-VerifyOnly` 只检查，发现合法 R36 占用时返回 `r41_switch_required` / `R41_R36_OWNED_PREFLIGHT_OK`，不把尚未切换的后端报告为就绪。

正常启动在原有命名互斥锁内处理：无监听或已有 R38 所有者时，直接调用原 R38 `ensure-host.ps1`，保持其所有权守卫和新进程失败清理。仅旧 R36 可自动切换：固定原发布目录、DLL SHA-256 `1F2901919517DC94AFA89105997E222527893B2B273D59BA3110C30453CB2E63`、dotnet 路径、完整两参数命令、PID、启动时间和 `qa-host.json` 必须全部匹配，路径不允许重解析点。先检查 R38 发布树、激活记录、现有 MySQL 身份/数据目录与已应用的 017 迁移，再重核旧进程身份，仅停止该 R36 Host，随后调用 R38 原启动器。其他旧版、未知监听、状态不匹配或无法读取进程身份一律失败，不停止它们。

该切换不停止 MySQL，不迁移、初始化或还原数据库。预检失败保留旧 Host；旧 Host 已退出而新 Host 启动失败时明确报错，由 R38 原助手清理自己创建的新子进程，不自动恢复数据库或重新拉起旧 Host。锁等待上限 55 秒，旧 Host 退出等待上限 10 秒；凭据内容不输出。

```powershell
.\.tools\powershell\pwsh.exe -NoProfile -File Tools/LocalPlay/EnsureR41GameService.ps1 -VerifyOnly
.\.tools\powershell\pwsh.exe -NoProfile -File Tools/LocalPlay/TestR41Service.ps1
```

`Test-R41Service.ps1 -LegacyPolicy` 单独执行原 R38 所有权分支，应以 `EXPECTED_RED_VALID_R36_REJECTED_BY_ACTUAL_OLD_GUARD` 失败，保留旧行为的可复现红证据。默认测试以静态身份和惰性进程对象验证白名单、预检顺序、只读、重核、拒绝和超时清理，不启停真实服务。实际冷启动、HTTP 邮件能力与普通启动器仍需现场验收，离线通过不能替代它们。

### R41助手安装与本次实际结果

`InstallR41StartupFix.ps1`把`ServiceLauncher.cpp`、`StartR41TrialPs1.in`、`R38RuntimeCommonPs1.in`部署到本机可变助手路径并用现有MSVC编译`Play-R41.exe`，不改变`client`母包或签名内容41。模板安装到原路径后才执行，不能直接在Tools目录运行Runtime模板。失败写`state/startup-last.json`与安全代码文本；Windows弹窗展示阶段/代码/诊断位置，凭据不入日志。安装命令：

```powershell
.\.tools\powershell\pwsh.exe -NoProfile -File Tools/LocalPlay/InstallR41StartupFix.ps1
.\.tools\powershell\pwsh.exe -NoProfile -File Tools/LocalPlay/TR41StarDiagnost3516.ps1
.\.tools\powershell\pwsh.exe -NoProfile -File Tools/LocalPlay/TesMSProceIdentiADC4.ps1
```

MySQL Windows监护父与服务子分别核PID、启动时间、完整参数/路径和父子关系，再核原数据目录；不改`--no-monitor`或重启语义。真实旧R36占用→助手切换、游戏Host停止→助手恢复、最终暖启动已在Limited用户下通过，原MySQL身份全程未变，实际看见登录页。服务身份30项、诊断分类6项及MySQL身份28项通过；未把离线测试当作实际停库冷启动。[详细错误前后、回执与限制](../../Docs/Delivery/R41StartupFix.md)

完整Runtime流程可用`Test-MySqlProcessIdentity.ps1 -RuntimeFlowPath .artifacts/windows-r38/server/Runtime.Common.ps1`回归：真实Ensure/不可覆盖写入器执行，OS/SQL边界由fixture替换，不操作真实进程或数据库。初始monitor与最终ready回执各自独立文件，不覆盖已有记录；该流程4项在PS7与PS5.1通过。

### R52 独立试玩

`StarR52IsolatTriA55E.ps1` 读取交付包内的 `client`、`backend` 和 `release`。根目录的 `独立试玩.cmd` 传入实际解压路径，运行时依赖从本机工作区取得。参数 `-ServicesOnly` 供原生验收运行器在打开客户端前使用；`-VerifyOnly` 用于读取文件哈希和在线状态。

游戏服务使用回环端口 7852，签名资源使用 5392，隔离数据库沿用 MySQL 3307 的 `astraloath_uid_20261128`。冷启动前运行同版后端的 `migrate`。宿主机的 MySQL 进程已退出时调用现有 R38 `Ensure-R38RuntimeMySql` 恢复原数据目录。运行账号的 MySQL 配置只从本机既有的隔离环境读取。归档仅写入交付清单中列出的程序、资源、启动器、版本标识和说明。日志与进程回执留在工作区 `.artifacts/windows-r52/local/runtime/`。

在 `release` 和 `backend` 发布完成后，执行 `Tools/LocalPlay/PackR52IsolatedTrial.ps1 -Action Prepare` 复制客户程序并校验母包内置公钥和资源源地址。`-Action Archive` 按签名清单校核每一项资源，生成 ZIP、SHA256 文件和 `archive.json`。默认读取 `.artifacts/arena-r52/final-build/Win64/player-v52-*`，`-BuildRoot` 接受具备同样目录结构的构建根。`R52IsolatedTrial.md` 是随包说明的源文件。

当前 R52 归档共 163 项、2,477,335,591 字节，109 个签名资源逐项验 SHA256，ZIP 全部条目通过 CRC 校验。普通低权限桌面实际运行根目录的双击入口后，出现完整标题、登录按钮和 App 0.1.28。1440×1080 原图、五次采样及本次进程关闭回执在 `.artifacts/windows-r52/local/normal-8714efdad90d4baa892317f5253aa379/`。当时的 MySQL 在线；本轮真实启动了新 R52 后端和新资源服务，未实际停止既有 MySQL 演练离线恢复。
## 本机联机版本配对

本机当前 Windows 开发版使用 `.artifacts/windows-r66/StartR66.cmd`。附加 `-NoClient` 会准备配套服务并写入普通 Unity Play 使用的签名配置。此版本使用 7863 API 和 5398 签名资源源。ZIP 的 `StartClient.cmd` 连接已就绪的本机配套服务，首次更新完成后退出并重开。[本机服务回执](../../.artifacts/PackageR66/LocalServices/RuntimeReceipt.json)

开发试玩的启动器同时固定资源源、战斗 API 和服务端发布。客户端启动前验证签名 `ReplayIdentity`；新战斗要求 API 当前归档 ID 相等。服务端战斗配表须与实际 Windows 发行冻结源一致，启动成功或 `/health/ready` 成功只证明进程可访问。回放验收用同一隔离库先结算原发行对局，再启动新发行，保持原磁带、来源归档和结果。[R63 的版号与战斗配表错配](../../Docs/Delivery/EditorServerFix.md#版本配对复验)

本机资源 65 用 `.artifacts/windows-r65/StartR65.cmd` 启动 Windows 客户端。附加 `-NoClient` 只准备配套服务和签名 Editor 配置，随后可以在 Unity 点 Play。两个入口使用 7858 游戏 API、5397 内容源及同一隔离试玩库。安装资源后退出并重新打开，下一进程激活新程序集。[本机服务回执](../../.artifacts/PackageR65/LocalServices/RuntimeReceipt.json)

## 交付入口文件名

R52、R53 系列和 R60 的试玩打包器将新生成的启动入口统一为 `StartTrial.cmd`，说明文件为 `local/TrialGuide.md`。生成、ZIP 收录和完成检查使用同名 ASCII 路径；内部启动脚本和签名内容身份保持原约定。此约定应用于后续打包，不回写已有签名归档或历史交付目录。
