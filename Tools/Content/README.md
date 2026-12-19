# 内容打包与签名

本目录将 Unity 的 YooAsset 构建结果转换为可验签的内容发布目录，并校验来源、依赖和载荷。客户端安装与服务端部署属于后续步骤。[母包和热更流程](../../Docs/Development/HotUpdate.md)

## 入口

- Unity **Tools → 打包工具** 是日常图形入口：平台、包类型、版本和首次签名／资源地址在窗口配置并记忆，直接点击开始。`PackageProfile` 与本机 JSON 共用格式且保留未知键；`PackageJob` 后台调用相同脚本，关闭、取消、重载或 Unity 退出清理其自有子树。口令不写配置／命令参数。详细流程及边界见[Unity 菜单打包](../../Docs/Development/HotUpdate.md)。

- `../BuildPackage.cmd` / `../BuildPackage.ps1`：Windows／Android 一键入口；`Init` 初始化本机配置，`Plan` 只输出计划，`Build` 串联隔离准备、兼容检查、构建、独立签名与验签。`Full` 生成最小母包及资源，`Hot` 使用归档母包，`Both` 串行打两端。首次设置、密钥与产物见[打包手册](../../Docs/Development/HotUpdate.md)。示例为 `PackageExample.json`，真实值放不入库的 `UserSettings/PackageLocal.json`。
- `PlayerInputs.ps1`：归档／比较母包稳定输入，补足仅检查热更 API 无法发现的 AOT 实现改变；不伪造旧母包记录，不替代 HybridCLR 或 Native 演练。

- `PackageUnity.ps1 -BuildOutput <完整构建目录> -SourceRoot <实际Unity工程> -Key <私钥路径> -Release <新发布目录>`：读取完成收据、Foundation 和 ReplayArchive 报告，以及该构建冻结的包来源。完整 HybridCLR 构建使用 schema 3；原始资源目录模式仅用于受控旧格式和测试。
- `Release.ps1 -Action NewDevKey -Key <本机私有目录>`：创建开发签名密钥，不将私钥提交或装入客户端。
- `Release.ps1 -Action Verify -SourceRoot <实际Unity工程> -Key <公钥PEM> -Release <发布目录> -SchemaVersion 3`：核对签名、文件长度、SHA-256、来源和依赖。发布目录必须是新路径，不能覆盖已有签名版本。

先初始化 `Tools/ProjectEnvironment.ps1`，使用项目 PowerShell 7。隔离工程构建必须显式提供它自己的 `SourceRoot`，不能用主工作区同名路径的字节代替。签名来源包含构建时冻结的 registry 包输入，不能从后来变动的编辑器缓存重新推断。

## 容量与信任边界

本机 YooAsset `.report` 最多 16 MiB，解析前检查文件长度；仍验证包名、版本、最多 4093 个 Bundle、文件哈希、依赖、来源 GUID 和独立回放命名空间。这个上限只约束发布工具读取的本机构建报告，报告不作为客户端可信清单分发。

包来源索引和签名来源审计分别保持 8 MiB 上限，客户端签名清单保持 1 MiB 上限。`PackageUnity.ps1` 使用无 BOM 的紧凑 UTF-8 JSON 写入 `provenance.json`，保留完整来源和依赖字段。扩大本机构建报告容量不改变签名、载荷校验、路径守卫、客户端安装限制或母包兼容性要求。

## 验证

使用 `Tests/Content/ReleaseSmoke.ps1` 验证实际签名与验签、来源工程不匹配、超限报告及元数据拒绝。`Tests/Content/Content.Tests.csproj` 覆盖安装、回滚、生命周期及代码激活。源码检查通过后仍须对目标平台完成真实安装和下一进程重开。

`Tools/Tests/BuildPackageTests.ps1 -IncludeBuildHarness` 使用真实入口与小型隔离工程，外部构建／签名边界由记录参数和最小完成收据的替身提供，验证路由、失败不推进配置、当前日志与签名／验签次序；不是实际 Player／APK 构建。`Tools/Tests/PlayerInputsTests.ps1` 检查稳定输入变化和热更源码的区分。`InvokeUnity.ps1 -ReportRoot` 分离每轮日志；`-SkipSigning` 明确禁止沿用本机／环境的内置私钥，外部签名仍必须完成。
