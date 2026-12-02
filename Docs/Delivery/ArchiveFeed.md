# ArchiveFeed 大文件核验与流式分发

2026-12-02，本轮仅修只读本地 Feed；不修改 Unity、签名发行目录、资源字节或数据库。UI、音效、动画与特效对照不适用：工具没有视听输出，验收使用实际行为、长度、签名、哈希及分配测量。原生回放、seed59→Hot60和分发状态由协调者在本轮交付报告分别记录，本文不宣称已通过。

## 依据与修前

工作树基线为 `main/e4ec2c08`，保留协调者及其他Agent全部已有改动。Feed原文件SHA-256为`8813bf7276941d34dbd26c6e9fe034b8272f1bc1b4a8a4560522c814f5ec336f`；其最大payload是256MiB，`Store.payload`整文件读取，HTTP再复制Range切片。此限制低于项目现有合同：`Shared/ComAstraloathShared/Runtime/Updates/ContentStorage.cs`与`ReplayArchiveCopy.cs`均允许每文件8GiB。

实际只读种子为`.artifacts/releases/player-v59-db79f19e656d4fcba3910ea915e48b8a`，母包baseline为`1256d1224d1e4e0c99cca32928afefe2`，应用0.2.0、内容59。公开信任配置只读自`.artifacts/keys/foundation-dev/public.json`，未读取私钥。其manifest有626个签入文件，原字节SHA-256为`cd1420ea3045d3256b74e14ba735fe5a59aa71b110f2b9c0c1877610a27bf248`。最大文件`yooasset/ReplayArchive/571914646b4f09e0189bc9cc01addb29.bundle`为1,949,158,572字节，签入SHA-256为`0c685e48df756b65a37bfacecffe29760d2ba067dff8878d33b31288b6cb7345`。

修前直接创建实际`Store`，RSA核验后即因清单大小触发`ValueError: Invalid or ambiguous signed payload`，无法启动Feed；回执为[真实种子修前](../../.artifacts/battle-record-review/FeedLargeSeedRed.json)。同一旧源代码另存[修前副本](../../.artifacts/battle-record-review/FeedLargeBefore.py)。没有重建或修改种子来规避问题。

先增加合法RSA签名、256MiB+17字节的真实sparse夹具：首尾各11字节，中间是实际文件流中的零；Windows通过`fsutil sparse setflag`避免分配完整payload，临时夹具均在D盘并在结束清理。全量21项中原有及安全项20过，大文件准入1失败，见[真实失败断言](../../.artifacts/battle-record-review/FeedLargeTrueRed.log)及[回执](../../.artifacts/battle-record-review/FeedLargeTrueRed.json)。更早的`FeedLargeRed`是同一预期拒绝但记为测试error，仍保留；首次命令解析到WindowsApps别名、随后误猜工具路径的环境错误未形成测试通过证据。

## 修改及边界

- [ArchiveFeed.py](../../Tools/LocalPlay/ArchiveFeed.py)：payload上限8GiB；manifest仍1MiB、公开key8KiB、历史ReplayIdentity4KiB。保留RSA SHA256/PKCS1完整编码比较、签名命名空间白名单和严格档案身份。`Store.open`是上下文流式入口；原`read`仅提供最大1MiB的小内容便利入口。
- 同一个打开句柄以128KiB分块验证整个签入payload，再以128KiB块发送完整GET或单Range；HEAD也先全文件核验。响应ETag来自已验证的完整SHA。文件不重开、不以Range局部哈希代替签入全文件哈希。
- 打开后核对device/inode/type/size/mtime及祖先NoReparse；核验前后检查句柄与路径状态，发送时逐块检查句柄，发送结束检查路径。Windows本机Python的`lstat.st_ctime`和`fstat.st_ctime`语义不同，分别对各自基准比较，不把两个API的时钟强行比较。
- 保留原始URL严格拒绝percent及双重编码、query/fragment、双斜杠、Windows别名、ADS及路径穿越；不重定向、不接受记录内的任意服务器地址、不回退当前包、不列目录、写方法405、仅绑定127.0.0.1、无攻击者输入日志。异常及取消退出上下文释放句柄。响应开始后的改写只能关闭连接，客户端仍必须核最终长度、签名及SHA；Feed无法撤回已发送字节。
- [ArchiveFeedTests.py](../../Tests/LocalPlay/ArchiveFeedTests.py)：保留原18项，新增大文件完整HTTP、8GiB越界、Range外损坏、已哈希块同大小改写、open句柄身份、校验后改写及小元数据返回已验证字节的行为回归。小元数据保持最多1MiB的不可变读取后验SHA；便利`read`返回字节再校验SHA，防止二次读取间的改写。
- [R60Trial.md](../../Tools/LocalPlay/R60Trial.md)：更新Feed合同、测量及实际大包证据，保留旧阶段回执的版本边界。

