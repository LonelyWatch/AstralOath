# Bootstrap

## 资源号与版本公告

启动界面先显示磁盘上已激活的资源号，没有记录时尝试内置版本。首次安装且尚未取到版本时显示 `R:--`。校验后显示实际激活版本，开发目录显示 `R:Editor`。登录前加载标题配置中的公告，正文支持触屏拖动及滚轮。关闭后才按设备保存已读版本，取消、重连或回滚不重复覆盖高版本。开发目录按正文变化预览，跳过批处理自动弹出。

公告装饰使用项目内现有小图的独立启动副本，不需要业务程序集。NoticeCorner、NoticeIcon、NoticeBorder 分别来自 Home 的 FrameDeco、RenewIconQuickNotice、BoxWhiteline，NoticeFade 来自 BattleScene 的 ReplayGradient，NoticePanel 来自 PlayerProfile 的 RecordWhite，NoticeClose 来自 Common 的 CmIconEtcclose。

角色音频按语音或战斗分组读取音量。FMOD 服务在设置变化时更新已开始的事件和语音通道，解除暂停前再次同步。编辑器批处理使用 FMOD 的 `NOSOUND` 输出，保留事件时序和回调，正常编辑器和玩家端沿用各自的音频设备。

最小启动包在安装更新时传入当前母包身份。清单版本小于内置的最低资源版本时直接提示等待服务端更新。首次覆盖安装可复用同平台已验签的资源文件，启动与回滚记录仍由各母包独立维护。

## 前台常亮

由 FoundationBootstrap 自启动开始持有显示请求。安卓在前台使用 [Screen.sleepTimeout](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Screen-sleepTimeout.html)，系统暂停时恢复原值，软键盘的焦点变化不打断常亮。Windows 在主线程通过 [SetThreadExecutionState](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-setthreadexecutionstate) 请求显示器常亮，窗口失焦、禁用和退出时恢复原状态。编辑器仅验证生命周期。

## 换端返回

复用已装载的资源和业务入口类型。每次进服创建新的登录作用域，确认换端后等待战斗与业务退出，再释放该轮服务并显示原账号登录页。不会在同一进程内重复激活热更代码。详见[生命周期决策](../../../Docs/Architecture/Adr/SessionReturn.md)。

## 本地资源 ZIP

启动层先读取游戏服的版本策略、目标清单和签名。有待更新文件时，可选择“在线下载”或“导入本地资源包”。Windows 调用系统打开文件窗口。Android 可在应用内选择文档，也可从文件管理器通过带临时读取授权的 ZIP 打开请求进入游戏，再点导入确认。外部请求不会直接安装，无需授予整个存储目录的访问权限。

更新启动层后，可以连续导入同平台不同资源版本的已签名完整包或增量包。导入只提供文件内容。客户端验证来源清单、签名和平台身份，按目标清单的长度与 SHA-256 匹配，即使同一文件改名也可复用。缺少或损坏的文件提示剩余下载量，允许继续选包或在线补齐。导入不替换可信公钥、服务器地址或版本策略。取消不激活半成品，成功后退出重开。参见[完整包导出](../../../Tools/Content/README.md)。

Windows 选包只接受本地盘符下的 ZIP，使用 `GetDriveTypeW` 判断卷类型。不要在这条路径上构造 `DriveInfo`，Unity 2022.3 的 Windows IL2CPP 不支持它依赖的卷格式及类型查询。先运行 [Windows 选包测试](../../../Tools/Tests/WindowsFileTests.ps1)，再用正式 IL2CPP 客户端在空缓存下从系统文件对话框选择完整 ZIP，检查资源激活和重启结果。单测更新器不会经过选包入口。

`FoundationBootstrap.Awake` 在登录及资源加载前调用 `ClientPreferences.ApplyFrameRate()`，恢复本机的目标帧率。默认 60，可在显示设置中切到 120。启动组件与偏好实现属于 AOT，首次发布此改动要重建 Windows 与 Android 母包。

## 更新阶段与安卓校验

检查本地文件后，先下载或导入缺失的内容，再将可复用文件复制到独立的暂存目录，最后校验完整目录并激活。每个阶段独立显示已处理字节和总量，只有下载和导入显示速率。整理阶段的总量是本地复制量，不计入下载流量。

