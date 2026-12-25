# 星轮誓约 · Windows 公网 IP 证书

游戏 API 和双端资源共用一个 HTTPS 监听器，默认 TCP 7728。使用 [Let's Encrypt 的短期 IP 证书](https://letsencrypt.org/2026/01/15/6day-and-ip-general-availability)，有效期 160 小时。游戏进程存活期间会自动检查续期。证书和签发账户私钥只在服务器上生成、保管。

## 双击启动

适用于含 `Start.cmd`、`PublicIp.txt` 和 `Files.sha256` 的 Windows x64 完整启动目录。旧预演目录和只含 Game、Admin 的更新目录都不能直接使用此入口。

1. 在服务器上用固定的 Windows 账号完整解压到新的受信目录，核对包的外部摘要和 `PublicIp.txt`。确认公网 TCP 80 能到达该机、端口未被占用，允许出站 HTTPS。玩家连接需要公网 TCP 7728。管理页 7729 和独立 MySQL 13384 仅在回环地址监听，请勿对公网开放。脚本不会改动防火墙。
2. 双击 `Start.cmd`。首次使用时核对 IP，阅读 [Let's Encrypt 订户协议](https://letsencrypt.org/repository/)，有权同意并决定开服时输入 `Y` 回车。取消时不会申请证书。启动器按顺序检查文件与端口、申请或复用证书、初始化或识别独立数据库、迁移表结构并启动游戏服和管理页。签发失败先排查网络、时间和信任链，再双击重试，保留已有私有目录。
3. 看到“正式服务本机检查通过”后在服务器本机访问 [管理页](http://127.0.0.1:7729)。登录口令读取自 `%ProgramData%\AstralOathLive\Access.txt`。不要把口令、数据库或证书发到聊天里。控制台应一直保留，可断开远程桌面，请勿注销或直接关闭窗口。管理页进程意外退出后，启动器会单独尝试恢复管理页。
4. 需要维护时，先确认没有对局和写入，在启动窗口输入大写 `STOP` 回车，等待窗口退出。核对私有目录的 `Receipt.json` 中 `Stopped` 为 true。备份整个私有目录并保护其权限。重启服务器后需用原账号再次双击启动。更新时另解压新程序目录，保持私有目录不变。启动器检测到实例标记、数据目录或权限异常时会拒绝启动，勿删除数据重新初始化。

### 开放玩家前

私有目录为 `%ProgramData%\AstralOathLive`，通常在 C 盘。由启动器创建并限制访问。首发包含 `DeliveryKey.json` 时，签发成功后保留窗口，在等待提示期间完成下列交付。等待最长 24 小时，可按 Esc 取消。后续更新在停服后进行。程序目录中不要添加任何文件。

- 注册邮件使用该目录的 `Smtp.json`，格式为 `{"From":"发件人QQ邮箱地址","Password":"QQ邮箱授权码"}`。使用 QQ SMTP 587 和 STARTTLS。授权码只在目标机填写，缺失时无法发送新用户注册验证码。
- 若需要导入已核准开服活动，首次初始化前将原件 `Campaigns.Fresh.json` 放在私有目录。不要放入可公开下载的 Content 目录。
- 将同一批签名资源分别放在 `Content\Windows` 与 `Content\AndroidEtc2`，都要包含 `manifest.json`、`manifest.sig` 和清单内的所有文件。两份 `ReplayIdentity.json` 的 `archiveId` 一致，母包编号各自独立。
- 含发行公钥的程序最后才放入私有目录下的 `Delivery.json`。回执字段为 `formatVersion`（1）、`contentVersion`（本批正整数资源版本）、`archiveId`（32 位小写十六进制归档号）、`fileCount`（双端清单内文件总数加两份清单和两份签名）。启动器按已签名清单逐个核对文件长度和 SHA-256，校验失败时按提示修复文件并重新双击启动。缺少回执或发信配置时不会开放注册。未携带发行公钥的旧程序允许空资源目录用于检查服务和管理页。
- 本机检查涵盖游戏健康、版本、开发入口隔离、后台静态资源和登录。正式开放前还须从外网验证证书、下载、注册、双端更新和实战。正常续期无需手动停服。

## 手工部署时的首次启用

以下为自行托管进程时的配置。使用双击入口时，启动器已经注入这些参数。

1. 使用固定公网 IPv4。确认 Windows 和 Android 的 API 与资源地址都指向该 IP 和游戏端口。核对服务器时间、系统根证书和 DNS。按 [HTTP-01 说明](https://letsencrypt.org/docs/challenge-types/) 将公网 TCP 80 直达本机 TCP 80，检查安全组、防火墙、NAT 及端口占用。仅签发工具在验证期间临时监听 80。允许出站 HTTPS。保持管理页 7729 和数据库仅本机可达。
2. 使用带有 `Game/Acme/lego.exe` 和 `Game/Acme/LICENSE` 的正式服务包，核对外部 SHA-256。不要将它合并进回环预演包。把程序放在仅受信任管理员可修改的目录。使用最终游戏服务身份，给它在单独的本机 NTFS 私有父目录中创建子目录的权限。避免将私钥放在程序、资源、备份公开目录或同步盘中。
3. 通过部署系统向游戏进程和首次签发命令注入下表配置，也可在目标机 ACL 受限的 `Game/appsettings.Production.json` 的 `Server` 节使用对应键名。其余游戏服配置沿用发布清单。先阅读 [Let's Encrypt 订户协议](https://letsencrypt.org/repository/)，仅由有权确认的运营者在接受后开启。不要将口令作为启动参数或写入发行包。

| 环境变量 | 配置值 |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `Server__BindAddress` | 本机实际监听地址，例如 `0.0.0.0`。有 NAT 时仍用本机地址 |
| `Server__Port` | `7728` |
| `Server__CertificateIp` | 客户端访问的固定公网 IPv4，仅填地址 |
| `Server__AcmeDirectory` | 例如 `C:\AstralPrivate\IpCert`，末级目录由首次签发自动创建。与游戏和资源目录分离 |
| `Server__CertificatePath` | 同一目录内的 `C:\AstralPrivate\IpCert\Live.pfx`，使用绝对路径 |
| `Server__CertificatePassword` | 目标机生成并持久保管的独立随机口令，建议 32 随机字节的十六进制表示，至少 24 个字符。日常换证沿用同一口令 |
| `Server__AcceptAcmeTerms` | 运营者接受协议后设为 `true`，默认关闭 |

4. 建议先在 Game 目录、同一运行身份与配置下执行 `dotnet AstralOath.Server.dll renew-ip`。便携包可将 `dotnet` 换成 `..\Runtime\dotnet.exe`。成功退出码为 0。此命令只检查签发和发布证书，不启动游戏或迁移数据库。首次缺证或旧证失效时，已启用自动签发的游戏程序也会在启动前尝试修复，失败则保持关闭。Windows 服务首次启动前先完成签发，避免服务控制器启动超时。
5. 首次替换旧服务程序请安排在开服前或无人对局时。正式服启动后，从外网验证 `https://公网IP:7728/health/live`、证书链、IP SAN、到期时间和资源下载。使用系统正常信任验证，勿跳过校验。最后用两端做登录与对战验收。相同 IP、端口和信任链条件下，后续换证无需重打客户端或重启服务。

## 运行与故障处理

- 后台启动时检查一次，此后每 6 小时复查。工具按 CA 续期信息和证书寿命判定是否下单。单次最长 15 分钟，失败后每 30 分钟重试。若程序长时间停机，恢复之前先运行一次 `renew-ip`。同一私有目录中的任务互斥。
- `certificates/GameIp.pfx` 是工具输出。程序校验私钥、IP、有效期、用途、完整中间证书和系统信任链后，在同一目录中原子替换 `Live.pfx`。监听器每 5 秒按内容检测变化。只有新握手切换，旧连接结束后释放原证书。拒绝损坏、错误地址及有效期回退的版本。无需停止游戏服、下载或管理页。
- 采集游戏服务日志中 `IpRenewal`、`LiveCertificate` 的告警。距到期不足 24 小时或已过期会每小时记录错误。首次失败就检查时间、工具完整性、私有目录权限、80 端口、DNS、出口和 CA 状态。修复后可再次执行 `renew-ip`，不会强制重复申请。用全新连接复核生效时间。**旧证书若已过期，客户端可能无法新建连接或重连**。
- 签发目录仅允许运行身份与 SYSTEM 访问。妥善保留 ACME 账户、私钥、PFX 和口令。不要重建目录来反复下单。原 IP 更换、路径或口令更改属于配置变更，需另行安排发布。不能将旧证书用于新 IP。
- 仅由外部运维换证时，保留 `Server__CertificateIp`、`Server__CertificatePath` 和对应口令，移除 `Server__AcmeDirectory` 与条款开关，向相同路径原子发布新 PFX 即可热加载。完全省略 IP 设置则保留历史固定证书模式。

## 组包

在开发机通过 [lego v5.10.3 官方发布页](https://github.com/go-acme/lego/releases/tag/v5.10.3)获取 Windows amd64 工具。用 `Server/Ops/Publish.ps1 -IncludeAdmin -AcmeTools <解压目录> -Output <全新目录>` 联合发布。脚本校验固定的可执行文件和许可证摘要，仅复制这两项到游戏服务端。默认构建与离线预演均不携带工具。升级版本需单独审核。