未引入基础架构选型，也未修改协议、C#类型/成员、资源GUID或签名清单。所有新增项目文件名满足PascalCase及20字符限制；`.artifacts/battle-record-review`属于沿用的既有证据目录，manifest字段与YooAsset内部路径按原签名合同保留。

## 实际结果

[FeedLargeMetaGreen.json](../../.artifacts/battle-record-review/FeedLargeMetaGreen.json)及[完整日志](../../.artifacts/battle-record-review/FeedLargeMetaGreen.log)：24/24，无跳过，真实Windows junction、独立.NET RSA签名、GET/HEAD/Range/405、路径拒绝与原安全项全部通过。完整256MiB+17 HTTP由客户端分块读取并独立SHA比对；同时核对Content-Length、ETag、Content-Range和首尾字节。HTTP服务绑定随机loopback端口，用后shutdown并join；未接触真实5392、游戏服务或DB。

同一实际种子原字节的修后完整验证见[FeedLargeSeedGreen.json](../../.artifacts/battle-record-review/FeedLargeSeedGreen.json)及[日志](../../.artifacts/battle-record-review/FeedLargeSeedGreen.log)：626项清单、原manifest SHA及最大文件长度/SHA均一致，完整1.949GB流式SHA通过，耗时约1.5秒。只读验证脚本为[FeedLargeSeed.py](../../.artifacts/battle-record-review/FeedLargeSeed.py)，它不写发行目录。

最终Feed源码SHA-256为`8988ca6a1181391fa5ba8728aaddf6883da041aff1395b8ce6d698de1fd92234`，测试源码为`d3d497ac10a771b7daed278daf13d2e42fef75e1d489bbf5664243a3648d670e`。实际采用其他源码须重跑，不能用旧`ArchiveFeedReview/Ready.json`代表本轮。`FeedLargeFinal`的23/23对应前一版流式源，完整保留为中间证据。

测量范围：`tracemalloc`覆盖每个HTTP请求期间Feed线程与测试客户端，最大Python分配峰1,083,221字节；真实种子单次验证峰1,079,135字节。算法payload内存由128KiB块和前一块释放时的短暂重叠约束，不随文件总长度线性增长；manifest和条目集合另有小上限。未测进程RSS、原生分配、OS文件缓存或并发峰值，不能将这些Python测量写为整机内存上界。

首轮绿测`FeedLargeGreen1`发现Windows跨API ctime语义不同导致3项失败，分别保留路径与句柄各自时间基准后`FeedLargeGreen2`为21/21。补竞态测试时`FeedLargeGreen3`因测试清理断言放错方法出现1个NameError，已修复测试位置；最终23/23，上述历史失败未覆盖。源码变化期间未启动真实服务。

随后自审发现小元数据的二次读取存在校验后改写窗口：新增真实文件在校验后rewind时改写的测试，`FeedLargeMetaRed`为24项、其中一个用例的两个API子例均失败，证明返回了尚未哈希的字节。小元数据恢复bounded读取后直接验返回字节、`Store.read`二次验返回字节并核句柄状态后，`FeedLargeMetaGreen`最终24/24；实际seed也以最终源码重跑。未将中间23项绿态冒作最终源码验收。

复现：先dot-source`Tools/ProjectEnvironment.ps1`并调用`Initialize-AstralProjectEnvironment -RepositoryRoot D:/UnityProjects/AstralOath`，再执行`.tools/mcp-venv/Scripts/python.exe Tests/LocalPlay/ArchiveFeedTests.py --receipt .artifacts/battle-record-review/FeedLargeMetaGreen.json`。实际seed只读验证用同一Python执行`.artifacts/battle-record-review/FeedLargeSeed.py Green`。不要用WindowsApps的`python.exe`别名推断测试已经执行。

## 未执行及下一步

本子任务未运行游戏Host、MySQL、真实5392、Native客户端、Pack Prepare/Archive或最终分发，亦未提交Git。协调者需审最终源码，按实际Feed SHA重新Prepare/显式pin临时Feed，再实际验证seed59签入两模式记录、同母包Hot60、图形双包加载及最终历史回放。全8GiB文件HTTP及并发压力未执行：仅验证超8GiB签入拒绝、256MiB+17真实HTTP和实际1.949GB全文件核验，不把边界合同当作8GiB实测。

## 临时Feed控制器只读复审

