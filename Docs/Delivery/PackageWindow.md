# Unity 打包窗口

日期：2026-12-10。用户明确要求在 Unity Tools 下点击打开窗口，配置参数后直接打包，减少命令行和 JSON 操作。

## 实现范围

`PackageWindow.cs` 提供 **Tools → 打包工具**，原 `Tools → 构建设置` 也指向此窗口。主区域选择平台／热更或强更／版本；首次设置区提供内容地址、密钥、输出路径、独立工程名与母包目录。Unity 自动使用当前编辑器；选择私钥时自动查同目录 `public.json`。运行显示状态与日志，并提供输出、签名资源和日志目录按钮。

`PackageProfile.cs` 与已有 `UserSettings/PackageLocal.json` 共用格式，保存窗口选择和非秘密 APK 身份，合并时保留未知配置键。口令仅窗口内存，传给自己的子进程环境，不落 JSON 或命令参数。成功重新读取底层脚本回填版本和母包，读取失败也结束任务并保留日志。

`PackageJob.cs` 复用上轮 `BuildPackage.ps1`，不另实现构建／签名链。双流输出异步读取、有界且脱敏；取消、窗口关闭、重载与 Unity 退出清理自有任务树。真实测试发现父进程失败后遗留子进程，增加仅绑定自身 PS 的 Windows Job Object，脚本在隔离绑定前等待门闩；隔离失败不放行脚本。它不控制用户的主 Unity。

## 验证与对照

本轮以现有 `HotUpdateBuildWindow.OnGUI` 的 Unity 标准字段布局为工具界面依据，按用户明确指定的菜单／配置／按钮流程收拢；不涉及游戏原版 UI、动画或音效还原。桌面控制工具因 kernel assets 路径错误不可用，改在自有隔离 Unity 内用实际 EditorWindow 原生显示与读取画面；原窗口保留原 OnGUI，通过同一实际编辑器作前后对照。

配置模型先29项、真实 PowerShell runner8项在同一专属 mini 合计37/37通过；门闩句柄持有调整后，两项受影响真实进程用例另验通过。新增保存发布边界反例后，最终配置34项与窗口6项同次 **40/40** 通过，含连续六次关闭／重开。包含参数往返、保留未知键、中文错误、环境传密／日志脱敏、失败码、输出上限、取消后哨兵仍活、Dispose 和父退出后的子树释放。Profile 初始25处功能失败、两处 ASCII 异常返回缺口及真实孤儿子进程失败均保留，不把编译／环境问题计为业务RED。原底层脚本50项与输入策略30项引用上轮可信证据，未因仅新增图形入口重复跑一遍。

实际窗口关闭时另外复现配置原子保存失败。最初同步 Close／Open 的断言先看到旧值，改为真实 Editor 帧后仍捕获错误；无前置文件读取的探针确认 `IOException HResult=0x80070497`（Windows1175），两个文件均为普通 Archive、1136字节且各自仍在。带前置SHA读取的一次通过只作为时序变化记录，不当修复。该错误与已有 `StateFileReplace` 的精确Windows分支相同，采用有界重试并核对源／目标身份，保持原子替换，不改为删除目标或宽泛重试所有I/O错误；临时探针不入产品。

最终原生 Editor 实拍覆盖[旧设置](../../.artifacts/QuickPackage/UiCapture/Final/Before.png)、[Windows 简洁页](../../.artifacts/QuickPackage/UiCapture/Final/WindowsFull.png)、[Windows 设置](../../.artifacts/QuickPackage/UiCapture/Final/WindowsSettings.png)、[Android 签名设置](../../.artifacts/QuickPackage/UiCapture/Final/AndroidFull.png)和[热更缺母包提示](../../.artifacts/QuickPackage/UiCapture/Final/HotMissingMother.png)。实际看图后将主按钮固定在滚动区外；修改仅为OnGUI布局，已用最终同源窗口重新显示和逐张核图，不重复跑未变的业务路径。两轮预览先因管理员启动警告未进入Editor，未自动确认；改走普通桌面启动后完成真实显示。五张图使用专属夹具参数和假密钥标记文件，不读取或展示真实密钥内容，也不当成已构建成功。

菜单、会话保存／口令不落盘、无母包／错误地址／部分签名阻止启动及终态参数读取异常清理的实际结果见 `.artifacts/QuickPackage/WindowCompletion.json`。当前文档不以纯模型或替身输出冒充真实 Player 打包。

## 边界

本轮不执行正式发行构建、实际 APK／内容签名、设备安装、冷下载重开或服务部署，现有 R70 和配套服务保持。新增类仅 Editor，不改运行时 AOT；当前源码首次 Full 的原因仍是此前已记录的 AOT 变化与旧母包缺输入记录。窗口取消需同时清理后台子树，故重载脚本会取消任务；不声称关闭窗口后仍继续打包。

源码及文档改动限本工具，原字体／纹理导入配置和迁移文档工作区保留。目录／命名／凭据及文档门禁按最终暂存内容执行，准确提交与文件身份见收据。
