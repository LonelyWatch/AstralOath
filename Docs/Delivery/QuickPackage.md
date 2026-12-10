# 一键打包工具验收

日期：2026-12-10。用户要求快速打包热更和强更，并提供双端操作。本轮新增构建工具及说明，不执行正式发行构建、签名、安装或服务切换；Windows／Android 和客户端／服务端两种含义均在[手册](../Development/HotUpdate.md)覆盖。

## 修改与入口

- `Tools/BuildPackage.ps1`：Init／Plan／Build、平台与纹理路由、独占镜像及锁、输入／信任检查、固定环境、构建收据、独立签名／验签、客户端导出与配置推进。CMD 提供直接选择入口。
- `Tools/Content/PackageExample.json`：不含真实端点、私钥或密码的本机配置模板。`PlayerInputs.ps1` 记录稳定输入，并允许纯热更 C# 和无母包引用的业务美术变化。
- `Tools/InvokeUnity.ps1`：Android Full 支持 Minimal、独立 ReportRoot，以及 SkipSigning 转发。`HotUpdateBuilder.cs` 放行 Android 最小母包并使用 AndroidSigning 作用域；`HotUpdateBuildSettings.cs` 显式禁止从环境／本机设置回退内置签名。
- `AndroidSigning.cs`：正式 APK 要求四个当前进程变量，完整配置或开发 debug 二选一；作用域按 Unity native 绝对 keystore 身份恢复，不使用 raw 相对路径猜测目录。
- 新增 `BuildPackageTests.ps1`、`PlayerInputsTests.ps1`、`AndroidSigningTests.cs`、`PackageSigningTests.cs`；更新根 README、Bootstrap／Content README、HotUpdate、ChangeLog 和 ProjectStatus。

## 实际验证与修正

一键入口六路计划最初对真实占位行为 RED，最终计划、路由与拒绝分支通过。小型隔离工程使用真实包装器及输入 helper；外部 Unity／PackageUnity／Verify 明确使用替身，输出最小完成收据和客户端字节，不能据此宣称实际构建或真实签名通过。

最终冻结源码完整编排50/50在同一次执行中通过：双端顺序、两种 Android 纹理、母包／资源版本、密钥对、当前唯一完成标记、Full 客户端／ZIP／APK、失败中断及配置不推进。实证并修正：并发修改本机配置被覆盖；相对 keystore 在根与镜像解析不同；97／98混合完成收据；首次安装 HybridCLR 的派生设置导致下一次同源 Hot 误拒。准确源码 SHA 与执行明细见 `.artifacts/QuickPackage/Completion.json`、`WrapperTests/FinalNamingReceipt.json` 及 `Runc870ed7dec7c/Results.json`。此前49项基线和四项定向保留原记录，不重复累计为额外业务覆盖数。

Unity 2022.3.62f3 专用 mini 的 Android10＋PackageSigning3 共13/13通过，0跳过。新增 keystore 相对路径先9通过／1失败，修正 native 绝对快照后通过；外部签名显式忽略旧私钥先1通过／2失败，修正后通过。中途旧NUnit不支持特性及 internal 可见性造成的编译失败单独保存，不算业务RED。PS Android参数守卫8/8；实际 Prepare NoSync 只创建专属报告目录，未启动 Unity 或复制媒体。

母包输入策略最终30/30 fixture通过，含非热更源码、native二进制、Resources、GUID依赖、启动场景、路径增删和损坏输入拒绝；纯热更源码、无关业务美术与 Yoo 战斗场景资源可保持 Hot。此前真实主工程扫描成功5122文件／23593 GUID，约108.99秒，属于移除非内置BattleScene闭包、补全Module Resources之前的策略。最后两处策略只定向 fixture 及路径核对，没有为报告重复全项目扫描；最终主工程完整索引未重跑，不混称其5122是最终输入总数。

## 限制与后续

未运行真实 Windows／Android Player Build、Gradle签名、AAB、设备安装、内容 RSA 发布、冷下载／热更重开、线上版本探测或服务端发布。现有R70和服务不变。环境变量作用域未人为试听或观看音视频，本任务无界面效果变化，截图／原版对照不适用。

稳定输入检查保守纳入非hot源码、构建设置、包输入、原生插件及明确母包资源。它不是 Unity 的完整依赖 API；任意字符串动态加载、shader include 和不透明序列化须人工核对或扩充策略，不能称完全自动判定所有 AOT 行为。首次构建母包要新建记录，不能用当前输入冒填旧母包。当前源新增 AOT 必须先 Full，再分别执行目标平台实机验收。APK keystore 与内容 RSA 独立保管；下游 Unity／Gradle 临时文件的真实秘密扫描尚未执行，不能承诺未产生中间凭据。

执行时保留主用户 Unity、所有旧资源／迁移文档工作区改动，没有切换账号库、游戏 API 或下载源，没有打包或关机。
