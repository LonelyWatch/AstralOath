# 热更与强更构建

## R88 到 R89 的在线更新范围

R89 以分包调整后已发布的 R88 为基准，沿用 0.4.3 的 Windows 与 Android ETC2 母包、战斗规则 47 和对应的回放身份。以双端公网清单、签名及回放身份共六份文件核对交付回执，同版本的其他构建不能混用。只在独立构建镜像中使用原母包输入与原共享规则，保留客户端热更业务和公告。仍须通过原母包输入检查、HybridCLR 兼容检查、回放指纹核对、安卓纹理检查及双端验签。

R89 通过游戏内热更新发布，无需重新安装应用或停服。正式服按规则 47 发送复活后移除状态的事件时，客户端在起身前移除旧图标。规则 48、装备锁定单件回执、装备副本重铸材料掉落及其数据迁移由后续服务端版本交付。修正角色面部白边的内置着色器留至后续客户端安装包。不要用本地新规则服务的验收结果代替旧服兼容性验证。

发布前保留 R88 程序、数据、资源及原始回执。按[在线发布步骤](../../Tools/Hotfix/README.md)先运行增量目录中的 `Preflight.cmd`。仅在获准发布后运行 `Apply.cmd`，保持服务进程运行。收到生效回执后在开发机执行 `./Tools/Hotfix/Build.ps1 -Action Check -Version 89` 核对双端。玩家当前对局结束后重启生效。后续打包以实际生效的版本为差分参照。

## 以已发布版本生成差分

R88 的客户端启动层支持可选的 ABD1 补丁。Windows 和 Android ETC2 各自匹配上次发布的已验签版本。首次启用时使用完整母包构建，手动构建将 `-BaseBuildRun` 指向已发布版本对应的 `.artifacts/QuickPackage/Run…`，不要选一个未发布的测试包。带此参数的示例见 [Tools/Content](../../Tools/Content/README.md)。

- 在本机归档中保留上一版完整的 `Complete.json`、签名发布目录与 YooAsset 报告，以及当前母包的 `BundleBasis.json` 和对应资源。日常入口在支持差分的母包上自动按 `HotfixLocal.json` 的 `Reference` 查找已验证批次。未启用差分的旧母包保留原路径。显式指定错误平台、未通过验签、同版或缺失的参照会终止构建。只有实际发布并校验后才更新线上基准。
- 解码后的文件仍按目标签名清单校验。内容分发必须包含全部清单条目，完整导入包省略可选补丁，增量导入包仅含不能直接复用的目标文件或补丁。制作增量 ZIP 时将 `-BaseRelease` 指向对应的旧平台签名目录。使用错误的源版本仍需联网补齐差异。
- 从 R87 升级，保留旧客户端数据目录，安卓覆盖安装。新设备可使用完整资源包。安装应用本身、资源下载、ZIP 体积和服务端包大小分别统计。测试需覆盖旧缓存存在、缓存损坏、全新安装和导入中断。

## 版本公告兼容性

启动资源号、公告入口和本地激活指针读取涉及 Bootstrap 与稳定层。已有旧母包无法仅通过更换公告配置获得此界面。下一次发布需要配套构建客户端并验证新旧入口，之后只改公告内容可走配置更新。战斗规则 41 及刻印迁移需配套部署服务端。本地验收不触发正式发布。

## 最小母包覆盖安装

完整构建将目标资源版本写入 `minimumContentVersion`，`contentVersion` 仍为 0。先准备好对应的安装程序和导入包，服务端提供兼容清单后再让玩家覆盖安装。原地更新应保留应用数据。新安装目录没有激活指针时，更新器在同一应用内最多检查 32 个相邻目录，选择版本最高、低于目标且签名、身份、平台及架构通过检查的旧缓存。只复制 `yooasset/Foundation/` 下与新清单路径、长度、哈希全部一致的文件，逐项校验并独立激活。旧目录不写入、不移动、不删除，磁盘仍需容纳新版本。未命中或校验失败的文件可在线补齐。增量 ZIP 只适合持有对应旧缓存的玩家，缺失原文件时使用完整 ZIP 或联网补齐。首次安装仍需在线获取签名清单。

## 同母包日常修复

双端共用的客户端业务或资源修复见[日常热更操作](../../Tools/Hotfix/README.md)。安装支持[在线发布](../Architecture/Adr/OnlineContent.md)的正式服后，开发机运行 `Build.cmd`，只传增量文件夹。保持开服，在远端执行 `Apply.cmd`，收到生效回执后在开发机运行 `Check.cmd`。应用版本和战斗规则保持不变。撤销修复也要递增资源号。

安卓 ETC2 母包的镜像在 HybridCLR 准备、兼容检查及资源构建阶段均传入 ETC2 子目标。R83 至 R84 的两个实际资源版本中，51 张同对象纹理从 RGB24 变为 ETC2_RGB，涉及 7 个整包、113,042,225 字节。保留 R84 已使用的格式。导出时工具读取两版变更包内的 Texture2D，对同名包同一对象的格式差异中止发布。新增、删除或像素变化本身不会触发拦截。检查不覆盖改名或更换对象 ID 的情况。

## 安卓启动层修订

启动流程和 Android 插件编入 APK，仅发资源无法改变已安装客户端的校验逻辑。0.4.1 内部版本 4 沿用 R83 的标识、信任配置和缓存路径，兼容当前 R84 内容。仅在确认热更程序集引用和裁剪元数据仍匹配后才能沿用母包。日常增量构建继续使用原始母包输入。覆盖安装和验证步骤见[上线检查](../Delivery/ShipPrep.md)。

## 本机源码联调

