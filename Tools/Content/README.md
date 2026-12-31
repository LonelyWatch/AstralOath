# 内容打包与签名

## 可选的旧版资源复用

从仓库根目录执行。先将 `$publishedRun` 设为确实已发布的同平台批次目录。构建工具会核实旧版清单、报告与签名，使用本机 `.tools/character-assets` 的 Python、lz4、numpy 以及 `.tools/dotnet`，在独立工作区内对齐压缩块。以下命令生成本地候选，版本信息来自打包配置。

```powershell
./Tools/BuildPackage.ps1 -Action Build -Kind Full -Platform Both -Texture Etc2 -BaseBuildRun $publishedRun
```

支持差分的母包后续可传 `-Kind Hot`，日常双端热更入口自动使用发布记录。单平台签名工具 `PackageUnity.ps1` 的 `-BaseRelease` 与 `-BaseReport` 必须成对传入。缺少这两个参数时仅生成完整资源。导出完整 ZIP 时 `ResourceZip.ps1` 默认剔除可选项，导出和复验增量 ZIP 时传入相同的 `-BaseRelease`。两个 ZIP 均保留原始清单与签名。

`Tools/Tests/BundleBaseTests.ps1` 可用 `-BaseBuildRun` 和 `-Trust` 指定真实归档及公钥复核。布局回归见 `BundleLayoutTests`，按块解码及非法输入见 `BundleDeltaTests`，完整导入、旧 ZIP 和中断路径见 `Tests/Content`。

本目录将 Unity 的 YooAsset 构建结果转换为可验签的内容发布目录，并校验来源、依赖和载荷。客户端安装与服务端部署属于后续步骤。[母包和热更流程](../../Docs/Development/HotUpdate.md)

## 入口

- Unity **Tools → 打包工具** 可设置平台、包类型、版本、正式游戏 API 根地址、分平台下载地址与签名参数。`PackageProfile` 与本机 JSON 共用格式且保留未知键。`PackageJob` 后台调用相同脚本，关闭、取消、重载或 Unity 退出清理其自有子树。口令不写配置或命令参数。详细流程及边界见[Unity 菜单打包](../../Docs/Development/HotUpdate.md)。

- `../BuildPackage.cmd` / `../BuildPackage.ps1`：Windows／Android 一键入口；`Init` 初始化本机配置，`Plan` 只输出计划，`Build` 串联隔离准备、兼容检查、构建、独立签名与验签。`Full` 生成最小母包及资源，`Hot` 使用归档母包，`Both` 串行打两端。首次设置、密钥与产物见[打包手册](../../Docs/Development/HotUpdate.md)。示例为 `PackageExample.json`，真实值放不入库的 `UserSettings/PackageLocal.json`。
- `PlayerInputs.ps1`：归档／比较母包稳定输入，补足仅检查热更 API 无法发现的 AOT 实现改变；不伪造旧母包记录，不替代 HybridCLR 或 Native 演练。

- `PackageUnity.ps1 -BuildOutput <完整构建目录> -SourceRoot <实际Unity工程> -Key <私钥路径> -Release <新发布目录>` 读取完成收据、Foundation 报告和本次构建冻结的包来源。完整 HybridCLR 构建使用 schema 3。原始资源目录模式仅用于受控旧格式和测试。
- `Release.ps1 -Action NewDevKey -Key <本机私有目录>`：创建开发签名密钥，不将私钥提交或装入客户端。
- `Release.ps1 -Action Verify -SourceRoot <实际Unity工程> -Key <公钥PEM> -Release <发布目录> -SchemaVersion 3`：核对签名、文件长度、SHA-256、来源和依赖。发布目录必须是新路径，不能覆盖已有签名版本。

先初始化 `Tools/ProjectEnvironment.ps1`，使用项目 PowerShell 7。隔离工程构建必须显式提供它自己的 `SourceRoot`，不能用主工作区同名路径的字节代替。签名来源包含构建时冻结的 registry 包输入，不能从后来变动的编辑器缓存重新推断。

## 正式包检查

