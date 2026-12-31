# Windows 和安卓日常热更

## 涉及战斗规则和数据库的升级

[金币与神器副本更新](../../Docs/Delivery/ArtifactTrial.md)包含服务程序、规则 47 和数据库迁移。首次切换需要配套的服务端包，不能只发布客户端资源。构建和切换工具会核对 [GoldMakeup.cmd](../../Server/Ops/GoldMakeup.cmd) 与相邻脚本。启动器升级后，补偿可单独预览、执行，不依赖重新开服。

适用于同一安装包、同一战斗规则版本的客户端业务代码和可下载资源。先修复并验证，再按下面的顺序操作。玩家原来的完整资源 ZIP 可继续用于首次导入，联网后补齐差异。

## 首次启用

旧版游戏服务只在启动时建立下载索引。首次换用支持在线发布的服务程序需安排一次维护。先在远端解压匹配当前程序的升级包，运行包内的 `Check.cmd`，按原流程备份。没有进行中的对局时，在原开服窗口输入 `STOP` 退出。运行升级包的 `Apply.cmd`，等待新版开服窗口提示本机检查通过。此后使用桌面新版程序目录里的 `Start.cmd`。保留原数据目录、初始签名资源和原始回执。升级包和日常增量包分开操作。

## 发一次修复

1. 开发机双击 [Build.cmd](Build.cmd)。它会检查线上两端、自动读取下一资源号、编译双端、验签并导出增量。成功时会显示 `.artifacts/Hotfix/R版本号/R版本号Update` 的完整路径。不要复制整个工程或本机配置。
2. 通过远程桌面把这一个 `R版本号Update` 文件夹完整复制到服务器桌面。可在开服时双击里面的 `Preflight.cmd`，提前检查前版回执并校验新增的文件。此步不切换资源。
3. 保持服务和数据库运行，双击增量目录的 `Apply.cmd`。等到双端资源验签、发布和服务器确认完成。保留原开服窗口。可断开远程桌面，不要注销。
4. 开发机双击 [Check.cmd](Check.cmd)。确认两端都是预期资源号，再在客户端完全退出重开，按提示更新并重新启动，实测本次修复。公网检查仅比对双端清单、签名和回放身份。

正式服只读本机目录，不提供公网写入入口。每次发布在 `C:\ProgramData\AstralOathLive\Releases\R版本号` 组装完整目录，用 NTFS 硬链接复用相同文件。全量验签完成后，工具原子写入 `Active.txt`，服务器切换双端下载索引后写入 `Applied.txt`。仅在收到目标版本回执后才报成功。请勿手改指针、覆盖文件或删除初始目录及在用版本。过去 24 小时内被替换的版本仍可能服务旧下载。已开始的对局继续使用已加载的业务代码。

启动器会照常提示放入 Smtp.json 和资源文件。若后面已显示“验证 Windows 发行清单与签名”等信息，说明文件已经找到，无需再次复制。等到“正式服务本机检查通过”后再运行 Check.cmd。

## 遇到问题

- 检查公网时连接中断会自动补试两次。若服务仍在切换，请等到开服完成再双击 Check.cmd。版本、签名或回放身份不符时会立即停止，请核对所用批次。
- 构建失败时检查 `.artifacts/QuickPackage/Run…` 的分阶段日志。两端构建已完成、仅导出失败时，修正原因后双击 [Retry.cmd](Retry.cmd)，复用最近一次编译结果。也可以在仓库根目录用 PowerShell 7.4 以上执行 `./Tools/Hotfix/Build.ps1 -Action Export -RunRoot .artifacts/QuickPackage/Run…` 指定批次。不要复用已发出的版本号。
- 预检或切换拒绝前版时，核对线上资源号和本机原始回执。90 秒未收到回执时查看开服日志并核对公网版本。再次执行同一批次的 `Apply.cmd` 可以复核，已生效时不会重复切换。不要手改目录、伪造回执或运行旧版离线脚本。
- 在线增量包不提供降级入口。可运行 `./Tools/Hotfix/Build.ps1 -Action Check -Version 85` 核验指定的资源号。还原有问题的代码或资源后，用更高资源号发修复版。
- 战斗规则、后端接口或数据库变更需要单独安排服务端发布。改动启动器、AOT、原生插件、信任公钥或不兼容协议时按[打包手册](../../Docs/Development/HotUpdate.md)评估并重打母包。遇到输入检查不匹配先检查列出的文件，不跳过校验。