Windows Editor 的 [工作区模式](../../Tools/LocalPlay/README.md#工作区联调) 从工程本身读资源，使用同版本的独立开发服务，不挂载旧测试包。没有对应的签名版本或热更下载。下列发行记录不表示当前源码已发布。

## 共享带宽下的启动与分发

以下变更需重建双端母包。R82 的入口探测仍为单次 3 秒，资源清单仍为 30 秒总时限。新版[远程探测](../../Assets/Game/Bootstrap/README.md)单次最多 8 秒，临时错误只重试一次。清单和签名同时请求，各自有 30 秒空闲时限，含重试最多两分钟。单个资源文件仍以 60 秒无进度为超时条件。资源 HTTP 客户端的响应头时限为 20 秒。

清单、签名和文件 GET 遇传输中断或 408、502、503、504 时最多尝试三次，分别等待 250、500 毫秒。文件按落盘长度请求 Range，检查分段边界，服务端返回完整 200 时重新写入。下载最多两路，复用本地旧文件仍串行。错误签名、哈希不符、越界分段、磁盘失败及用户取消不会触发网络重试。验证慢速传输可给 `Tests/Content` 测试程序传入 `--slow-content`。

下载吞吐受所有玩家共享的公网出口限制。要将下载流量移出游戏服，保持 `GameApiUrl`，将双端资源、清单和签名按目录发布到独立的 HTTPS 静态存储，验证每端的 GET 和 Range 后按下表修改母包资源地址。先发布载荷，再发布清单与签名，保留旧客户端原下载路径。客户端不跟随 HTTP 重定向。不要从已签名清单里直接删除回放包。

## 正式双端共用游戏服

首次发布 Windows x64 和 Android ARM64 ETC2 时，两端都要做 `Full`。在 Unity **Tools → 打包工具** 中填写“正式游戏 API 根地址”，或在本机 `UserSettings/PackageLocal.json` 顶层填写 `GameApiUrl`。正式包将 `Development` 和 `DevelopmentHttp` 都设为 `false`。已有本机配置不会被 `-Action Init` 覆盖，缺少字段时需自行补齐。

同一游戏服同时支持两端时，初次强更和以后热更均用一次 `-Platform Both`。两端的 `Complete.json` 目标条目必须给出同一个 `archiveId`，将它配置到游戏服的 `BattleReplay__PresentationArchiveId`。各自的 `baselineId`、签名和资源目录保持独立。R83 起编号由战斗规则指纹决定。升级时无需维护旧回放资源。参见[归档决策](../Architecture/Adr/PlatformArchives.md)和[双端上线检查](../Delivery/ShipPrep.md)。

### 本地 ZIP 分发

0.4.1 包含新的 AOT 文件选择和导入流程，Android 增加原生 ZIP 接收入口。旧母包须先升级。使用 [ResourceZip.ps1](../../Tools/Content/README.md) 分别导出 Windows、AndroidEtc2 对应的已签名资源 ZIP，归档根目录直接包含清单与签名。网盘只分发客户端和各自的资源 ZIP，另附文件 SHA-256，禁止上传签名私钥、构建目录或服务器配置。

兼容旧包导入和 Android 可调整窗口均在启动层实现，需要更新相应平台的客户端才能使用。在线目标仍须满足客户端、协议、资源下限、签名与防回滚检查。选择来源 ZIP 时允许同平台、不同资源版本或不同母包的已签名完整包、增量包。来源包只提供经过逐文件校验的内容，不能替换当前目标或激活旧版。

先安装或解压客户端，保留资源 ZIP 原样。联网启动，选择“导入本地资源包”。安卓可从文件管理器选择用游戏打开 ZIP。完成后如仍有缺失，按提示选择下一个包或确认剩余下载量。完成安装后退出重开才会激活新代码。

下表以同一台游戏服的 HTTPS 7728 端口为例。**`game.example.invalid` 是不可用的占位符**，请统一替换为两端都能访问且与服务证书匹配的域名。

| 本机配置字段 | 地址示例 |
| --- | --- |
| `GameApiUrl` | `https://game.example.invalid:7728` |
| `Windows.ManifestUrl` | `https://game.example.invalid:7728/Windows/manifest.json` |
| `Windows.SignatureUrl` | `https://game.example.invalid:7728/Windows/manifest.sig` |
| `AndroidEtc2.ManifestUrl` | `https://game.example.invalid:7728/AndroidEtc2/manifest.json` |
| `AndroidEtc2.SignatureUrl` | `https://game.example.invalid:7728/AndroidEtc2/manifest.sig` |

正式地址均要求 HTTPS，拒绝回环地址、未指定地址、`.invalid` 占位主机、用户凭据、查询参数和片段。`GameApiUrl` 仅含协议、主机和可选端口，末尾的 `/` 会被规范化，不能附加 `/api` 或资源目录。构建脚本通过 `ASTRAL_GAME_API_URL` 将它传给 Unity，正式强更时写入启动场景的构建副本。下载清单和签名则按平台分别写入母包。

游戏服通过 `Server__Port=7728`、可达的 `Server__BindAddress` 和匹配域名的 `Server__CertificatePath` 配置 HTTPS。将 `Content__Root` 指向独立的只读发布绝对目录，与服务安装目录和应用内容根目录互不包含。按本轮 `Complete.json` 中的 `targets[].release` 复制各端已验签目录的**内容**，保留清单中的相对路径。下例中的 `Windows/` 和 `AndroidEtc2/` 应直接包含清单，不能再套一层构建目录。

```text
<Content__Root>/
  Windows/       manifest.json  manifest.sig  ReplayIdentity.json  yooasset/
  AndroidEtc2/   manifest.json  manifest.sig  ReplayIdentity.json  yooasset/
```

构建变体 `Win64` 对应 `Windows/`，`Android-ETC2` 对应 `AndroidEtc2/`，路径大小写必须一致。游戏服启动时建立下载索引。更新时先准备完整的新目录，切换配置并重启，保留上一份目录以便回滚。未设置 `Content__Root` 时只启动游戏 API 不会开启资源下载。详见[游戏服只读资源分发](../../Server/Host/Content/README.md)和[服务端配置](Server.md)。

## Windows 测试母包 0.3.1 与资源 80

2026-12-19 基于 `d12cf5935` 构建了新的 Windows x64 母包，签名资源 80 已在独立测试环境完成首次安装和重开。原开发服务与此前的资源 73 保持原样。入口、配对标识和核验记录见[交付说明](../Delivery/Package80.md)。

## 历史 Windows 发行资源 73

2026-12-12以资源72的App0.3.0母包`c18025ecb0d3497dabee97db3d285dc2`完成兼容签名Hot73，新归档`154d2b9d8dde4ee2a503e38be96dfe41`，补副本备战漏收集的`monster/art`。6097原生输入一致、正式兼容检查／构建、最终资源闭包、签名及独立验签通过。本机原`PackageDec12/Launcher/StartR72.cmd`已接入资源73，保留原32文件客户端与母包Delivery72，当前signed73单独核验；原ZIP不改写，客户端按提示退出重开后才激活新程序集。

API与Feed已实际重启更新PresentationArchiveId，数据库未停或迁移。完整启动校验链通过，实际备战画面待用户更新后确认；不将Editor夹具或bundle完整性称为Native玩法／音画通过。只使用母包原运行时源码及本次生成的collector数据，不绕过AOT输入门禁，也不把新Editor作者源码冒充母包来源。详细组合、SHA及边界见[修复记录](../Delivery/DungeonReadyFix.md)。

## Windows母包：0.3.0／资源72

2026-12-12已构建并独立签名验证新的Windows最小母包`c18025ecb0d3497dabee97db3d285dc2`，资源72／回放归档`bf0b30c63d5e4ecab2f90d8bf83e8db3`，覆盖下方旧R70所缺AOT接口。本机服务配对、账号HTTP与Native冷／暖烟测通过；正常可见窗口被Windows防火墙提示阻挡，未替用户操作安全设置，不称完整账号UI或视听通过。Android不在本次发行内。

本机使用`.artifacts/PackageDec12/Launcher/StartR72.cmd`；客户端ZIP位于`.artifacts/windows-r72/AstralOathR72.zip`，不内置服务或密码。完整来源、身份、玩家克隆库边界及未验项见[交付记录](../Delivery/Package72.md)。下面历史条目保留各次源码验收时的状态，不替代本次实际发行记录。

## 共用队伍图集的唯一构建归属

UI图集按V2用途文件夹收集。共用队伍组保留预制与图集原公开地址，图集显式使用`UiAtlasPackRule`和对应bundle；自动`UiAtlasDependencies`验证唯一正确的显式owner后只补同包成员，不重复登记图集。资源迁移后已空的旧图集保留资产和GUID，自动组跳过空图集。真实Yoo构建图回归同时核对完整地址、同步幂等、精灵同包及普通消费者依赖，不能以丢失地址或只检查物理路径解决构建问题。

## 副本原怪物材质来源变更

原首领遮罩通过稳定Core新增的 `SkeletonPlayerSource` 材质模板构造及 `TemplateMaterial` 属性交给骨骼播放器。旧构造保留，但本轮业务代码已调用新公共入口，旧R70母包不包含该AOT能力；下一次发行须构建同源最小强更母包，再生成配套签名资源及服务端规则29。现用服务、玩家库和已分发包不会随源码提交自动更新。本轮不执行打包、签名分发、部署或现用库迁移，来源／画面及未验边界见[副本重做](../Delivery/DungeonRedo.md)。

## 登录启动层变更

网络前置检查、资源后账号表单、平台加密记忆和主动选服按钮归稳定 Bootstrap，新增 LoginMemory／LoginCipher／LoginStore 及三个 Resources 图片。下一次分发必须构建同源最小强更母包，再生成配套签名资源；不能将这些类型直接作为 R70 的普通业务热更。Android 的 Keystore 与 no-backup 目录必须在设备验证，Windows DPAPI 的 Editor 通过不代替 IL2CPP 验收。本轮按用户要求不打包或切换服务，[源码验收](../Delivery/LoginFlow.md)与现有发行分别记录。

## Unity 菜单打包（推荐）

正式客户端使用“星轮誓约”作为产品名。Windows 输出 `星轮誓约.exe` 和配套的 `星轮誓约_Data`，Android 输出 `星轮誓约.apk`。导出时保持构建产物原名，运行目录与可执行文件须成对分发。热更检查可读取已归档的 `AstralOath_Data/ScriptingAssemblies.json`，无需改名或重建历史归档。CharacterLab 和战斗压测工具保留独立文件名。

系统图标使用用户提供的艾蕾娜皮肤头像 [ElenaIcon.png](../../Assets/Game/Editor/ElenaIcon.png)，对应 `face/c1091_s01_s.png`。原图为 112 × 112 的透明圆形头像，使用完整画布居中，保留原始颜色和透明边缘。图标在 Unity 构建时按平台尺寸缩放，独立于游戏 UI 图集。程序名和图标随完整母包生效，单独更新热更资源无法替换已安装程序的图标。

Windows 以产品名区分本机设置和缓存。旧版升级后可能需要重新登录、调整音量及下载资源。新版本不搬移旧凭据或改写旧版缓存，游戏进度仍由账号所在服务保存。

在 Unity 点击 **Tools → 打包工具**；原 **Tools → 构建设置** 也打开同一个窗口。

1. 选择 Windows、Android 或两端，再选择热更包／强更包，填写版本号。
2. 首次展开“下载地址与签名设置”，填写正式游戏 API 根地址和各平台的资源地址，选择内容签名密钥。选择私钥时，若同目录已有 `public.json`，窗口会自动带入。Android 正式强更还需选择 APK keystore，填写别名和口令。窗口会记住非秘密参数，并自动识别 Unity 路径。
3. 点击“开始打包”。窗口显示执行状态与日志，完成后可直接打开客户端输出和签名资源目录。

后台仍使用下方同一 `BuildPackage.ps1`，包含隔离工程、母包兼容、构建、独立签名与验签，不绕过任何检查。成功后重新读取脚本回填的母包及下一资源版本；Windows／Android／纹理变体配置分别保存。错误会显示在窗口，缺失设置可直接展开补齐；工程名、输出路径及母包目录也可在窗口修改。

参数写入不入库的 `UserSettings/PackageLocal.json`；口令只保留在本次窗口内存，并仅传给自己的子进程环境，关闭后清空。打包期间不可重复启动；取消、关闭窗口、脚本重载或退出 Unity 会清理本次子进程树，不停止其他 Unity。为避免重载取消，打包时不要修改脚本。菜单不执行部署、数据库迁移或服务切换；本轮窗口验收没有实际打发行包，见[窗口记录](../Delivery/PackageWindow.md)。

## 一键打包：Windows 与 Android

入口为 `Tools/BuildPackage.cmd`，亦可使用项目 PowerShell 7 执行同名 `.ps1`。`Full` 生成最小母包与配套签名资源，`Hot` 只生成同平台、同 Android 纹理变体、同母包的签名更新。它们串联隔离准备、固定 HybridCLR 检查／首次安装、兼容检查、构建、独立签名和验签，不切换服务或部署。

首次在仓库根运行 `Tools/BuildPackage.cmd -Action Init`，编辑不入库的 `UserSettings/PackageLocal.json`。确认 Unity 安装位置、内容私钥及公钥 JSON、应用与资源版本，并按[正式双端共用游戏服](#正式双端共用游戏服)填写顶层游戏地址和各端清单、签名地址。相对文件路径统一从仓库根解析。

仅供开发演练时，可以用下列命令创建开发密钥。对已有母包发布热更须继续使用原密钥。

```powershell
.tools/powershell/pwsh.exe -NoProfile -File Tools/Content/Release.ps1 `
  -Action NewDevKey -Key .artifacts/Keys/Content
```

`SigningKey` 填内容签名私钥 PEM 路径，`ContentPublicKey` 填对应的 `public.json` 路径，`public.pem` 供独立验签。正式发布使用专用且已备份的 RSA 密钥对，至少 2048 位。内容签名、Android APK 签名和服务端 HTTPS 证书分别管理。私钥、APK keystore、证书口令及本机配置均不得提交、装入客户端或放入下载目录。

先在本机配置中确认新的应用版本、资源版本和 Android versionCode。下列命令按需选择，正式 Android 强更需先准备下方的签名参数。

```powershell
Tools/BuildPackage.cmd -Platform Both -Texture Etc2 -Kind Full
Tools/BuildPackage.cmd -Platform Windows -Kind Full
Tools/BuildPackage.cmd -Platform Android -Texture Etc2 -Kind Full
Tools/BuildPackage.cmd -Platform Windows -Kind Hot
Tools/BuildPackage.cmd -Platform Android -Texture Etc2 -Kind Hot
```

直接双击 CMD 会选择平台和包类型。Android 默认 `-Texture Etc2`，可选 `Astc`；两种纹理变体必须分别保存母包、资源与下载地址，不能交叉热更。`Both` 按 Windows、Android 顺序串行执行。仅查看计划、不启动 Unity、不读私钥、不生成包：

```powershell
Tools/BuildPackage.cmd -Action Plan -Platform Both -Texture Etc2 -Kind Full
```

正式母包须完整保留 `BaselinePath` 指向的构建目录。每端 `Full` 都会写入 `PlayerInputs.json`（稳定输入）、`PlayerTrust.json`（内容公钥）和 `PlayerEndpoint.json`（布尔值 `development` 与规范化的 `gameApiUrl`）。正式 `Hot` 在计划阶段核对环境和游戏地址，构建时还会检查稳定输入与受信任公钥。旧正式母包缺少这些记录、切换环境、更换游戏地址或内容公钥、改变稳定 AOT 输入时，必须重新执行 `Full`。不要手填或复制另一端的记录。改变母包内置的清单或签名 URL 也需新母包，`Hot` 不会改写已安装客户端的下载地址。

`ContentVersion` 是资源版本，整轮成功后自动加一；热更保持母包 `AppVersion`。新强更应明确提高应用版本；Android 新 APK 的 `AndroidVersionCode` 必须大于已安装／发布版本，该值不由脚本猜测。失败不推进本机版本或母包，已成功端的产物和进度保留。脚本不查询线上版本，不能据本机计数断言高于全部已发布内容。

## Android 环境与签名

安装对应 Unity 的 Android Build Support、SDK／NDK／OpenJDK；Windows 需要 IL2CPP 和相应 C++ 工具。首次导入与固定 HybridCLR 安装较慢，后续复用每个平台自己的 Library。入口不会关闭用户 Unity；若自己的打包工程已打开，会拒绝写入。

当前输出为 ARM64、最低 API 29 的 APK，**不生成商店 AAB**。内容 RSA 和 APK keystore 是独立身份：前者验证下载资源，后者决定 APK 能否覆盖安装。正式 APK 须提供四个当前进程环境变量，密码不放参数或 JSON：

```powershell
$env:ASTRAL_ANDROID_KEYSTORE = (Resolve-Path .artifacts/Keys/Android/Release.keystore).Path
$env:ASTRAL_ANDROID_ALIAS = 'AstralOath'
$env:ASTRAL_ANDROID_STORE_PASS = [pscredential]::new('unused', (Read-Host 'Keystore password' -AsSecureString)).GetNetworkCredential().Password
$env:ASTRAL_ANDROID_ALIAS_PASS = [pscredential]::new('unused', (Read-Host 'Alias password' -AsSecureString)).GetNetworkCredential().Password
try {
  .tools/powershell/pwsh.exe -NoProfile -File Tools/BuildPackage.ps1 -Platform Android -Kind Full
} finally {
  Remove-Item Env:ASTRAL_ANDROID_STORE_PASS,Env:ASTRAL_ANDROID_ALIAS_PASS -ErrorAction SilentlyContinue
}
```

首次没有 keystore，可在 Unity `Player Settings > Publishing Settings > Keystore Manager` 创建并安全备份，再填路径／别名。已有正式 APK 不能换新 keystore 覆盖升级。`Development=true` 且四变量全部未设置时允许 Unity debug 签名；部分设置会报错，正式配置不允许静默降为 debug。

Android 上的 `127.0.0.1` 指设备自身。正式 URL 使用设备可达的 HTTPS；USB 本机演练可显式开启 `Development`／`DevelopmentHttp`，再用 `adb reverse tcp:<端口> tcp:<端口>` 转发所需服务。设备安装、签名证书连续性和真实冷启动仍须分别验收，不能以 Editor 通过替代。

## 产物、失败与发布边界

- 母包及完整构建：`OutputRoot`，默认 `.artifacts/b`。须保存 `stripped-aot`、完成收据和输入记录；只留安装包不足以后续热更。
- 签名资源：`ReleaseRoot`，默认 `.artifacts/Releases`，每次新目录。契约 2 只分发 Foundation 和回放身份。
- 每轮计划、日志、进度及成功 `Complete.json`／失败 `Failed.json`：`.artifacts/QuickPackage/Run<标识>`。成功 Full 另导出 `Win64Client` 与 ZIP，或 Android Client APK，不把多 GB 业务资源塞进最小客户端。

母包稳定输入检查补充 AOT 实现变化的检测，范围和保守边界见 `Tools/Content/PlayerInputs.ps1`，不替代 HybridCLR 兼容检查或目标 Player 演练。独立签名在 Unity 退出后运行，避免旧内置签名固定 300 秒的限时。失败保留当前日志；只认本轮唯一 `ASTRAL_BUILD_OK`，不扫描“最新目录”拼接结果，也不自动绕过校验或改为另一包类型。

脚本构建**当前工作区的隔离副本**，包括未提交改动；正式发包应先整理并确认输入，不能将副本称作纯提交树。完成后按各端执行冷安装、登录、关键玩法、下载热更、退出后下一进程重开。打包不等于分发：本入口不改 `minClientVersion`、不推送内容源、不迁移数据库或安装服务。

保留母包归档的原始名称，包括 `player-baseline.json`、`baseline.complete.json`、`package.complete.json`、`stripped-aot`、`PlayerInputs.json`、`PlayerTrust.json` 和 `PlayerEndpoint.json`。保留构建变体 `Win64`、`Android-ASTC`、`Android-ETC2` 以及带完整 GUID 的运行和版本目录。所有本机输出路径仍须 ASCII。

## 服务端：独立生成发布目录

如果“双端”指客户端与服务端，服务端已有独立入口，不需要 Unity：

```powershell
.tools/powershell/pwsh.exe -NoProfile -File Server/Ops/Publish.ps1 `
  -Dotnet .tools/dotnet/dotnet.exe -Output .artifacts/ServerRelease/NewVersion
```

使用新的 ASCII 输出目录，同目录重复发布会拒绝覆盖。此入口仅锁定恢复与 Release 发布；目标机 Runtime、受保护配置、数据库备份／迁移及服务切换按[服务端手册](Server.md)执行。共享 Battle 权威规则改变时，必须同源独立发布服务端，客户端热更不能替代它。

## 2026-12-10 Windows 默认尺寸与等比窗口

PlayerSettings 默认客户区调整为 2348×1320，保留可调整窗口与全屏切换。稳定 Bootstrap 新增 `PcWindow`／`WindowsAspect`，限定窗口模式为 587:330，默认尺寸超过工作区时等比缩小；全屏不锁比例。配置与 Win32 消息处理必须随新同源母包分发，不能以普通业务热更向 R70 启用。本轮仅源码、Unity EditMode、实际 Win32 自有窗口和 IL2CPP 条件分支编译验证，未构建／签名／分发 Player；完整 Unity Player 的 Alt+Enter 时序、人工拖动与跨屏 DPI 待新母包验收。[窗口验收](../Delivery/PcWindow.md)

## 2026-12-10 角色美术索引边界

Foundation 保持 CharacterPresentation 的 AOT 归属；本轮新增 CharacterUiArt、CharacterArtBinding、CharacterThumbGroup 和 CharacterSkeletonArt 定义，需要新同源母包。已核 R70 对应母包 ed2b040191a8426f9b3bce1d7aa74716 的真实裁剪 CP DLL，22 条 TypeDef 不含新增类型；Foundation 的 11 个热更程序集不含 CP。仅把 CP 加入热更名单还会留下旧 AOT CharacterLab 对 CP 的静态引用，因此本轮不扩大程序集归属。Editor 验证不能证明 R70 兼容，也不代替新母包裁剪与原生冷启动；当前未构建、未签名、未分发新母包。维护方式见[角色美术](HeroArt.md)。

## 2026-12-10 预览语音初始化边界

召唤实时技能预览使用 Bootstrap 的新增带随机种子的音频初始化重载，旧重载保留，但新调用需要同源 AOT 母包。通用下拉和步进位于 `Common/HotUI` 的热更程序集；不得仅按命名空间推断 AOT 归属。本轮按用户要求不打包、不分发，现有 R70 不包含这次语音与 UI 修订。

## 2026-12-09 Windows 0.2.2／资源 70 已签名，原生待验

本轮稳定层摘要、延迟提示与通用 GM Card 字段改变 AOT，版本同步升到 0.2.2。源码 `0f90c2821156a7f46a3ce240da268fd9b2441932` 已在实际 `.artifacts/UnityRankProbe` 从同一冻结输入完成内部内容 69 最小母包及资源 70，两次真实 Unity 均退出 0。母包基线 `ed2b040191a8426f9b3bce1d7aa74716`、已签 Hot 归档 `7e6e5b2ed2df43c481bc9824ef719bb6`；来源审计核对 80 份 AOT、58 个实际图集及七项明确批准的派生差异，未将这些差异称为逐字不变。只有最终验签并完成原生安装验收后的 70 才可记为分发，内部构建 69 不作为已分发资源。[实际构建与待验边界](../Delivery/Dec9Fixes.md)。

现有玩家库、UID、口令与 SMTP 沿用。DPAPI备份、独立克隆及原库051实际应用／幂等复跑通过，旧79业务表全值与49条历史记录保持，只新增空解锁表；普通启动只核已应用迁移，不初始化或迁移数据。正常签名和独立Verify实际通过，资源70为1,043文件／7,462,521,434字节；ZIP34项／70,967,438字节，客户端32文件及解压逐SHA通过。同源7728／5399已激活，正式EnsureServices已从实际停止状态恢复同data进程并通过配对复验。Native70冷／暖与43→44组合流程仍待完成，不能以构建、验签或服务配对代替原生安装验收。用户已取消关机，完成后保留配套服务。[本轮签名](../../.artifacts/Dec9Delivery/SignedReceipt.json)、[客户端ZIP身份](../../.artifacts/windows-r70/Delivery.json)、[剩余验收](../Delivery/Dec9Fixes.md)。

## 2026-12-09 Windows 摘要和启动提示边界

本轮 Windows 摘要改用系统 BCrypt，稳定启动页增加 350 ms 提示门槛；它们都改变 AOT 输入，最终交付需新母包，不能以 R67 普通业务热更声称已生效。资源摘要仍逐项验证 RSA、路径、树、尺寸及 SHA；同源 Mono 1043 文件的完整检查由约 42.88 秒变为 4.13 秒，原生整启动尚须分开测量。见[摘要决策](../Architecture/Adr/WindowsContentHash.md)。

R67 已完成签名、普通 Windows 冷安装和重开，用户确认账号进入主页。1043 文件、归档 `18088aefe2db47279f8e60bfa281d41d`、母包 `77caa9a99b8b4e9f996f58a928c17c67`；冷安装 181.81 秒、暖重开 35.91 秒为进程总口径。签名及 ZIP 身份见 `.artifacts/PackageR67/SignedReceipt.json` 和 `.artifacts/windows-r67/Delivery.json`。下文 R67 构建计划中的待验说明为当时状态，当前以上述实际回执为准。

升级动画的原生空引用需在原 R67 AOT 下用单独可信热更诊断，不能只换母包后便认定根因。诊断工程须固定实际构建来源、独立代码叠加与完整签名流程，不手换 DLL 或载荷；测试不得访问账号／奖励接口。后续诊断、修复与最终发行版本分别记录。

## 2026-12-08 Windows 0.2.1 与资源 67 构建

本轮打包目标为 App 0.2.1 / R67。相对 R66，稳定 Core / Skeletons 新增骨骼矩阵、材质所有权及排序接口，shader 增加 `_PresentationTint`，Bootstrap 的账号准入和 Common 的 GM 布局亦改变 AOT 合同，因此构建新的 Windows x64 最小母包及同源签名内容。应用版本同步修改 `ProjectSettings/ProjectSettings.asset`，不只改变标题文字。

构建输入固定为本轮版本提交，使用独立 `UnityPackB06` 的增量缓存。原有六份未提交字体、材质及导入配置从提交对象取对应输入，保持用户工作区不动；签名的 `SourceRoot` 指向实际构建副本。游戏 API 计划沿用本任务 7728 的独立账号库，签名源使用 5399，保留三个已验证账号，邮件授权码不进入客户端包。构建、验签、冷安装、账号进入及重开结果待实际完成后更新，不把本段计划当作已分发。

实际 Native 构建已退出 0，2131 份代码输入逐字节一致，80 份裁剪 AOT 归档完整。首次独立签名被旧的本机报告 8 MiB 上限拒绝：R66 Foundation 报告 8,172,905 字节，R67 为 8,705,340 字节；新增角色使资源数正常增长，原报告不做删减或重写。工具仅将本机 `.report` 上限调整为 16 MiB，保留最多 4093 个 Bundle、包身份、依赖、来源和载荷哈希校验；来源索引／审计仍为 8 MiB，签名清单仍为 1 MiB。[工具边界](../../Tools/Content/README.md)。真实 RED 后，完整 ReleaseSmoke 及七项新增边界通过，[原报告哈希保持](../../.artifacts/PackageR67/ReportLimit/Completion.json)。该修订不改变已生成的母包或资源字节；签名及原生安装结果另记。

## 源 CFX 渲染合同

骨骼矩阵、材质所有权及 `SourceLayerOrder` 的可选外部排序接口属于 Core / Skeletons 的 AOT 能力；配套骨骼 shader 增加默认白色的 `_PresentationTint` 合同。这些变化需要新母包，不能只将新业务程序集分发给旧母包。发包时重新冻结对应平台的裁剪 AOT 归档、shader 与资源依赖，再分别验证原生冷启动和实际演出。[排序与所有权决策](../Architecture/Adr/SourceCfxLayer.md)

## 2026-12-07 Windows 资源 66 最小母包

`fffd440c` 构建 Windows x64 App 0.2.0 新母包 `d9bdbacde82d44c6bb5045eaf6a211dd`，可信源为本机 5398，游戏 API 为 7863。Unity 实际构建退出 0。R66 签名载荷逐文件校验通过，ZIP 的 CRC 和成员 SHA-256 已核对。Windows 桌面首次安装约 174 秒，暖重开约 33 秒，两个进程均报告资源 66 且退出 0。R65 和以前的母包须使用 R66 新客户端来启用此次 AOT 修复。[构建日志](../../.artifacts/PackageR66/Windows.log) · [签名回执](../../.artifacts/PackageR66/SignedReceipt.json) · [Windows 启动](../../.artifacts/PackageR66/NativeSmoke.json)

## 2026-12-06 历史回放初次下载的磁盘检查

资源 65 的 Windows 实机可开战，已验签的历史内容可由回放业务读取。冷缓存下载在检查暂存目录可用空间时触发 IL2CPP `DriveInfo.GetDriveFormat` 不支持。启动层已有 Windows `GetDiskFreeSpaceExW` 和 Android 主线程 `StatFs`。新增注入将同一平台实现用于实际的归档暂存目录，保持签名校验、剩余空间保留和缓存重用。因为启动程序集和 Shared 内容安装代码属于稳定 AOT，Windows 需要新的母包。构建验证与原生冷回放分开记录。[Windows 冷缓存错误](../../.artifacts/R65h/ReplayCheck.json) · [签名下载红绿结果](../../.artifacts/HistoricalReplay/NativeDiskSpace/Green.log)

## 2026-12-06 战斗回放资源兼容

资源 64 已采用读取早期同平台表现合同的 Windows 母包 `54df42a58bdc453f84decb53ab8a9360`。旧数字贴图和重复技能源副本的修复位于热更业务程序集，下一版构建沿用这一母包。验收覆盖旧磁带引用的独立签名资源、旧归档实际结局和升级后新战斗，维修用的签名源与游戏 API 同时核对归档身份与战斗配表。[本机版本配对](../Delivery/EditorServerFix.md#版本配对复验)

`3a257d6c` 的 Windows `HotWindows` 构建针对该母包完成。资源 65 的归档、签名和载荷校验通过。交付 ZIP 中 33 个客户端文件的 SHA-256 与 R64 母包清单一致，ZIP 总计 35 项。从 R63 进入此配对环境应使用 R65 包内客户端；已装 R64 母包可以升级资源。签名发布保留 R62 存档源。[Unity 构建日志](../../.artifacts/PackageR65/HotWindows.log) · [签名校验](../../.artifacts/PackageR65/SignedReceipt.json) · [客户端 ZIP](../../.artifacts/windows-r65/Delivery.json)

## 2026-12-06 Windows 资源 63

启动页和英雄背包的稳定程序集绑定发生变化，本次使用新的 Windows x64 IL2CPP 最小母包。构建冻结于 `459aa331`，核对 34,167 个源文件和 80 份裁剪 AOT 程序集。实际 Foundation 清单包含 58 份 UI 图集对应的包。Unity 构建退出 0，独立签名与 RSA、逐文件校验通过。资源 63 共 1,010 个文件、6,840,671,077 字节，签名清单 SHA-256 为 `8ed1ac53917316b8e7d0cbba5acc337a807ab907740f4c1881137733e94b709f`。

最小客户端 ZIP 共 71,021,620 字节，CRC 和每个成员的 SHA-256 已核对。普通 Windows Explorer 进程中的冷启动约 179 秒，重开约 35 秒，两次均激活资源 63、退出 0，重开沿用已确认的版本指针。工具环境直接启动的存储路径异常，以及桌面监视脚本读取退出状态的差异均保留原始记录，实际 Player 结果由两个日志和桌面子进程回执共同确认。自动验证覆盖首次下载安装、业务程序集加载和重开。实际登录、召唤、人工重启交互和音效留待对应业务验收。本机分发版本的源入口、ZIP 和校验记录见 [交付回执](../../.artifacts/PackageR63/Completion.json)。

2026-12-06 回放归档继续使用共享内容路径守卫。独立 Content 验证及归档回归覆盖路径边界、锁等待取消、签名密钥归属和目录清理。源码进入下一次母包兼容性检查，正式签名包及部署仍待执行。

## 2026-12-06 业务界面资源整理

Foundation 构建把每份 UI Sprite Atlas 和其精灵源资源分到同一个依赖包。页面原有的 Sprite 引用据此带入 YooAsset 资源级依赖，无需在业务代码里额外预载。合成素材 Windows Player 实验检查了隐式、单独及共同收集；未加载单独图集时页内贴图空白，共同收集时普通 AssetBundle 加载得到 packed Sprite。

## 2026-12-05 最小客户端与资源62交付

新App0.2.0最小母包已完成Native构建，baseline a7c5a0ecc8ea45abb63d62d37cf9815e，最终资源62已签名及逐文件验证。冷启动首次下载/登录/召唤、五尺寸和退出重开均实际通过，healthy62；压缩包CRC和重新解压SHA通过。入口.artifacts/windows-r62/StartR62.cmd；ZIP约67.7MiB，客户端约172.6MiB，首次资源约5.67GiB。旧R59不兼容本轮AOT/Common变化，需更换母包。

Hot62原Unity任务在300秒签名步骤exit1，随后用原完整payload/provenance及实际SourceRoot独立续签和Verify均exit0，分别保留结果。人工标题点击、重启确认窗、试听和重开流量字节未验证；原库及旧入口保留，仅新clone供本机测试。B06后暂停、不关机。精确身份、失败记录与路径见[交付记录](../Delivery/WindowsR61.md)。


## 2026-12-05 本轮源码边界

本轮增加Common卡片实例profile、共用数量/弹板及绑定合同，打包时须核对AOT母包兼容性；不得把Editor11地址加载成功当作已签名下载或沿旧R59母包直接分发。当前未构建、安装或切换Player。

独立提交树的两条Archive目录临时占用失败促成最小通用修复：仅Windows5/32/33、1秒/50毫秒有界重试与每次路径复验，前向可取消，rollback/cleanup不随取消遗留目录；源、签名和哈希检验不改，超时永久失败不吞。纯修复与旧路径防护WIP分开入索引。[本轮证据与准确边界](../Delivery/CommerceSpectate.md)

内容门禁另复现Windows File.Replace1175。最小修复复用StateFileReplace的同目录、1MiB上限、源/目标SHA不变、1秒预算与取消检查，状态指针/日志仅替换调用；不通过删除后移动破坏原子提交，也不把旧更新器路径重构整组混入。

本轮Shared.Updates/AOT与Common稳定边界变更尚未构建新母包、IL2CPP或签名包，不能作为兼容旧母包的业务热更直接分发。状态替换只对Windows1175小文件同目录身份作有界恢复；Content及Editor验证不等于目标Player或真实更新分发验收。


## 应用版本与内容版本

应用版本以 `ProjectSettings/ProjectSettings.asset` 的 `bundleVersion` 为编辑入口。构建窗口默认和本机设置加载均取该值，窗口保存应用版本同步写回；CLI 的 `-AppVersion` 可显式覆盖单次构建。标题页读取实际 `Application.version`，服务端最低版本与签名母包身份使用同一个实际版本，不能只改显示文案。R号独立表示签名内容迭代，兼容母包的资源更新不必重建程序；新增系统阶段要评估应用功能版本。本轮按用户追加要求候选升为 **0.2.0 / R60**，旧R59/App0.1.28保留历史身份。

本轮真实历史链使用新0.2.0最小母包种子内容59与同baseline的最终Hot60。种子不等于旧R59母包，两次buildId、源码快照及签名分别保留。双来源包装逐项验证Hot元数据来自该母包完整stripped AOT集合，并保留母包/当前四份原始proof，不改目录或ID冒充历史。

回放离线包即使 `BuildinFileCopyOption=None`，YooAsset仍要求非空内置根；参数将该未使用路径固定在自身 `.artifacts/rb/<平台>/<baseline>/OutputCache/Embedded`。`ReplayBuildRed`复现ErrorCode114后修至真实验证器通过，不将此单元通过当作完整bundle/Player构建成功。

本轮战斗回放增加 Core 启动/退出接口及 Bootstrap 可信归档提供器，因此需要新 AOT 母包。每次内容构建同时生成 `Foundation` 与 `ReplayArchive` 两个 Yoo 包；后者开启唯一 Bundle 名，内部 CAB 标识带独立前缀，避免与当前包共存时冲突。`PackageUnity.ps1` 在同一签名清单中收集两包和派生 `ReplayIdentity.json`，历史地址为可信源同源 `/archives/<buildId>/`。本机 `ArchiveFeed.py` 只服务经过验签和哈希闭包检查的归档。签名、缓存、实际加载、退出卸载及包分发是独立验收，当前最终包仍待验证；[工具与恢复演练](../../Tools/LocalPlay/R60Trial.md)、[本轮证据](../Delivery/EntryUiReview.md)。

2026-12-02 英雄等级数字重构改变了 Common/AOT 的 HeroLevelBadge、HeroRosterCard 与 NotificationBadge 方法/预制绑定合同，必须新母包。计划目标按用户追加要求为 Windows 0.2.0 / R60，当前原生实测与最终内容仍在验收，不能以 R52/0.1.28 母包兼容热更分发。数字材质使用独立 SourceBitmapNumber 的 UI/Default 原 Pass，SVC 显式保留四种裁切变体；新母包验收同时检查单文本、描边、蒙版与真实签名来源。[本轮记录](../Delivery/R60UiFollowup.md)

签名的 `SourceRoot` 必须是实际参与 Unity 构建的工程。`HotUpdateBuildSettings.Sign` 自动传入 `Application.dataPath` 的父目录；`Package-Unity.ps1` 和 `Release.ps1` 共同以它核查 Assets/Config 来源，Generated 和 registry 包仍读取该构建的冻结快照。单独恢复签名须显式传 `-SourceRoot <实际工程>`，不传时保留主仓库默认以兼容原调用。不能用工具所在主工作区的脏字体/素材哈希替代隔离编辑器的来源。`Tests/Content/ReleaseSmoke.ps1` 实际签名并验签两份不同来源夹具，另验证跨工程审计被拒绝。

R59 首个候选资源构建完成，但签名暂存时磁盘不足，未分发。回收前逐项核对原始报告和来源快照；失败候选的 107 个包经 MD5/SHA-256 验证移回增量缓存，源码、回执、失败日志和图片保留。最终修订使用新构建 ID `c357eac7cc6a41ceb6b36a76216e83b5`，已经完成签名、原母包安装及 Windows 实机；首个失败候选不计分发。

历史 R58 使用 Windows 0.1.28、原内置公钥和 R52 基线 `4bc3fc1a8d35492697d357f385c98e6d`，没有重建 AOT 母包。源码 `b3e048b5`，签名构建 ID `bfe9d2edf9ef4d8790ff3d7c3b0d5fdc`。原游戏 7852 与签名资源 5392 已切换，R52–R57 入口指向 R58；后端与 R57 逐字节相同，迁移仍为 037，73 张表已核对保持。客户端安装后须退出并在下一进程加载，原生实测回执在[本轮记录](../Delivery/R57Visual.md)。

历史 R57 使用相同 Windows 0.1.28 和公钥，源代码 `5a2772d0`，构建 `ffbb860201114413b7ffc83707b52cff`，当轮将原库升至 037。候选包保留，不以 R58 修后证据倒填 R57 通过。

当前 R59 源码 `c97c43b5`，复用 R52 Windows 0.1.28、原公钥及基线 `4bc3fc1a8d35492697d357f385c98e6d`。165 项 ZIP / 110 个签名资源已逐项校验；本机 7852/5392 与原 R52 入口已切换，37 条迁移和 73 张表恢复比对保持。原生实际执行安装退出、下一进程加载、养成及三类战斗，普通暖启业务文件请求 0。SourceRoot 使用实际隔离工程；来源 smoke 和错误工程拒绝通过。[准确包身份、实测和残差](../Delivery/R59UiReview.md)

英雄养成版本将共享窗口渐变置于独立的 `AstralOath.Client.UI` 业务程序集。[程序集清单](../../Config/HotUpdate/Assemblies.json)在战斗和页面程序集之前装载它，原稳定启动层通过原有业务入口启动。育成物品、经验、星级上限和消费价目由游戏服务的 SQL 配置读取。更新客户端资源时同步发布与这批接口及战斗规则匹配的 Host。[本轮验收](../Delivery/HeroGrowthAndArena.md)

历史 R56 当时的本机原试玩入口接入签名内容 R56，继续使用 R52 的 Windows 0.1.28 母包。原游戏服务与内容服务已切到 R56，迁移至 034，保存原库 65 张表的数据。升级或回滚入口的命令见[本机工具](../../Tools/LocalPlay/README.md)，[版本回执及包](../Delivery/HeroGrowthAndArena.md#windows-本机包)记录当前交付。

R54 增加竞技场初始行动表现所需的可选快照，沿用 R53 的 029 数据库结构。升级前已备份并恢复核验包含签到记录的 63 张业务表，再切换原游戏与更新端口。[R54 交付及实机验证](../Delivery/ArenEntAAttendan418E.md#r54-开场行动)

R53 沿用 R52 的 Windows 0.1.28 母包和签名公钥，在原 5392 资源入口提供内容 53。原 7852 游戏服使用已有数据库，迁移 028、029 已先在备份恢复库演练，并在原库停写期间重新备份和校验。玩家仍从 R52 的「独立试玩」进入，安装后依提示退出并重新打开。[本轮交付](../Delivery/ArenEntAAttendan418E.md)

R52 的公共角色卡与技能说明改动涉及稳定层程序集，本轮单独生成 Windows 最小母包 app 0.1.28，再从同一构建归档签出内容 52。本机验收端口为游戏 7852、资源 5392。[本轮版本和验收](../Delivery/ArenaSquadsR52.md)

游戏内的强更门槛、热更确认、主题标题图和选服流程见[游戏入口、账号与更新](GameEntry.md)。

客户端只使用 HybridCLR。首次迁移或稳定 AOT 层发生变化时，需要分发对应平台的新 IL2CPP 母包。Foundation 同一母包的兼容业务代码、配置和资源可随独立热更包发布，在应用完全退出后的下一次启动激活。已经载入的程序集无法在同一进程卸载，启动失败后的恢复也需要新进程。

## 默认选择与最小包

2026-11-29 竞技场 R51 提供现有 R37 的 Windows 签名热更和单独体验入口。独立母包自带 5391 资源地址，用于实机拍摄与本机试玩；5305 继续服务现有 R48。两个基线分开验签，资源包清单与实际运行证据见[R51 验收](../Delivery/ArenaVisualRework.md)。

2026-11-28新增**内容48/app0.1.27**，源68ca3fae，入口`.artifacts/windows-r48/Play-R48.exe`。召唤人物构图仅涉及热更代码/预制，复用R37母包及R47后端，无强更/本轮库变动。实际HotWindows和签名完整性通过，5305已切48；47→48清单理论7项27,022,822字节，按用户要求未启动新包或运行回归。[本轮修改与未验收项](../Delivery/SummonRevealLayout.md)

2026-11-28新增**内容47 / app0.1.27**已签名并切本机5305，入口`.artifacts/windows-r47/Play-R47.exe`，复用同R37基线，无强更。产品源b2641de7、UID后端发布源7b4628d1，主库完整021初始化已完成。最终HotWindows及签名完整性通过，108项2,353,885,286字节，R46→47理论差量14项202,777,867字节；本轮按用户要求不跑回归，未启动Player/测传输/重开，不将46旧证据外推为47效果通过。[具体记录](../Delivery/IdentiSociFollow1626.md)

2026-11-28最终本机发布**内容46 / app0.1.27**，源`d312f43b55a39676d7a6b3443e402f68de1e000d`，复用R37基线`7445597f1ef645db8ef946c4964503fc`、runtime9.0.1和原33母包文件。HotWindows实际兼容构建、签名/逐payload验签、1080/4K四轮Native及Limited普通入口通过；启动器`.artifacts/windows-r46/Play-R46.exe`、实际本体`client/AstralOath.exe`，5305已切46。108项总2,353,707,935字节不是本次全量下载；实际45→46下载6项3,556,819字节，后续4K/邮件与普通登录观察区间均0业务payload（不含清单探测，普通登录未自动登录账号）。本轮先43→45实际14项182,734,413字节，两次传输不能相加当直接43→46理论差量。R45因实包发现游客并发建会话保留为候选，46修复后两冷启动预取警告0。未强更、不重生成相同exe/zip、未部署生产；后端独立复用源044532c6的R44，主库018–020与隔离恢复校验已完成。[包身份、前后图、未完与启动边界](../Delivery/HomeSocialVisualFix.md)

44阶段历史：当时本机Feed为43，用户否定其文字颜色/字重；44由源`044532c6`完成兼容构建及签名，但迁移被自动审批拒绝，未激活/分发或执行Native。原签名目录、108项2,352,487,294字节及相对43理论16项274,368,677字节保留；后来的46后端升级与最终实包另见上文，不能把原44候选写成已分发。[原阶段记录](../Delivery/HomeProfileChat.md)

2026-11-28邮件UI修订以产品源`824d49ee`发布签名内容 **R43**，复用R37/app0.1.27/runtime9.0.1，33个母包文件逐SHA不变，baseline `7445597f1ef645db8ef946c4964503fc`。仅显式收集现有TMP四种描边shader变体，不改AOT或GraphicsSettings；实际bundle和Player均核对。41→43及42→43清单理论变化11项113,618,231字节（108.35MiB）、复用94项；首轮实际下载未开标记未测，后续4K暖重开实测0新增Yoo业务payload，不含签名清单探测。105项总2,284,588,514字节不是本次全量下载。最终Editor43/43、Play7/7、原生1080/4K各14状态通过。5305本机Feed已切43，新入口`.artifacts/windows-r43/Play-R43.exe`，实际本体`client/AstralOath.exe`；旧41/42助手已受控转发并分别Limited实际启动43通过，原exe/签名release不改、主服务/MySQL不换。本次不强更、不重新生成相同母包zip、不部署生产。[四处对照、准确包哈希与边界](../Delivery/MailUiFollowup.md)

2026-11-27邮件已实际兼容R37归档，以签名内容 **R41** 热更本机Windows0.1.27。33个母包文件逐SHA相同，不重新打相同exe或强更。R37→41清单理论新增/变化13项119,978,118字节；本次已有40缓存实际6项3,440,222字节，后续4K与暖重开0业务payload。105项总内容2,284,270,002字节不是本次全部下载量。原生1080p/4K各14状态及Limited普通启动助手通过，38/39/40失败历史保留；听感/部分特效和未知原流程不冒充完成。入口`.artifacts/windows-r41/Play-R41.exe`、本体`client/AstralOath.exe`，内容源5305、后端仍已验证R38路径；这是本工作区本机交付，未部署生产。[邮件包、证据与边界](../Delivery/MailSystem.md)

2026-11-27装备角标追加修复新增Common/AOT `AuthoredHeightLayout`与`BitmapNumber`，已构建Windows **0.1.27 / R37**，baseline `7445597f1ef645db8ef946c4964503fc`，runtime仍9.0.1。原生首次103项2,250,490,334字节，1080p/4K重开均0业务下载，实际数字纹理RGBA32/26×34通过；本机准入最低0.1.27。启动器`.artifacts/windows-r37/Play-R37.exe`，本体`client/AstralOath.exe`，仍是本工作区开发包。新增Mail将以本归档实际兼容检查，不能因C#业务新增就预先声称可热更。[装备阶段实际交付与剩余](../Delivery/EquipmentFollowup.md)

2026-11-26本机交付Windows **0.1.26 / R36** 最小IL2CPP母包，包含此前Common/Bootstrap音频淡出句柄管理及当前公共强化角标绑定。基线 `62ec32cd2fc54ebf81d0826c1d2fc6ae`，沿用可信开发公钥，签名源回环5304，游戏服127.0.0.4:7728、测试MySQL3307。原生新基线首装103项、2,249,651,657字节，1080p和4K两次重开业务下载均为零。新启动器 `.artifacts/windows-r36/Play-R36.exe`，本体 `client/AstralOath.exe`；本工作区开发包不等同可移动正式安装器。[构建、强更原因、证据与限制](../Delivery/EquipmentEnhancement.md)

2026-11-23 的二维界面音频淡出同时修改 Common 音源和 Bootstrap 的 YooAsset 句柄管理。当时仅离线Editor验收，原0.1.25 / R35不包含该改动；现在由上述R36新母包交付。[当时验收范围](../Delivery/EquipBattleRevieD89B.md)

本机 Windows R35 的业务源码为 `32715b06`，沿用 0.1.25 母包、内置公钥与基线 `e009595d3a8a4186a1ffaad76323e806`。R35 签名清单含 98 项，已有 R34 缓存可复用 85 项，变更的 10 个资源包及 3 个清单相关文件共 120,989,032 字节（115.38 MiB）。原训练启动器为 `.artifacts/windows-r32/Play-R32.exe`，其所在目录的 `client-r32/AstralOath.exe` 是游戏主程序。召唤预览引用实时技能定义和独立音轨，签名构建检查了 169 项预览依赖，其中没有旧预录 JPEG 图集。[签名差量回执](../../.artifacts/windows-r35/build/receipt.json) · [画质与原版对照](../Delivery/ClientImageQuality.md)

普通 Windows 桌面账户使用原游戏程序从 5303 实际下载了上述 13 个文件，冷启动激活 R35。随后经原训练脚本再次启动，业务资源下载为 0 字节，装备穿脱回归通过，R34 仍可回退。工具会话曾在写入本机联接的临时安装目录时失败，当次实际传输为零。桌面安装及重开分别记录。[首次安装](../../.artifacts/windows-r35/desktop-independent-install.json) · [桌面重开](../../.artifacts/windows-r35/desktop-independent-verifycmd.json) · [工具会话日志](../../.artifacts/windows-r35/non-desktop-install/player.log)

开发版 GM 拖动入口和列表布局随 R34 热更分发。0.1.25 的母包归档已包含指针事件所需运行时类型。R34 使用同一内置公钥验签，复用 R33 的 91 项签名内容。原生桌面游戏程序从 5303 实际下载 7 项、22,954,423 字节，随后完成装备穿脱，再从训练启动脚本重开时业务资源下载为零。缓存保留 R33 回退，两个原游戏窗口在验收期间继续运行。签名、安装与重开回执位于主工作区 `.artifacts/windows-r34/build/receipt.json`、`desktop-independent-install.json` 和 `desktop-independent-verifycmd.json`（后两项在 `.artifacts/windows-r34/`）。[GM 操作与回归](../../Assets/Game/Modules/FoundationDemo/README.md)

本机 R33 热更复用 R32 母包，原启动器与游戏程序均继续使用。R32 缓存中只需下载 9 项、52.44 MiB，原生客户端冷启动 R33 后再开业务下载为零。[R33 传输与桌面验收](../Delivery/WindowsR33.md)

本机独立训练版 R32 使用 0.1.25 Win64 IL2CPP 母包。角色卡滚动反馈和英雄、背包的声音路由涉及 Common AOT 与启动场景，须使用对应母包。签名内容监听 5303，训练服监听 `127.0.0.4:7728`。[R32 交付](../Delivery/WindowsR32.md)

本机 R26 沿用下述 0.1.23 Windows 母包。R25 更新到 R26 下载 6 个变更文件，共 3,187,256 字节，复用 92 项。游戏服 7728 提供房间事件流，5295 提供签名热更。[R26 交付记录](../Delivery/WindowsR26.md) · [R25 交付记录](../Delivery/WindowsR25.md)

本机 Windows x64 英雄页使用 0.1.23 最小母包，基线 ID 为 `25cda4dbafde4770b98611b1323689a1`。R22 调用旧 Common AOT 中缺少的装备槽、角标及滑条方法，需要强更。游戏 API 为 7728，R22 签名内容为 5295。此前 R20、R21 使用同一 0.1.22 母包，预禁时序修复可直接热更，R21 内容端口为 5294。[本次强更的归档和实测](../Delivery/WindowsR22.md) · [R21 热更记录](../Delivery/HomeAndArenaUi.md)

Windows x64 可独立解压的 0.1.21 / R18 试玩包附带规则 17 服务端和本机运行时。资源包内的每项源素材都写入本地构建溯源，签名工具对该文件设 8 MiB 上限。客户端下载的签名清单上限为 1 MiB。[该次构建与验签记录](../Delivery/WindoRost70Packa0D93.md)

普通「打包」请求先查已分发母包的对应平台和归档，兼容时构建并签名热更包。改动母包信任配置、启动代码及其直接依赖、原生桥接或不兼容协议，或者没有可复用母包时，构建最小强更包。

最小母包包含 IL2CPP 运行时、稳定程序集、第一场景、登录和更新界面、首屏背景、字体及用到的交互图和音效，以及签名公钥和平台需要的着色器、原生插件。更新器在加载业务 DLL 前使用这套内容。角色、战斗场景和演出、主页及活动背景、业务配表、热更程序集和对应 AOT 补充元数据进入签名 YooAsset 发布目录。最小客户端目录不内置 Foundation YooAsset 包。

Windows 最小包与其首发资源在同一次构建生成，为同一个母包 ID。首次启动需要可用的内容端点，先配置同目录的清单 URL、签名 URL 和公钥 JSON。正式地址使用 HTTPS，回环测试地址使用开发包和 `-DevelopmentHttp`。发布者独立签名并提供首发资源。母包归档和签名资源放在客户端安装目录之外。

```powershell
pwsh -File Tools/InvokeUnity.ps1 -Mode Windows -Minimal `
    -AppVersion 0.1.14 -AndroidVersionCode 1 -ContentVersion 1 `
    -ContentManifestUrl 'https://cdn.example/manifest.json' `
    -ContentSignatureUrl 'https://cdn.example/manifest.sig' `
    -ContentPublicKey '<public.json>' -SigningKey '<private.key>'
```

校验且激活新资源后，客户端在加载业务程序集前提示「更新完成」。点「退出游戏」，重新打开客户端时启用已安装版本。同一版本正常重开不再提示。已有安装被重复打开时继续沿用签名检查及坏包隔离。默认 Windows 完整离线包模式可用于单独的离线验收。

从支持增量下载的母包起，更新器会验签当前与上一版本的本地清单，并按文件路径、长度和 SHA-256 复用已校验的资源。补丁大小只统计仍需从服务器下载的字节。Windows 0.1.18 仍按新发布的完整清单下载，升级到新母包的首次安装要取得新母包对应的资源。

同机双开共享同一母包的签名资源。第一个进程负责更新和确认业务启动，第二个进程等待启动锁释放后继续，已下载的内容由同一份缓存提供。应用在等待「更新完成」界面重启前释放锁。只有异常退出留下的待确认启动记录需要恢复处理。0.1.17 及更早母包需要强更才能启用这项保护。

## 构建配置与程序集登记

当前有两套独立配置，不能互换入口、YooAsset 包、签名设置或母包归档：

- Foundation：`Config/HotUpdate/Assemblies.json` 登记 `AstralOath.Battle`、`AstralOath.Client.BattleScene` 与 `AstralOath.Client.FoundationDemo`，入口为 `AstralOath.Client.FoundationDemo.FoundationEntry`，通过 `IHotUpdateEntry` 启动，资源包名为 `Foundation`。支持本页下述签名发布及冷启动远端更新。
- CharacterLab：`Config/HotUpdate/CharacterAssemblF8A2.json` 登记 `AstralOath.Client.CharacterPresentation` 与 `AstralOath.Client.CharacterLab`，入口为 `AstralOath.Client.CharacterLab.CharacterLabEntry`，通过 `ICharacterLabEntry` 启动，资源包名为 `CharacterLab`。当前提供离线 Windows x64 测试包，使用内置代码和资源，不连接 Foundation 服务端、数据库或远端更新服务。

新模块通过 `Tools/NewModule.ps1` 创建，其运行时 asmdef 使用 `autoReferenced: false`；脚本不会自动改写上述代码清单。完成首个运行时代码后，按实际消费方登记到对应配置的 `assemblies`，并明确依赖与入口。Foundation 使用 `Tools/检查母包兼容性` 检查选定归档；该菜单和 `CheckCompatibility` 批处理目前只面向 Foundation，不作为 CharacterLab 发布验收入口。

CharacterLab 使用 `Tools/角色实验室/验证构建输入` 与 `Tools/角色实验室/构建 Windows 测试包`，批处理模式为 `ValidateCharacterLab` 和 `CharacterLabWindows`。它有独立的 `UserSettings/AstralOathCharacterLabBuild.json`，默认隔离副本 `.artifacts/UnityCharacterLab`、输出 `.artifacts/characterlab-builds`；不读取 Foundation 的私钥或发布基线。现有菜单与脚本未提供 CharacterLab 独立热更包、签名远端发布或 Android 验收流程，不能因为程序集可热加载就声称这些链路已经可用。具体操作见[角色实验室手册](CharacterLab.md)。

以下 Unity 菜单、强更/热更模式、签名命令及发布验收均针对 Foundation。

## Foundation Unity 菜单

首次使用先在仓库根目录运行 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\SetupToolchain.ps1`。它用 Windows 自带 PowerShell 5.1 引导安装锁定的 PowerShell 7 至 `.tools/powershell`，并准备本地 .NET SDK。Unity 的导表、签名和 HybridCLR 安装共用脚本入口，依次查找项目副本、常规安装目录和当前 PATH，不依赖 Unity Hub 是否已刷新 PATH，也不会回退到 Windows PowerShell 5.1 执行业务脚本。离线安装或代理下载见 [启动说明](../../README.md#启动)。

先切换 Unity 当前目标到 Windows 或 Android。使用 `Tools/构建设置` 保存母包归档、应用版本、Android versionCode、资源版本及输出目录。选择母包归档后，窗口显示只读母包 ID。按需设置本地 RSA 私钥、离线 libil2cpp 源和开发选项。

1. 使用 `环境/从固定源码安装 HybridCLR` 和 `环境/检查` 安装并检查项目本地环境。安装版本为包 9.0.3 / runtime 9.0.1。用 `导表` 同步 Luban 配置。
2. 在 `强更包` 下选择 `Windows x64`、`Android ARM64 ASTC` 或 `Android ARM64 ETC2`。每次构建自动生成新 GUID 作为母包 ID，成功后记录在 `ASTRAL_PLAYER_BASELINE` 日志。完成目录包含安装包、内置内容、`package.complete.json`、`baseline.complete.json`、`player-baseline.json` 和 `stripped-aot`。按平台及变体封存完整目录。
3. 改动业务后，在构建设置中选择已完成的母包归档，设置大于已发布版本的新资源版本。运行 `检查母包兼容性`，然后在 `热更包` 下选择与母包对应的平台和变体。热更构建读取归档内的母包身份，生成独立 YooAsset 发布包。
4. `打开构建输出` 定位产物。构建时配置私钥可直接生成本地签名发布目录，也可在 `签名发布…` 中选择已完成产物的 `package.complete.json`。上传和部署由发布者执行。

## Foundation PowerShell 批处理

在仓库根目录使用 PowerShell 7；未配置全局 PATH 时，把下文的 `pwsh` 替换为 `& .\.tools\powershell\pwsh.exe`。示例使用 Windows x64，默认输出至 `.artifacts/builds`。从 `ASTRAL_BUILD_OK` 日志取得对应的实际构建目录。

```powershell
$offline = pwsh -File Tools/SetupHybridCLR.ps1
pwsh -File Tools/InvokeUnity.ps1 -Mode InstallHybridCLR -BuildTarget Win64 -OfflinePath $offline
pwsh -File Tools/InvokeUnity.ps1 -Mode CheckHybridCLR -BuildTarget Win64
pwsh -File Tools/Config/Generate.ps1 -VerifyAccessors -SyncClient
pwsh -File Tools/InvokeUnity.ps1 -Mode Windows -AppVersion 1.0.0 -AndroidVersionCode 1 -ContentVersion 1

$baseline = '<强更包完成目录>'
pwsh -File Tools/InvokeUnity.ps1 -Mode CheckCompatibility -BuildTarget Win64 -BaselinePath $baseline
pwsh -File Tools/InvokeUnity.ps1 -Mode HotWindows -BaselinePath $baseline -ContentVersion 2
```

Android 对应强更模式 `AndroidAstc` / `AndroidEtc2`，与 Windows 强更命令一样需传正数 `-AndroidVersionCode`。热更模式为 `HotAndroidAstc` / `HotAndroidEtc2`。Android 的环境检查与兼容检查使用 `-BuildTarget Android`。批处理在隔离项目中运行，安装和构建使用相同的 `-ProjectName`。

如需在 CI 中断言归档身份，可在热更或兼容检查时传 `-BaselineId` 和该归档的实际 GUID。强更构建由工具生成身份，传入 `-BaselineId` 会失败。Windows 路径预算不足时可用 `-OutputRoot .artifacts/b` 缩短输出路径。

```powershell
$hotOutput = '<热更包完成目录>'
pwsh -File Tools/Content/Release.ps1 -Action NewDevKey -Key .artifacts/keys/dev
pwsh -File Tools/Content/PackageUnity.ps1 -BuildOutput $hotOutput -Key .artifacts/keys/dev/private.key -Release .artifacts/releases/win-v1-content-2
pwsh -File Tools/Content/Release.ps1 -Action Verify -Key .artifacts/keys/dev/public.pem -Release .artifacts/releases/win-v1-content-2 -SchemaVersion 3
```

示例开发公钥须预先作为可信公钥配置到用于联调的母包。配置清单 URL、签名 URL 和公钥的方式见[客户端地基](../Architecture/Client.md)。按母包和平台维护兼容发布地址。发布目录包含 schema 3 外层签名清单，客户端验签后从同一 YooAsset 版本加载业务程序集和资源。保管私钥及母包归档，不提交到仓库。 Unity 包依赖（例如 URP 材质和着色器）由构建按实际解析位置归档，签名时核对 YooAsset 报告、素材与 `.meta` 哈希及 GUID。签名使用构建归档，不从当前编辑器缓存重新猜测依赖。

## 构建边界

- 母包固定 Bootstrap、Core、Common、稳定骨骼桥接、原生插件、裁剪结果与桥接能力。GameText、GameButton、UIBaseView 和稳定入口接口属于此边界。改动这些内容或引入归档里缺失的 AOT 类型和成员时，需要重新构建母包；业务 View/Binder 所在的已登记程序集才属于热更业务。
- Foundation Windows 兼容检查与热更打包读取母包的 ScriptingAssemblies.json。Foundation 中可直接寻址的 ScriptableObject 必须使用母包登记过的程序集。0.1.19 的召唤演出和技能资源使用已登记的 AstralOath.Client.Home，业务界面代码仍在 AstralOath.Client.Summon。
- 对热更 DLL 的 AOT 构造调用，签名前还须用原母包裁剪归档核对声明类型。R25 的 `MediaTypeWithQualityHeaderValue(string)` 已被 0.1.23 Windows 母包裁掉。dnlib 会为这个引用返回基类 `MediaTypeHeaderValue(string)`，但原生 Player 在创建房间时抛出 `MissingMethodException`。项目检查此时中止构建，正常继承方法保持原解析规则，泛型实例的构造核对其开放类型，数组构造由运行时提供。回归用例为 `HotUpdateBuildTests.AotConstructorsMustExistOnTheDeclaringType`。
- 热更重编译已登记的程序集，并重新分析新 DLL 所需的 AOT 泛型元数据。锁定的 HybridCLR 9.0.3 分析器分别运行 20 和 21 轮上限，比较公开的单调增长泛型集合计数，若仍增长则拒绝构建。发布包包含母包初始元数据和新增所需模块，全部补充 DLL 从原母包的 `stripped-aot` 取用。元数据模块缺失、归档哈希不符或兼容分析失败时中止构建。反射动态引入的泛型及原生桥接行为仍需目标 Player 验收。
- 配置改动从 Luban 源表生成，资源改动进入对应平台和变体的 YooAsset 包。Foundation 即使只改配置或资源，也以该母包为目标生成同批代码与资源的完整签名发布包。CharacterLab 当前重新构建独立离线测试包，按其实验室流程验证。

Foundation 构建将战斗角色资源按角色分包，共享音频和素材按目录分包。Unity 构建缓存按工程、平台变体和母包分别保留。发布前用前后两版的签名清单按路径和 SHA-256 核对差异，并以已有旧版缓存的客户端测下载量。纯业务代码改动若带动大资源包换哈希，先排查依赖和构建缓存。

## 验收

Windows 开发包使用 `-astral-startup-smoke -astral-summon-smoke` 走实际主页和召唤加载流程。保留图形支持并接入回环测试服，检查日志中的 ASTRAL_SUMMON_PLAYER_OK 和预期 ASTRAL_CONTENT_ACTIVE 版本。这个检查会用测试访客读取卡池。

Windows IL2CPP 和 Android ARM64 需分别演练。先用新母包验证内置内容，再签名发布更高资源版本，保留该安装包并冷启动，验证可见的 C# 业务变化、回显和关闭清理。分别验证错签名、错误母包或平台、损坏程序集和入口启动失败后的下次冷启动恢复。Editor、共享测试及兼容检查的结果不能充当目标 Player 热更验收。实际结果以交付验证记录为准。

2026-11-11 迁移时的实际结果见 [HybridCLR 迁移验证记录](HybridclrValidation.md)，属于当时源码与母包的历史证据。2026-11-12 [通用控件迁移](../Delivery/UiControls.md)改变 Common/AOT 基类，该轮只验证 Editor，未重建 Windows/Android Player。历史母包结果不能证明当前源码的 Player 已通过；新母包需重新构建并执行对应平台验收。CharacterLab 的离线包结果另见其[手册及专项记录](CharacterLab.md)，不代替 Foundation 冷启动热更验收。

## Windows回滚与文件占用

同版本资源修复若候选验证失败或取消，必须恢复原隔离目录。Windows短暂目录占用会使重命名返回访问/共享/锁冲突，恢复路径执行有时限的等待重试；不重试目标已存在等无关错误、不修改ACL。回滚不接受已经取消的安装token，持续失败保留安装与回滚两项异常及原/新资源目录，禁止清理脚本把它们当作无用缓存删除。

2026-11-13的保护属于Shared.Updates/AOT变更，需新母包才能交付旧客户端；不能仅用业务热更覆盖更新器。[触发经过与验证](../Delivery/BattlePresentation.md)。

Windows 完整包入口临时关闭构建设置中的 `Create Visual Studio Solution`，确保产生可运行的 `.exe`，并在结束时恢复原设置。若本机编译峰值触发 Windows 页面文件不足，可在同一终端仅为该次构建设置 `BEE_BUILD_THREADS=2`。

正式启动场景为 Home/Scenes/GameHome.unity，Foundation 仍使用原 FoundationEntry 及签名流程。清单增加 AstralOath.Client.Home 和 AstralOath.Client.Arena，HomeArena 组随同发布。启动契约、内置启动场景或立绘桥变更按新母包构建。含热更新脚本的联机 BattleScene 及转场配置在 Foundation YooAsset 中交付，0.1.9 升级该入场路径需要带新场景加载器的母包。 [主界面与模拟战](ArenaLobby.md)

第 41–50 名角色使用更新的 Spine 2.1 AOT 读取器处理同一槽的多条颜色轨和同一骨骼的多条缩放轨。对仍内置旧读取器的平台，交付这批内容需要重建相应 IL2CPP 母包，并与规则 14 服务端、配置和表现资源配套发布。本次角色制作未发布安装包。[角色交付记录](../Delivery/Roster4150.md)
### R32 本地试玩的首次下载

R31 至 R32 同时更换了母包身份和本机试玩产品目录。原生启动按产品及 `FoundationContent/<baselineId>` 隔离缓存，因此 R32 首次激活实测下载 2,238,374,796 字节，同一缓存第二次启动的内容传输为 0 字节。两版签名清单中有 91/98 个文件内容相同。母包兼容时继续向同一产品分发签名热更，下载器核验活动版本和前一版本的本地文件，只请求未命中的文件。单独的 `Play-R32.exe` 负责启动本机训练服及资源源，Unity 客户端程序是 `client-r32/AstralOath.exe`。[R32 验收回执](../Delivery/WindowsR32.md)

## 2026-12-05 内容61最小母包与回放路径边界

当前内容61基于dff5b329及本轮六文件启动路径修复，使用新app0.2.0最小母包，不能向R59/0.1.28直接投放。自有artifact父junction下的hint/verified/copy/fetch真实RED已复现并修复；旧失败候选不作为可复用母包。新源以独立UnityPackB06冻结，Root的Main held UI/meta不混入。计划独立feed5393/API7853；当前仅锁定环境及编译通过，正式Player/签名/冷启动/重开尚待结果，不表示已分发。见[本轮身份与状态](../Delivery/WindowsR61.md)。


## 2026-12-05 回放分包与构建峰值

回放包复用Foundation冻结收集结果的BundleName等价类，不能把已分开的角色表现再按Roster父目录合包。ReplayBundleRule只在独立ReplayArchive命名空间加前缀，保持Main与Depend资产原分组；不改变运行地址、资源内容或质量。真实Yoo BeginCollect与Native BuildMap回归核对139个直寻址资产和131个独立角色包。首轮Native在旧规则合包时OOM，重构建结果见WindowsR61交付记录，不能把Editor map通过当成Native构建完成。


## 2026-12-05 App0.2.0母包与资源62

本轮完整母包baseline a7c5a0ecc8ea45abb63d62d37cf9815e已实际Native构建，80份stripped AOT逐SHA一致。资源61已实际签名并完整下载安装/加载代码，但扩展功能探针触发异步点击与失败清理缺陷，未通过功能验收，未分发；61载荷副本退役且明确不再完整，保留母包运行时、80AOT、源码、报告、签名和失败证据。

修复只落FoundationDemo热更程序集：等待页面淡出与已释放owner的关闭路径。资源62应以该真实a7母包归档作兼容检查与HotWindows构建，不能再用R59或失败R60基线；不重新构建AOT。最终签名、冷/暖和当前入口状态以WindowsR61交付记录更新为准，尚未把62称为完成。
