# 内容打包与签名

本目录将 Unity 的 YooAsset 构建结果转换为可验签的内容发布目录，并校验来源、依赖和载荷。客户端安装与服务端部署属于后续步骤。[母包和热更流程](../../Docs/Development/HotUpdate.md)

## 入口

- Unity **Tools → 打包工具** 可设置平台、包类型、版本、正式游戏 API 根地址、分平台下载地址与签名参数。`PackageProfile` 与本机 JSON 共用格式且保留未知键。`PackageJob` 后台调用相同脚本，关闭、取消、重载或 Unity 退出清理其自有子树。口令不写配置或命令参数。详细流程及边界见[Unity 菜单打包](../../Docs/Development/HotUpdate.md)。

- `../BuildPackage.cmd` / `../BuildPackage.ps1`：Windows／Android 一键入口；`Init` 初始化本机配置，`Plan` 只输出计划，`Build` 串联隔离准备、兼容检查、构建、独立签名与验签。`Full` 生成最小母包及资源，`Hot` 使用归档母包，`Both` 串行打两端。首次设置、密钥与产物见[打包手册](../../Docs/Development/HotUpdate.md)。示例为 `PackageExample.json`，真实值放不入库的 `UserSettings/PackageLocal.json`。
- `PlayerInputs.ps1`：归档／比较母包稳定输入，补足仅检查热更 API 无法发现的 AOT 实现改变；不伪造旧母包记录，不替代 HybridCLR 或 Native 演练。

- `PackageUnity.ps1 -BuildOutput <完整构建目录> -SourceRoot <实际Unity工程> -Key <私钥路径> -Release <新发布目录>`：读取完成收据、Foundation 和 ReplayArchive 报告，以及该构建冻结的包来源。完整 HybridCLR 构建使用 schema 3；原始资源目录模式仅用于受控旧格式和测试。
- `Release.ps1 -Action NewDevKey -Key <本机私有目录>`：创建开发签名密钥，不将私钥提交或装入客户端。
- `Release.ps1 -Action Verify -SourceRoot <实际Unity工程> -Key <公钥PEM> -Release <发布目录> -SchemaVersion 3`：核对签名、文件长度、SHA-256、来源和依赖。发布目录必须是新路径，不能覆盖已有签名版本。

先初始化 `Tools/ProjectEnvironment.ps1`，使用项目 PowerShell 7。隔离工程构建必须显式提供它自己的 `SourceRoot`，不能用主工作区同名路径的字节代替。签名来源包含构建时冻结的 registry 包输入，不能从后来变动的编辑器缓存重新推断。

## 正式包检查

1. 在本机配置顶层设置 `Development=false`、`DevelopmentHttp=false` 和 `GameApiUrl`。后者仅接受 HTTPS 根地址，可带端口，不能加 `/api`。所有正式地址均不得带账号、查询或片段，也不能使用回环、未指定或 `.invalid` 占位主机。[示例配置](PackageExample.json)中的占位域名必须替换。
2. Windows 与 Android ETC2 共用游戏服 HTTPS 7728 时，按[双端地址表](../../Docs/Development/HotUpdate.md#正式双端共用游戏服)设置各端的 `ManifestUrl` 和 `SignatureUrl`。用 `Tools/BuildPackage.cmd -Action Plan -Platform Both -Texture Etc2 -Kind Full` 核查地址和变体。计划阶段不检查真实密钥或构建兼容性。
3. 使用匹配的内容签名私钥 `SigningKey` 和公钥 JSON `ContentPublicKey`，RSA 至少 2048 位。正式 Android 强更另需发布用 APK keystore 和口令。保留两端各自的完整母包归档，私钥、口令与构建配置不得进入客户端或下载目录。
4. `Full` 在各自的母包目录生成 `PlayerEndpoint.json`，记录 `development` 和规范化的 `gameApiUrl`。正式 `Hot` 要求该文件存在且与当前环境和地址一致，并检查 `PlayerInputs.json` 与 `PlayerTrust.json`。首次发包、旧正式母包缺记录、环境或地址变更、稳定输入或信任公钥变化时，重新构建相应平台的母包。不要修改归档来通过校验。

验签通过后，按 `Complete.json` 的 `targets[].release` 将两个签名目录中的内容分别放到游戏服独立发布根目录下。文件布局如下，另保留清单列出的全部载荷和历史归档。

```text
<Content__Root>/Windows/manifest.json
<Content__Root>/Windows/manifest.sig
<Content__Root>/AndroidEtc2/manifest.json
<Content__Root>/AndroidEtc2/manifest.sig
```

两个平台目录分别对应 `Win64` 和 `Android-ETC2`。保留各自的 `ReplayIdentity.json`、`yooasset/Foundation/` 与 `yooasset/ReplayArchive/` 相对路径。母包归档留在构建侧。游戏服只在启动时建立下载索引，切换与回滚步骤见[游戏服只读资源分发](../../Server/Host/Content/README.md)。

同服双端使用一次 `-Platform Both`，由打包入口为两次签名指定同一个 `-PresentationArchiveId`。验签后还会核对清单内的归档标识、平台、母包与版本。用 `Complete.json` 中一致的 `targets[].archiveId` 设置游戏服，按[资源下载约定](../../Server/Host/Content/README.md)分别保存历史目录。单平台仍按构建目录的编号签名。

## 容量与信任边界

本机 YooAsset `.report` 最多 16 MiB，解析前检查文件长度；仍验证包名、版本、最多 4093 个 Bundle、文件哈希、依赖、来源 GUID 和独立回放命名空间。这个上限只约束发布工具读取的本机构建报告，报告不作为客户端可信清单分发。

包来源索引和签名来源审计分别保持 8 MiB 上限，客户端签名清单保持 1 MiB 上限。`PackageUnity.ps1` 使用无 BOM 的紧凑 UTF-8 JSON 写入 `provenance.json`，保留完整来源和依赖字段。扩大本机构建报告容量不改变签名、载荷校验、路径守卫、客户端安装限制或母包兼容性要求。

## 验证

使用 `Tests/Content/ReleaseSmoke.ps1` 验证实际签名与验签、来源工程不匹配、超限报告及元数据拒绝。`Tests/Content/Content.Tests.csproj` 覆盖安装、回滚、生命周期及代码激活。源码检查通过后仍须对目标平台完成真实安装和下一进程重开。

`Tools/Tests/BuildPackageTests.ps1 -IncludeBuildHarness` 使用真实入口与小型隔离工程，外部构建／签名边界由记录参数和最小完成收据的替身提供，验证路由、失败不推进配置、当前日志与签名／验签次序；不是实际 Player／APK 构建。`Tools/Tests/PlayerInputsTests.ps1` 检查稳定输入变化和热更源码的区分。`InvokeUnity.ps1 -ReportRoot` 分离每轮日志；`-SkipSigning` 明确禁止沿用本机／环境的内置私钥，外部签名仍必须完成。