Android 在 Unity 主线程加载 `AstralDigest`，后台线程用系统 SHA-256 校验至少 128 KiB 的文件，每处理至多 8 MiB 检查一次取消。小文件或平台桥不可用时继续用托管校验。两条路径都要比对签名清单中的长度及完整摘要。旧版可在安装取消或失败后继续使用，已下载的暂存文件在重试时重新核验。

## Android 英雄语音

安卓 ARM64 客户端使用 FMOD 2.03.15。首次创建音频服务时，`AstralFmod` 用应用类加载器依次加载 `libfmod.so` 和 `libfmodstudio.so`，然后用应用上下文初始化 Java 端设备监听。预览和战斗各自拥有 Studio 系统，最后一个系统释放后注销监听。Core 接口从 `fmod` 导入，Studio 接口从 `fmodstudio` 导入。Windows 仍使用合并版 DLL。

APK 负责播放库和 Java 桥，资源 ZIP 负责音频 bank。排查全体英雄无声时先执行 [CheckAndroidFmod.ps1](../../../Tools/CheckAndroidFmod.ps1) 检查 APK，再看设备日志中的 `ASTRAL_BATTLE_AUDIO_UNAVAILABLE` 和音量设置。资源校验通过仅说明本地文件符合签名清单。

## 日语语音缺段诊断

当 FMOD 返回 `ERR_EVENT_NOTFOUND` 且规范键在目录的 `missingJapaneseProgrammerKeys` 中时，按原事件长度跳过该段，保留同一事件中的其他片段。不要用带分段后缀的不同键替换缺段。编辑器和开发构建可在初始化后打开 `CapturePerformanceDiagnostics`，用 `DiagnosticMissingJapaneseKeys` 查看本次实际遇到的缺段，`ResetPerformanceDiagnostics()` 清空本轮记录。未声明的查找失败或原生错误仍单独上报。

本机登录请求对回环地址使用禁用代理和自动跳转的 HTTP 处理器，回环版本探测只发一次，限时 3 秒。远程版本探测使用 UnityWebRequest，每次限时 8 秒，含重试等待的总预算为 18 秒。仅连接失败、单次超时或没有业务错误码的 HTTP 408、502、503、504 会等待 350 毫秒后重试一次。调用方取消会立即终止请求或等待。重定向、限流、业务拒绝和无效版本响应直接失败。登录、注册、验证码、选服及普通策略读取仍只发一次，限时 20 秒。

开发版普通启动收到有效的区服和版本策略后记录 `ASTRAL_ENTRY_POLICY_OK`，进入登录阶段记录 `ASTRAL_ENTRY_LOGIN_READY`。验证时需走普通入口，启动烟测会跳过该阶段。

编辑器以工作区配置启动时，用 CurrentPresentation.Workspace 标记表现来源。挂载签名归档的启动路径继续使用已校验的归档标识，不启用工作区回放。

FMOD 事件播放时按设备音量设定增益。语音事件与直接播放的日语语音走语音通道，其他战斗事件走战斗通道。改动涉及 AOT，独立端发行需重新构建母包。