1. 在本机配置顶层设置 `Development=false`、`DevelopmentHttp=false` 和 `GameApiUrl`。后者仅接受 HTTPS 根地址，可带端口，不能加 `/api`。所有正式地址均不得带账号、查询或片段，也不能使用回环、未指定或 `.invalid` 占位主机。[示例配置](PackageExample.json)中的占位域名必须替换。
2. Windows 与 Android ETC2 共用游戏服 HTTPS 7728 时，按[双端地址表](../../Docs/Development/HotUpdate.md#正式双端共用游戏服)设置各端的 `ManifestUrl` 和 `SignatureUrl`。用 `Tools/BuildPackage.cmd -Action Plan -Platform Both -Texture Etc2 -Kind Full` 核查地址和变体。计划阶段不检查真实密钥或构建兼容性。
3. 使用匹配的内容签名私钥 `SigningKey` 和公钥 JSON `ContentPublicKey`，RSA 至少 2048 位。正式 Android 强更另需发布用 APK keystore 和口令。保留两端各自的完整母包归档，私钥、口令与构建配置不得进入客户端或下载目录。
4. `Full` 在各自的母包目录生成 `PlayerEndpoint.json`，记录 `development` 和规范化的 `gameApiUrl`。正式 `Hot` 要求该文件存在且与当前环境和地址一致，并检查 `PlayerInputs.json` 与 `PlayerTrust.json`。首次发包、旧正式母包缺记录、环境或地址变更、稳定输入或信任公钥变化时，重新构建相应平台的母包。不要修改归档来通过校验。

验签通过后，按 `Complete.json` 的 `targets[].release` 将两个签名目录中的内容分别放到游戏服独立发布根目录下。除以下文件外，须保留对应清单列出的全部载荷。

```text
<Content__Root>/Windows/manifest.json
<Content__Root>/Windows/manifest.sig
<Content__Root>/AndroidEtc2/manifest.json
<Content__Root>/AndroidEtc2/manifest.sig
```

两个平台目录分别对应 `Win64` 和 `Android-ETC2`。保留各自的 `ReplayIdentity.json` 和 `yooasset/Foundation/` 相对路径。回放使用当前 Foundation，构建和签名均不再制作 ReplayArchive。母包归档留在构建侧。切换与回滚步骤见[游戏服只读资源分发](../../Server/Host/Content/README.md)。

## 回放兼容标识

同服双端用 `-Platform Both`。用 `Complete.json` 中一致的 `targets[].archiveId` 设置游戏服。单端、双端、强更和热更均按相同的战斗规则生成标识。运行批号仅用于区分本次构建目录。签名的 `ReplayIdentity.json` 保留各平台独立的母包、架构和资源版本，使用 `presentationContract=2`、`presentationPackage=Foundation`。来源审计中该文件只依赖 `yooasset/Foundation/Foundation.version`。

Unity 与签名工具共用 [ReplayInputs.cs](../../Assets/Game/Editor/ReplayInputs.cs)。构建开始和结束各核对实际工程，完成收据写入完整 `replayFingerprint`。打包入口在准备镜像后核对主仓和镜像，签名前再按实际 `SourceRoot` 复算。缺少指纹的旧收据不能直接重签。可选的 `-PresentationArchiveId` 只核对预期值，不能覆盖指纹。不得从旧签名清单手工删除资源。

输入包括共享 Battle 目录的 C# 规则（排除升星花费、战力和装备评分、时钟显示数据，以及 bin 和 obj）、战斗与神器表结构、英雄成长与转职、技能和强化效果、神器模板、怪物、狂热和技能时间线覆盖配置。输入文件按相对路径排序，忽略 UTF-8 BOM 和 CRLF 差异。常规界面、语言表、平台、母包和资源版本不影响标识。规则源文件按文本整体计算，注释及表内附带字段的修改也会改变标识。新增规则配置需同步维护输入清单和回归测试。

保留原 R82 双端已签发标识 `ad1c952dbda14c01b906a3b85c762a3c` 的唯一基准为 `ReplayInputs.R82` 记录的完整 SHA-256，后续不得将该常量更新为新规则的摘要。其余规则使用新摘要前 32 位小写十六进制。规则变化后旧记录失效。

## 容量与信任边界

本机 YooAsset `.report` 最多 16 MiB，解析前检查文件长度。验证包名、版本、最多 4093 个 Bundle、文件哈希、依赖与来源 GUID。这个上限只约束发布工具读取的本机构建报告，报告不作为客户端可信清单分发。

包来源索引和签名来源审计分别保持 8 MiB 上限，客户端签名清单保持 1 MiB 上限。`PackageUnity.ps1` 使用无 BOM 的紧凑 UTF-8 JSON 写入 `provenance.json`，保留完整来源和依赖字段。扩大本机构建报告容量不改变签名、载荷校验、路径守卫、客户端安装限制或母包兼容性要求。

## 导出完整资源 ZIP

用 PowerShell 7.4 及以上版本，从完成的签名目录直接生成平台专属资源文件。以下示例在主工程根目录运行，`$run` 为本批次 `QuickPackage/Run…` 的绝对路径。Android 将 `Win64` 改为 `Android-ETC2`，`Windows` 改为 `AndroidEtc2`，并使用独立的输出文件名。

```powershell
$receipt = Get-Content -LiteralPath (Join-Path $run 'Complete.json') -Raw | ConvertFrom-Json
$target = $receipt.targets | Where-Object variant -CEQ 'Win64'
$arg = @{
    Release = $target.release
    PublicKey = Join-Path $run 'Trust.pem'
    Destination = Join-Path $run 'WindowsResources.zip'
    Platform = 'Windows'
    Version = $target.contentVersion
    BaselineId = $target.baselineId
    ArchiveId = $target.archiveId
}
& ./Tools/Content/ResourceZip.ps1 @arg
& ./Tools/Content/ResourceZip.ps1 @arg -VerifyOnly
```

工具只接受本批次可信公钥。核验原始清单的 RSA 签名、协议和资源版本、平台、母包与规则，按签名清单流式写入。ZIP 根目录为 `manifest.json`、`manifest.sig` 和签名清单中的原始相对路径，包含 `ReplayIdentity.json` 及 `yooasset/Foundation/`。不写入目录条目、报告、账号信息或额外签名文件。名称使用 UTF-8，内容不压缩，超过标准 ZIP 边界时自动启用 ZIP64。客户端导入上限为 32 GiB、4098 个条目。可加 `-RequireZip64` 强制核对 ZIP64 定位记录。

首次导出需要在签名目录外指定新文件名。工具逐个回读条目并核对 SHA-256，完成后才将同目录临时文件改为最终文件名。返回的 `sha256` 为整个 ZIP 的摘要，`manifestSha256` 为原始清单摘要。使用 `-VerifyOnly` 可按来源清单复验现有 ZIP。该工具不下载文件，不访问私钥。测试入口为 `Tools/Tests/ResourceZipTests.ps1`。

已支持跨版本导入的客户端可先选择旧完整 ZIP，再补一个或多个增量 ZIP，最后在线补齐缺口。按设备平台分发，并保留 ZIP 根目录的签名清单与平台标识。旧版客户端本身的限制要通过更新母包解除。

## 验证

使用 `Tools/Tests/ReplayInputsTests.ps1` 验证规则变化和界面变更对标识的影响。`Tools/Tests/BuildPackageTests.ps1 -IncludeBuildHarness` 模拟外部构建边界。`Tests/Content/ReleaseSmoke.ps1` 验证实际签名与验签、来源工程不匹配、规则不一致、超限报告及元数据拒绝。`Tests/Content/Content.Tests.csproj` 覆盖安装、回滚、生命周期及代码激活。源码检查通过后仍须对目标平台完成真实安装和下一进程重开。

`Tools/Tests/BuildPackageTests.ps1 -IncludeBuildHarness` 使用真实入口与小型隔离工程，外部构建／签名边界由记录参数和最小完成收据的替身提供，验证路由、失败不推进配置、当前日志与签名／验签次序；不是实际 Player／APK 构建。`Tools/Tests/PlayerInputsTests.ps1` 检查稳定输入变化和热更源码的区分。`InvokeUnity.ps1 -ReportRoot` 分离每轮日志；`-SkipSigning` 明确禁止沿用本机／环境的内置私钥，外部签名仍必须完成。
