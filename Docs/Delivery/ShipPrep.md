# Windows 和 Android 同服上线检查

同母包、同战斗规则的客户端小改动按[日常热更操作](../../Tools/Hotfix/README.md)增量交付。下文的完整包和启动器更换步骤用于独立发行。

## 0.4.1 起的发布顺序

Android 完整构建在导出前运行 [CheckAndroidFmod.ps1](../../Tools/CheckAndroidFmod.ps1)，缺少 ARM64 Core、Studio 或 Java 桥时停止导出。手动交付覆盖包时同样运行 `pwsh -File Tools/CheckAndroidFmod.ps1 -Apk <文件路径>`。真机上要试听英雄列表、战斗技能、返回列表后的语音，检查切换场景后设备音频仍正常。

安卓 0.4.1 内部版本 4 包含版本 3 的语音修订和本地校验优化。后续 APK 使用更高的内部版本号。对比新旧包的应用 ID 和签名证书，确认 APK 内包含 `AstralDigest` 与选包插件。真机测试时直接覆盖，保留 R83 缓存并在线更新至 R84。确认下载、整理和校验进度分别显示，重启后能进入游戏。另用空缓存验证 ZIP 导入与在线补齐。

1. 双端完整构建完成后，分别核对版本、平台、独立母包、共同规则编号、签名与资源清单。按平台导出 ZIP64 并逐项复验，另附四份文件的 SHA-256。
2. 仅向玩家分发 Windows 客户端压缩包、Android 安装包与两份对应平台的[资源 ZIP](../Development/HotUpdate.md#本地-zip-分发)。服务端仍须提供当前清单和资源，供首次检查和补齐。
3. R83 的最低客户端版本为 0.4.1。先在隔离目录验签，保留原服务端、资源与私有状态。维护时避开在线战斗，正常停服并备份数据库，整批切换启动器、双端资源和交付清单。回退也要一起恢复旧启动器与旧资源。禁止复制开发库。历史回放无需挂载单独的资源目录。
4. 切换后检查版本接口、两个平台的当前清单及签名。分别验证旧版升级提示、新包 ZIP 导入、重开登录与兼容战报。未执行的检查须单列。

本轮目标是让两端使用同一台服务器的游戏接口和签名资源，管理页只在服务器本机使用。实际进度见[当前状态](../ProjectStatus.md)。本文件不记录目标机地址、密钥、口令或玩家数据。

## 先核对发布条件

- 对照[素材使用说明](../../Notice.md)核对本次发行范围和资源许可。确认正式 HTTPS 证书覆盖客户端将要访问的主机名或 IP，含完整信任链。若改为指向同一服务器的域名，要在构建两个母包前同时改 API 和资源地址。
- 核对目标 Windows x64 主机的 ASP.NET Core Runtime 10、MySQL 8.4 和 VC++ x64 运行环境。运行库和服务可分别存放。不要直接替换其他应用现用的 MySQL 8.0。新建独立数据目录、库名、服务身份及回环端口，并区分迁移和运行账号。只向客户端提供游戏服 HTTPS 端口。
- 统计两端已签名发行目录的实际字节，另计历史归档、切换时新旧版并存、数据库增长、日志、备份和系统余量。旧 Windows R81 的 2,724 份载荷、清单和签名约 8.84 GiB，包含约 4.19 GiB 的回放资源。若 Android ETC2 等大，两端一版约 17.68 GiB，两版约 35.36 GiB。此估算不代表新包实际大小。建议首发预留 30 GiB 可用空间，需整版并行回滚时预留 50 GiB，再按实际容量修正。构建镜像、AOT 存档和私钥不上传下载站。
- 备份现有库并验证能恢复。干净区服不使用开发账号、测试活动和 GM 数据。运营草稿与私有配置都放在下载根目录以外。

## 正式服双击入口

按下方离线预演的前两步准备启动器及依赖。正式服使用[带签发工具的发布目录](IpTls.md#组包)，组装时向 `StagePack.ps1` 追加 `-LiveIp <固定公网IPv4>`，输出到全新目录。用 `StageHost.exe --check-live` 只读核对清单和地址，再用 [LiveStartTests.ps1](../../Tools/Tests/LiveStartTests.ps1) 的 `-Package` 指向该目录检查模式隔离与启动锁。两项检查都不会申请证书或开服。

交付整个目录和独立摘要。由目标机运营者按[双击启动说明](IpTls.md#双击启动)操作。正式服与离线预演不能共用程序目录或数据库。

### 要求双端资源和注册邮件就绪的首发

1. 组包时同时传入 `-LiveIp` 和 `-DeliveryPublicKey`。后者指向本轮客户端信任的公钥 JSON。组包器只导出公钥的模数和指数，生成受程序清单校验的 `DeliveryKey.json`。用 [DeliveryTests.ps1](../../Tools/Tests/DeliveryTests.ps1) 的 `-Package` 指向程序目录，`-Work` 指向全新隔离目录。该测试使用临时密钥和样例资源，不接触正式数据库。
2. 从同一次双端构建的完成记录取两份签名资源。按[私有目录交付顺序](IpTls.md#开放玩家前)准备独立的交付根目录。可先在本机运行 `StageHost.exe --check-delivery <交付根目录> <程序目录>\DeliveryKey.json`。该只读命令使用显式传入的公钥验证资源，无需发信凭据。正式启动只信任程序目录内的公钥。
3. 首次启动的正式库由服务端内嵌迁移建立。另行提供的 `Campaigns.Fresh.json` 只允许本批核准的五项活动原件。账号、玩家、领取记录和开发库文件不参与交付。新库在开放游戏监听之前通过本机管理页接口预览、写入和回读活动，核对未触发投递。中断时仅在本实例的待办标记有效且仍为空库时续做，已有同编号配置一旦有差异即中止。正常重启沿用后台配置。
4. 母包构建镜像同步会从 `folderAsset: yes` 恢复 Git 未保存的空资源目录。用 [UnityMirrorTests.ps1](../../Tools/Tests/UnityMirrorTests.ps1) 的 `-Project` 指向完成 Prepare 的镜像检查，仍需运行完整母包输入索引以排除普通资源缺失。

## 离线预演

此包用于在 Windows x64 上核实本机运行环境。它不注册系统服务，不写防火墙或系统证书库，不使用生产库、外发邮箱或公开下载目录。

1. 在开发机使用项目 .NET 10 环境，在仓库根目录对 `Server/Ops/StageHost/StageHost.csproj` 执行 `dotnet restore` 并指定 `--locked-mode`。以 `dotnet publish Server/Ops/StageHost/StageHost.csproj -c Release --no-restore --self-contained false -p:DebugType=None -p:DebugSymbols=false -o .artifacts/Stage/Host` 导出启动程序。
2. 使用 PowerShell 7.4 或更高版本运行 [StagePack.ps1](../../Server/Ops/StagePack.ps1)。`-RuntimeRoot` 指向含已审核的 `Dependencies.sha256`、`Runtime` 与 `MySql` 的依赖目录，`-CrtRoot` 指向 x64 的 `Microsoft.VC143.CRT`，`-ServerRoot` 指向同批 Release 的 Game 与 Admin 父目录，`-HostRoot` 指向上一步的导出目录，`-Output` 指向全新目录。更换依赖时重新审核清单、摘要与许可。当前锁定 .NET 和 ASP.NET Core 10.0.14、MySQL 8.4.13。
3. 仅压缩未启动过的输出目录。通过独立渠道核对压缩包 SHA-256，再完整解压到当前用户可写且其他普通用户不可修改的本机 NTFS 目录。`Files.sha256` 检查包内文件完整性，不能代替来源核验。启动后不要打包该目录，尤其不要外发 `StageState`。
4. 双击 `StageHost.exe`，运行时保留窗口。默认回环端口分别是 MySQL 13384、游戏 HTTPS 7728 和管理 HTTP 7729。端口被占用时退出，不接管现有服务。首次运行会在受限的 `StageState` 下初始化数据库、账号与临时回环证书，迁移两次并测试登录。出现“预演通过”后在同一台机器访问 `http://127.0.0.1:7729`，密码见 `StageState/Access.txt`。勿上传口令或数据库。
5. 在启动窗口按回车结束，检查 `StageState/Receipt.json` 中的 `Passed` 和 `Stopped`。再次启动复用数据库和管理口令。若异常中断，请先检查遗留进程和端口，保留原目录，勿覆盖解压或手动复制其他实例的数据文件。尚未完成初始化时可在新的独立目录重新预演。

仅检查文件可运行 `StageHost.exe --check`，不写入数据。自动验收用 `StageHost.exe --verify`，可附加三个互异的回环端口，顺序为数据库、游戏和后台，检查结束后自动停机。完整回归见 [StagePackTests.ps1](../../Tools/Tests/StagePackTests.ps1) 和 [StageHostTests.ps1](../../Tools/Tests/StageHostTests.ps1)，后者只对专门保留的全新测试副本运行。预演成功不代表生产地址可用。

## 正式 HTTPS 与邮件

首发使用 [Let's Encrypt 公网 IP 证书](IpTls.md)。正式发布时给 `Publish.ps1` 传入 `-AcmeTools`，按说明配置游戏服务的公网 IP、受保护的私有目录和口令。运营者确认协议并验证公网 TCP 80 可达后，以游戏服务身份执行 `renew-ip`。游戏与资源仍走 HTTPS 7728，管理页及数据库仅回环。离线预演包保持独立，不接入正式 CA。

首次上线前使用双端实际访问地址核对证书链、IP、到期时间和下载。后续自动检查并热加载，新握手切至新证书。提前接收失败及过期预警。禁止用预演自签证书、跳过校验或打开开发 HTTP 替代正式证书。

沿用已验收的 SMTP 账号时，开发机的 Windows 用户加密凭据不能直接复制到其他主机使用。通过受保护渠道在目标机重新绑定凭据，检查 STARTTLS、登录和授权测试邮箱收件。不要把授权码放进启动参数、仓库、客户端、预演包、资源目录或验收回执。

## 制作同批客户端

1. 按[打包配置](../../Tools/Content/README.md)填写本机忽略的 `UserSettings/PackageLocal.json`，关闭 `Development` 和 `DevelopmentHttp`。用 HTTPS 根地址配置 `GameApiUrl`，分别设置 `/Windows/` 与 `/AndroidEtc2/` 下的 `manifest.json` 和 `manifest.sig`。本批涉及 AOT 启动和信任边界，首次上线走 Full。
2. 从已确认的版本记录选择应用版本、内容序号和递增 Android 版本号。用 `Tools/BuildPackage.cmd -Action Plan -Platform Both -Kind Full -Texture Etc2` 检查目标。Plan 不校验实际设备、网络与签名。准备正式内容私钥、匹配的公钥 JSON、Android 发布 keystore 及其口令。先检查构建盘容量，再用同一配置执行 Build。不要复用开发签名。
3. 按[热更说明](../Development/HotUpdate.md)验签并保留两端各自的完整母包档案。核对 `Complete.json` 两个目标的 `archiveId` 相同，平台与 `baselineId` 对应各自母包。按[分发说明](../../Server/Host/Content/README.md)复制两份已验签内容至独立、只读的目录，使用最新一批的编号配置游戏服。避免混用两次单端构建。后续 Hot 沿用相同的双端发布方式。

## 部署与验证顺序

1. 用 [Publish.ps1](../../Server/Ops/Publish.ps1) 的 `-IncludeAdmin` 输出到新目录。核验 Game、Admin 与离线运行环境的摘要。区分服务程序、资源、私密设置与数据的路径。指定正式环境 Production，避免继承开发启动参数。
2. 为游戏服注入 `ConnectionStrings__MySql`，在 Game 目录执行 `dotnet AstralOath.Server.dll migrate`。核对迁移和备份后再切换运行账号。配置 `Server__BindAddress`、`Server__Port`（默认 7728）、`Server__CertificatePath`、`Server__CertificatePassword`、`Content__Root`、`BattleReplay__PresentationArchiveId` 和 `Entry__MinimumAppVersion`。配置 [SMTP](../../Server/README.md) 的主机、端口、发件人、身份和凭据，实际验证注册收信。
3. 启动游戏服，核对 `/health/live`、`/health/ready`、`/api/entry/version`。检查双端清单、签名、HEAD 和 Range 下载，逐端完成冷启动、验签、安装、重启、注册、登录、战斗、结算与回放，交叉验证历史归档。在正式配置下检查 GM、开发回显和开发邮件不可用，旧游客不能进入。
4. 按[管理页说明](../../Server/Admin/README.md)单独配置并启动 Admin，默认仅回环 7729。指定同批游戏程序集和 .NET 10 路径。使用受限目录保存单独的管理口令和审计记录。从服务器本机登录，复核卡池排期、UP 名单和活动时间。不要对外转发管理端口。
5. 本轮空库迁移提供每日任务、两套签到和六个卡池。开服奖励、新手月光自选及竞技场、骑士团、活动三项每日补偿需在正式区单独预览和审批。检查注册上下界、时区、活动编号、邮件有效期、已有发放记录及启用时间。保存已启用的活动会开始发放，避免重复导入。
6. 若启动、验签、登录或战斗失败，暂停放量。保留日志，恢复同批的服务端、资源根目录、归档编号和兼容版本门槛，复查健康与准入。数据库先核对新旧版本兼容性。发生新写入后应评估数据差异并演练恢复，不直接覆盖生产库。