音频库通过 `TextAsset.GetData<byte>()` 借用只读内存，省去整库的托管数组分配。仅 `FmodCharacterAudioService.LoadBank` 使用指针。[FMOD 的 LOAD_MEMORY 重载](https://www.fmod.com/docs/api/studio-api-system.html#studiosystemloadbankmemory) 在返回前复制数据。调用时须保持资源有效，不能跨帧保留指针或改用 `LOAD_MEMORY_POINT`。可用 `FmodColdWarmPerformanceTests.SceneBankDoesNotDuplicateTheLargestBankInManagedMemory` 检查加载占用。

预览通过 `InitializePreviewAsync` 让 FMOD 异步读取音频库元数据，逐帧查询加载状态。完成后才可播放，取消、超时或加载失败时由当前服务统一释放句柄。常规战斗和其他同步调用者仍使用原来的 `InitializeAsync` 入口。

Windows 编辑器的日常联调可选择[本机工作区模式](../../../Tools/LocalPlay/README.md#工作区联调)。启动校验本地配对后从当前工程模拟加载整个 Foundation，使用独立的本地对局身份。未配置该模式时，签名内容和历史归档仍按原路径验证。

启动页底图尚未就绪时，`EntryScreen` 的全屏底层使用纯黑。主题与默认背景、输入框字色独立设置。

## 登录顺序与安全记忆

登录和注册表单在首次启用 TMP 输入框之前接好视口和文字，使用可点击定位的闪烁光标。单行内容过长时随光标水平滚动。移动端保留系统软键盘，输入和选区显示在表单内，由 `OnScreenKeyboardInset` 避开键盘。

账号与邮箱输入将全角 ASCII 和中文句号转成半角，允许在地址中间补标点。账号名沿用服务端 3 至 24 位英文字母、数字、下划线规则。密码保持原字符并显示掩码，验证码只取六位 ASCII 数字，保留前导零。对应回归见 `EntryFlowTests`。这些控件在 AOT 启动层，已发出的客户端需要更新安装包才能获得修改。

普通 Editor 和 Player 先以现有 `/api/entry/version` 按上述预算探测实际游戏服务，然后检查签名资源。断网、错误版本配置或资源失败时只能重试或退出。新增下载仍须明确确认，安装新代码后仍须退出重开。资源可用后读取 `entry/theme`，直接显示账号表单。认证和区服会话交换成功后显示轻触开始，右下角“不凋零的回忆”按钮才打开区服列表。当前仅有一个区服，稳定 ID 仍是 `undying-memory`。

`LoginMemory` 只在认证成功后更新。Windows 使用当前系统用户的 DPAPI；Android 使用 Keystore AES-GCM，文件放系统 no-backup 目录。记录绑定应用和服务端身份，密码不写 PlayerPrefs、JSON、日志或命令行，令牌不持久化；不支持安全存储的平台保持手工输入。保存失败不会推翻已经成功的认证。输入表单在关闭和取消时清空，工作线程取消切回 Unity 线程，并只清理它自己的旧页面。

可信主题取得前使用内置树背景，取得后登录、错误和选服返回沿用该主题；退出登录流程先停止显示再归还资源句柄。当前配置为兔女郎背景，来自已有签名内容，不新增任意 URL 或不验签读取。三个圆形服务器控件图片是既有原像素的 AOT 启动副本，不依赖尚未下载的业务模块。Editor 测试可显式指定 `ASTRAL_TEST_LOGIN_MEMORY` 隔离记忆目录，Player 不读取此测试覆盖。

顺序、网络与安全存储的测试范围、实拍和 Android／Native 待验项见[登录验收](../../../Docs/Delivery/LoginFlow.md)。这是稳定 AOT 变更，后续需新母包，本轮不打包、部署或改变现有分发。

## 母包与一键打包

Windows／Android 优先从 Unity **Tools → 打包工具** 配置并直接开始，原“构建设置”转到同一窗口；底层仍用 `Tools/BuildPackage.ps1` 串联最小母包或兼容热更、独立签名与验签，详见[打包手册](../../../Docs/Development/HotUpdate.md)。启动层、原生插件或可信公钥改变须新母包。Editor 构建设置的 `-astral-skip-signing` 明确忽略本机及环境私钥，供外部签名流程使用；不能据此略过最终签名和验签。Android 正式母包从当前进程环境读取完整 keystore 身份，并在构建作用域结束后恢复 Unity 签名设置；路径按 native 绝对身份保存，口令不由本机 JSON 或命令参数传递。窗口记住非秘密配置，口令仅本次会话；关闭／重载会取消其自有任务树。

## Windows 窗口尺寸

PC 默认游戏客户区为 2348×1320，比例为 587:330。`PcWindow` 在 Windows Player 创建进程级窗口所有者，启动时请求默认尺寸并居中；工作区不足则等比缩小。显式 `-screen-width`／`-screen-height` 保留请求并校正比例。标题栏和边框不计入游戏分辨率，按当前原生窗口实际边距换算。

`WindowsAspect` 在原生尺寸消息中约束四边／四角、程序改尺寸、最大化和恢复；整数像素取最近值，全屏放行，返回窗口后重新约束。`WindowAspect` 只负责纯几何。关闭归还自己的 WndProc，不覆盖后接挂钩；回调不调用 Unity API。Editor 不创建窗口所有者，不影响编辑器布局。此策略位于稳定 Bootstrap AOT，随下一次同源母包生效；已分发客户端不会因编辑源码而改变。

## 原生音频随机初始化

`FmodCharacterAudioService.InitializeAsync` 保留既有入口，并提供接受 `uint randomSeed` 的重载。非零种子在原生系统初始化前设置 `FMOD.ADVANCEDSETTINGS.randomSeed`；零值保留原默认行为。种子由具体预览所有者生成，服务不维护全局随机单例。新增重载改变稳定 AOT 输入，不能仅向旧母包分发调用该重载的业务程序集。

## 启动加载提示

稳定层使用 `EntryHintDelay` 的 350 ms 门槛，游戏与角色实验室的资源初始化都由自己的 `BindingScope` 持有提示。读取立即开始，完成、关闭或转交业务入口时撤销提示；错误信息立即显示，不能被旧加载计时覆盖。账号检查和资源检查页遵守同一延迟。稳定层不引用热更 UI 程序集。`DelayedLoadingHint` 归稳定 `AstralOath.Client.Common`，供热更页面与保留的 AOT 模块共用；`EntryHintDelay` 继续独立维护启动提示，两者遵守相同的 350 ms 门槛。

## 启动资源校验

Windows Editor 使用签名资源配对时，首次或中断后的安装同样走现有下载确认与真实字节进度，确认回调切回 Unity 主线程；拒绝时直接返回账号入口，关闭或退出 Play 取消对应安装。完整本地发行存在时直接复验，不因进入 Play 重复下载已安装内容。

已安装发行仍逐文件完整校验，快速重开也不能仅依赖本机大小、mtime 或旧的“校验成功”标记。Shared `ContentHash` 在 Windows 使用系统 SHA256 流式实现，其他平台沿用托管实现；签名、目录树、兼容性及损坏处理入口保持在 `ContentUpdater`。启动层不因此跳过资源准入。该共享 AOT 实现需与新母包一起进行 Player 冷启动及重开验证，Editor 耗时不能替代 Native 测量。

`YooAssetService.LoadAsync` 在当前包清单中验证地址后才创建加载句柄；缺少地址仍抛出 `InvalidOperationException`。可选资源的调用方可以沿用其既有回退，而必需资源继续失败。此预检避免 SDK 为同一不存在的资源连续输出映射、加载与卸载错误，不改变有效资源的作用域和释放规则。

旧版 Windows 历史回放初次下载使用与启动更新相同的 `GetDiskFreeSpaceExW`，查询独立归档的真实暂存目录所在卷。Android 复用主线程 `StatFs`。资源 65 的 Windows Player 曾在首次下载触发 IL2CPP 不支持的 `DriveInfo.GetDriveFormat`，因此本项修复需要新的 Windows 母包。验签缓存命中时直接复用。[实际故障与修复](../../../Docs/Development/HotUpdate.md#2026-12-06-历史回放初次下载的磁盘检查)

2026-12-06，普通 Windows Editor Play 可挂载本地开发服务配对的签名 Foundation。`ASTRAL_EDITOR_CONTENT` 显式指定配对文件，普通 Play 也可在 `.artifacts/BattleCompat/EditorContent.json` 发现由本机启动器发布且两个服务仍在运行的配对。已设置 `ASTRAL_FOUNDATION_URL` 时保留调用者选择；自动配对随 Play 停止归还。已配对的 Editor 和 Player 一样验证签名来源、母包与实际 Yoo 版本，再报告表现归档 ID。Editor 执行本地编译程序集。历史租约用原档案签名记录的母包校验归档元数据，只挂载独立的 ReplayArchive。[开战排查](../../../Docs/Delivery/EditorServerFix.md) · [回放安全边界](../../../Docs/Architecture/Adr/BattleReplay.md)

默认 API 与签名配对使用相同端口时也必须发现该配对，不能因与默认端口相等而退回无表现身份的 EditorSimulate。显式指定的 API 与已准备配对同源且根路径一致时，会借用这份配对；不同显式地址保持原选择。自动发现仍同时要求 API 与 Feed 的原进程 PID、启动时间和双 listener 可达，后续仍完整验签、核母包与 Yoo 包身份。普通 Play 不借用开发者当前未验证的模拟资源代替历史回放。

2026-12-06 同步十五张启动界面贴图的现行平台导入设置，保留原 GUID、源图及切片。

12 月 6 日按用户截图提高标题提示背光的峰值，采用已核对 CN 登录原始节点 `Layer/touch_zl/bg_0` 的 165/255，前一版为 127/255。原图片、字缘、构图和文字与底光的联合脉冲保持原设定。该资源位于 AOT 启动层。

## 编辑器连接与账号准入

工作区连通性验收使用 `ASTRAL_EDITOR_SERVER_QA=1`，将 `ASTRAL_EDITOR_CONTENT` 设为本工程配对文件的绝对路径，`ASTRAL_FOUNDATION_URL` 设为其中的回环地址。运行 `LiveWorkspaceOpensHomeLoginWithCurrentEditorContent`，从 GameHome 场景检查账号入口和版本标记 `R:Editor`。用例隔离登录记忆，不提交账号，可用 `ASTRAL_ENTRY_CAPTURE_DIR` 保存截图。普通 Play 无需设置上述测试变量。

正式游戏母包在构建时把游戏 API 根地址写入启动场景副本。正式 Player 启动时只使用该地址，要求非回环 HTTPS 和正常游戏主页。仅编辑器及开发构建编译本机地址覆盖、启动自检、演示回显与截图参数。登录、地址和回放资源借用属于 AOT，发布这些变更要重新构建母包。

普通 Editor Play 由 EditorPlayStartup 临时选定 GameHome，显式 `ASTRAL_FOUNDATION_URL` 优先。未指定端点时，优先使用本机通过进程身份校验的签名配对地址。没有可用配对时，内置游戏 API 地址为 `http://127.0.0.1:7728`。游戏 API 与内容 Feed 是不同服务。普通 Editor 和开发 Player 均先检查网络和资源，再账号登录、交换默认区服会话并等待轻触进入；区服列表只在主动点击服务器按钮时出现，不根据 debug 构建或缺少测试标志跳过账号。

Editor 使用当前工作区编译的业务代码。切换本机环境时，应同时核对 `.artifacts/BattleCompat/EditorContent.json`、`ServiceStarter.json`、母包基线、签名资源和服务端战斗规则。显式指定 `ASTRAL_EDITOR_CONTENT` 时，使用与该配置一致的 API。换服务地址可能需要重新输入账号。

在独立 Unity 进程中设置 `ASTRAL_EDITOR_CONTENT`、`ASTRAL_FOUNDATION_URL` 和独立核对的 `ASTRAL_EDITOR_TEST_ARCHIVE` 后，运行 PlayMode 的 `EditorContentTests.SignedDungeonLoadsReadyEnemiesAndRewardTooltip`。该测试实际加载副本怪物索引、配队预制和通用物品弹板。若提示缺少地址，请核对实际挂载的版本与签名清单，单独检查工程收集器无法证明已安装资源可用。

Play 的 SessionState 保存实际 AssignedEndpoint，停止／重载时仅归还自己仍拥有的环境值和起始场景。batch 不改场景或环境；隔离战斗测试可在 Editor 显式跳过入口，但正常启动没有游客路径。登录流程属于稳定启动层，Player 更新须重新构建母包，不能以旧签名包验收新行为。

注册保留邮箱验证码与服务端校验，配置入口见 [SMTP 接入](../../../Docs/Development/SmtpSetup.md)；本轮当前源码及实际账号验收见 [GM 与账号记录](../../../Docs/Delivery/GmAndAccount.md)，较早的端口连接调查见 [历史连接验收](../../../Docs/Delivery/EditorServerFix.md)。


标题「轻触画面开始」只改提示本身，保留当前主题配置与轻触/取消准入。原`pre/ui/title.csb`为EpicSeven/Regular白字、RGB13/90/117的1px outline及独立`renew_pregrow_2.png`宽椭圆，非文字强Underlay。原daum.ttf与现EpicSeven.ttf逐字节相同；Root真实RED后的ForceMeshUpdate日志证实六字均走EpicSeven及原glyphIndex，未落入Noto Sans SC Thin fallback。因此局部取消合成Bold及蓝Underlay，不改两份已有脏font.asset或全局字体。

新`Resources/Entry/StartGlow.png`原样取启动包同PNG（SHA`0c761cac024713b11659985199f99daca0937a047abfe6e3ea6364bec6ab72c9`）；`StartGlowInk.mat`复用已有SourceOverlay的gamma/premultiplied过滤，`StartPromptInk.mat`保留AOT所需OUTLINE_ON变体。运行时只把字缘属性复制到实际字体材质的局部clone，不替换其atlas/metrics，也不改原字体材质。源1px使用现有源文字SDF映射.18并等量FaceDilate保持白面；这个归一化宽度不是已测得的原runtime uniform，仍待实际像素复核。

当前采用启动pre/title候选：源19号×1.5、源坐标中心Y125/720、480×180椭圆×1.5、opacity127；2026-12-03仅把WaitForStartAsync的StartGlow/Start prompt改为标准底部中心锚(.5,0)+anchoredPosition(0,187.5)，尺寸、墨色、原图、动画与实际tap入口保持。GameHome保存CanvasScaler为1920×1080、match-height；EntryScreen挂rootCanvas后自建SafeArea，不重复嵌入调用方safe。login.csb普通/CN分支另有512×176、alpha127/165差异，尚未确认录像最终运行分支。149张连续原像素量测显示约1.893秒重复和暗停；工程拟合仍为.6秒淡出/.3秒暗停/1秒淡入（1.9秒），以unscaled时间共同驱动文字和底光，不能把拟合称为恢复的原作timeline常量。

锚点先取得[实际Before采图1/1](../../../.artifacts/entry-anchor-review/Run01/CaptureBefore.xml)及[canonical有效RED 1fail](../../../.artifacts/entry-anchor-review/Run01/CanonicalRed.xml)，Root再最小修改两Rect，并把旧BlueEllipse的锚点断言更新为bottom+offset合同。[最终联合PlayMode](../../../.artifacts/entry-anchor-review/Run01/Green.xml)实际11/11、0skip（2锚点、4提示、4EntryFlow、1自然采图）；Before/RED不重复计入11。1920×1080、2464×1200、3440×1440、1280×1024四个全safe实际全帧/提示ROI RGB差与角点差均为0。额外left32/right64/bottom96/top24的1920×1080受控inset则共同上移20.833344px，ROI均差2.351261549，是固定safe底距离的明确行为变化，不称像素等价或真实设备安全区通过。五组图已逐组查看，数据、原尺寸PNG及版本身份见[独立对照报告](../../../.artifacts/entry-anchor-review/EntryReview.html)。固定亮态布局夹具与自然动画分开，未覆盖或重标旧147帧。

当前源`64ae28b36a00939d476de8834339902092513090518fb133f4e8da5f5c22f540`的ActualCapture3新自然147帧已另在[ActualReview3](../../../.artifacts/entry-filter-review/TitlePromptFix/ActualReview3/Measurements.json)分析；0.0703783–6.08337355秒、8状态，alpha范围0–0.991693258、文字/底光同步误差最大3.10e-8，暗态受控Prompt/Text/Ellipse各maxDelta0。runtime拟合1.900秒，文字/蓝光相对RGB拟合1.898/1.904秒；蓝光RGB拟合RMS约.113，原片另用独立时长模型约1.896秒/.0169，自由度及归一化基准不同，不作同口径评分。原片字缘/底光及主题仍有差异，不能称逐像素还原。捕获Before/After/ActualCapture3的内容pins一致且匹配镜像字体；当前Main的EpicSeven.asset/ FoundationFont.asset文件hash与捕获版不同，完整版本表已列入报告，本轮未修改字体，不外推这些Main字体文件的表现。自然帧逐页与原片联系图已实际查看，未进行声音听验。

早期字缘/脉冲Graphics RED4例为3fail/1pass/0skip，原PNG与字体保留纯文件合同为RED1fail/2pass→GREEN3/3，保留历史来源，不代替上述11项。ForceMeshUpdate逐字日志、原片身份与CN边界见[TitlePromptFix](../../../.artifacts/entry-filter-review/TitlePromptFix/Reference.md)。普通Main实际入口、真实设备safeArea、Native、新母包与分发仍未验；稳定AOT文件和Resources须随新母包验证，不外推旧Hot60通过。

稳定 AOT 持有验签内容和资源服务。启动时从签名清单读取 `ReplayIdentity.json` 并核对母包、平台、架构和资源包版本。表现契约 2 只接受 `presentationPackage = Foundation` 和已签名的 `yooasset/Foundation/Foundation.version`。契约 1 仍可校验既有发行的独立包标记，保证旧包身份可识别。

回放请求必须与已验证的当前 `archiveId` 完全匹配。匹配时 `ReplayArchives` 只借用当前 Foundation 资源服务和场景服务。借用期间不允许第二个回放，关闭只释放本次借用。编号不同的请求在磁带读取前由战报页提示过期，启动层也拒绝打开。

新客户端不再索引、下载或挂载历史表现包，也不执行旧业务 DLL。当前资源的路径和签名校验仍由更新器完成。历史归档验证接口仅保留给旧格式的独立校验工具。本次 Shared/AOT 修订需要随新母包交付。

正常退出经 `IAppShutdown` 先卸载战斗场景、解除页面绑定，再释放启动层资源；失败卸载保留资源允许重试。Editor 强停有同步停显和 `RuntimeStopped` 回收路径，不等待已经停止的 Unity 帧。

最终原生包仍待验收，不能用隔离回归替代分发证明。文件位置、真实失败及修后记录见[本轮验收](../../../Docs/Delivery/EntryUiReview.md)；构建边界见[热更规范](../../../Docs/Development/HotUpdate.md)。

资源收尾后续独审另发现“父 runtime 关闭后 archive 首次 load 绕过生命周期拒绝”和“取消中的 scene 自动回滚卸载失败未交给可重试 owner”两项 P2，旧 CleanupGreen 7/7 未覆盖。当前只新增 `YooRollbackTests` 三个 focused 用例，并按 Root 授权把原取消回滚直接 await 抽到私有 `RollbackSceneAsync(ILoadedScene)`，行为保持旧版；尚未加入 guard/保留/重试修复，等待 Root 实际 RED。两项准入测试用真实父/未初始化 child，不称完整 native archive 验证；回滚测试用夹具自有真实 Scene 与卸载失败装饰器，不称 SDK 原生故障。源码白名单、故障边界和命令见 `.artifacts/arena-editor-crash/RollbackReady.json` 与 `RollbackTests/Plan.md`；仅隔离 SDK 编译不能称新生命周期已通过。

## 英雄资源分包依赖

YooAssetService实现战斗分包所需的显式清理与卸载失败重试门禁。只收尾自己持有的provider、scene与late-load，EditorSimulate额外等待Unity native unused。更改属于AOT合同，Editor通过和签名分发分别验收。见[接入记录](../../../Docs/Delivery/HeroReleaseBatch1.md)。


2026-12-04 启动页 60 处创建入口改由稳定 AOT 的单个 `EntryLayout` 按具名区域维护标准锚点；页面释放时移除对应布局项，安全区、背景 ARF 和 `EntryScreen.progressFill` 的下载比例仍由各自拥有者维护，`EntryFlow` 与登录业务未改。实际 PlayMode 2/2 通过，18 个状态 × 5 次比例/缩放上下文共 90 帧、1710 个节点，独立 7020 组角点比较最大误差 0.000273 px，低于 0.003 px，原生子项、字体/字段状态及 52 份资源/meta 保持；证据为 `.artifacts/entry-anchor-review/Product/ActualAudit.json`。这项稳定层修改须随新 AOT 母包验证，当前仅完成节点验收，未验证 HTTP 登录、IL2CPP、音画，未打包或分发。

## 2026-12-05 内容61最小母包与回放路径边界

新母包启动从ContentRelease取得可信存储边界，历史hint使用显式store与版本；hint只用于定位，实际加载仍重新验签及哈希。缓存stage、copy与cleanup检查限制在自有根，允许根外的合法OS父junction，拒绝根本身及内部链接。Bootstrap已在独立UnityPackB06编译及HybridCLR环境检查通过；Player打包与冷启动仍在执行。见[本轮构建](../../../Docs/Delivery/WindowsR61.md)。

## 旧版回放缓存位置

旧版 Player 曾将历史回放表现放在 `Application.persistentDataPath/ReplayCache`，开发包也可能使用 `ASTRAL_REPLAY_CACHE` 或 `D:/AstralOathData/ReplayCache`。现行客户端不依赖这些目录，也不会自动删除已有文件。