## 开发机配置

使用本仓 `.tools/powershell/pwsh.exe`、`UserSettings/PackageLocal.json`、原双端母包归档与本机签名材料。日常入口额外使用以下本机文件，不随传输目录分发。

- `UserSettings/HotfixLocal.json` 中 `HostRoot` 指向本机离线核验用的正式启动器目录，`HostDigest` 为该目录 `Files.sha256` 的小写 SHA-256，`HostFolder` 为远端桌面的原启动器文件夹名。`Reference.Windows` 和 `Reference.AndroidEtc2` 指向同盘、同母包的两份基准签名资源目录。
- `RestoreInputs` 为 true 时使用 `UserSettings/HotfixInputs/Win64` 与 `Android-ETC2` 的私有兼容档，仅允许对隔离镜像还原已审核的精确补发差异。复原后仍需通过原始输入索引和 HybridCLR 兼容检查。原构建入口默认不开启。
- 对 0.4.1 补发神器，保留母包内的 `SourceKeys.json` 和生成时的 `Config/NameMap.json`。使用兼容档逐项校验新旧哈希，只在隔离镜像恢复原编辑器生成器和测试输入。新图册由项目编辑器预先生成，热更逻辑通过序列化引用读取贴图并核对模板 ID。旧名称表未登记的 `Ef…` 文件只允许首字母与 `ef…` 不同。
- `HotUpdateBuilder` 只将 GameHome 打入母包。为兼容旧索引，仍记录编辑器设置中 BattleScene 的依赖。只有唯一差异为业务表 `ArtifactCatalog.json` 且实际启动场景、Resources 等所有原生根均无法引用它时才允许随 Yoo 交付。其他差异、原生引用和不兼容的 HybridCLR 调用仍会中止打包。战斗规则变更须随游戏服务端一起维护发布。
- `.artifacts/Hotfix/History/R版本号/Delivery.json` 必须保留已验签的原始回执，首次从已部署批次按字节复制，后续自动记录。不要重新序列化。日常工具要求正式 Windows、Android ETC2 两端，构建根和发行根分别为 `.artifacts/b`、`.artifacts/Releases`。
- 保留上一版安卓资源目录或 `.artifacts/Hotfix/Verify` 中对应签名清单的硬链接。安卓纹理检查使用 .NET 10 和仅构建机使用的 AssetsTools.NET 3.0.6，首次使用需还原此包。装备图册检查见[装备卡图](../../Docs/Delivery/GearCards.md)。
- 对齐压缩块后，UnityFS 可能包含不同长度的数据块。打包机仍先核对资源包长度与 SHA-256。遇到无法随机读取的变长块时，按索引顺序在内存中解压，再按原有规则比较纹理格式。该步骤不会改写发布文件。可用 `Tools/Tests/TextureGuardTests.ps1 -AlignedBundle <含纹理的变长块包路径>` 验证读取和损坏拦截，保留 R83、R84 时可同时传入 `-VerifyR83R84` 复测历史纹理异常。
- 可先运行 `./Tools/Hotfix/Build.ps1 -Action Plan` 检查配置和线上版本，不生成新包。完整构建仍需足够的临时空间，在同一 NTFS 卷验签后相同资源通过硬链接复用。历史交付、构建、副本和备份目录均按只读管理，不原地修改文件。