复审对象是`.artifacts/battle-record-review/TempReplayFeed.ps1`，SHA256为`90f61d0c9b90fbe7897b360268cfc8ca19c39afab5ca4b12afd2cbd7657c0a31`。本次实核其Core/helper、原R52转发入口、原R59启动器、Python与公开key固定SHA均匹配，最终Feed为上述`8988ca6a…`。重新执行纯替身[FeedLargeCtrlCheck.json](../../.artifacts/battle-record-review/FeedLargeCtrlCheck.json)实际18/18，真实服务启动/杀进程/网络/DB均0；PowerShell Parser错误0，默认Plan实际只显示计划。Plan不核实际前置，也不代表Run成功。

控制器在同一试玩互斥锁内先核完整旧Feed PID/startTicks/exe/命令及入口和受保护Host/MySQL身份；验证新旧签名树后，只停准确旧Feed、启动已pin新Feed；无论QA成功或普通异常，finally按准确target身份停止，再从固定SHA原启动器AST提取的Feed专用三条语句恢复原Feed。没有调用原启动器顶层、Host启停或SQL。已审的spawn后IO窗口先冻结manifest hash再捕获owner，测试覆盖；恢复失败保留异常而非假报成功。具备这些检查不等于进程强杀、断电、权限失败或陌生进程抢占端口时必然恢复，Root运行期间须保留控制进程并防止普通客户端启动。

在本次只读快照中，`.artifacts/releases`尚无`hot-v60-*`目录，且未提供审核过的QaScript；因此当前不能Run。完成真正同baseline Hot60和真实QA输入后，Root才能显式传最终Feed SHA。默认旧PID37320/ticks639317286383585392是既有观测pin，本复审未重新调用native监听查询；若已重启或权限不足，应让前置核验拒绝，不能放宽归属。

QaScript建议使用独立`.artifacts/battle-record-review/NativeFeedQA.ps1`（本复审未创建）。控制器第251行以`& $c.QaScript`无参数调用并复核该文件SHA，因此wrapper须自包含公开的准确路径、同步等候全部工作结束，以异常报告失败。最小运行合同是调用`Tools/LocalPlay/ReplayCheck.py`，upstream固定已独立启动的`http://127.0.0.1:7855`、relay7869，输入实际QA根的`private/FinalFixture.json`、`FinalIsolation.json`和真实0.2.0母包`AstralOath.exe`，输出到从未存在的D盘artifact子目录。每次原生命令后立即`if ($LASTEXITCODE) { throw ... }`，不能只依赖控制器末尾的`$?`；不调用主7852、旧试玩启动器、ServicesOnly、迁移或数据库工具，不把私密fixture/启动配置正文写入日志。

wrapper还须检查`Acceptance.json`通过并确认其Player已退出、relay已关闭；失败也用finally只回收自己创建的准确进程。实际冷下载前须按既有runbook只隔离本次QA新baseline的内容store，不能只清ReplayCache，更不能碰其他baseline/玩家目录。`ReplayCheck.py`当前只强制`historicalArchiveExercised`，未强制`checks[].remoteArchiveCached`；wrapper/Root须额外确认至少一项`remoteArchiveCached=true`及新`ReplayCache/Archives/<实际seedId>`中的已验签资源。控制器readiness仅核四份manifest/sig，不能证明1.949GB payload已传输，Feed亦不记录请求URL；须结合实际远端缓存、签名/hash和Native回执证明，不能编造访问日志。自动回放的开发入口旁路不证明普通下载、登录、轻触画面或音画已验收，仍须单列。

后续按Root明确委派，已准备上述`NativeFeedQA.ps1`及公开`NativeFeedQA.json`、纯测试和[完整说明](../../.artifacts/battle-record-review/NativeFeedQA.md)，但未Run。配置中的真实Hot60和后端publish仍留空，脚本在其他输入或原生查询前拒绝；历史输出固定NativeHistoryFinal，当前输出NativeCurrentFinal，二者必须新建。历史强制远端缓存证明及原种子全签名/SHA通过后，才经隔离QA正常API创建60当前记录，再跑59+60回放；finally只清理准确PID/ticks/exe/parent/参数归属的本次Player/runner。准备版源SHA为`4bc0871aa5a90bae3094483c8f3492be032452bb3bb8dab09120e9c5a2bed1e7`，纯回归[FeedLargeQaFinal3](../../.artifacts/battle-record-review/FeedLargeQaFinal3.json)实际22/22，两PS Parser0，含真实小RSA缓存、坏hash/签名、Windows junction和所有权边界。此阶段真实native/服务/网络/DB操作仍均0；Root须独审并填写明确输入，不能把准备脚本或纯fixture当原生通过。
