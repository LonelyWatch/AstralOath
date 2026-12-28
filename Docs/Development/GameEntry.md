# 游戏入口、账号与更新

## 首次进入新版本

标题主题的公告字段由 `Config/Tables/entry_title_themes.csv` 提供。更新时将本次改动放在首段，保留带资源号的历史摘要。新版本首次进入登录前显示一个顶栏、一个左侧栏目和独立滚动的正文。关闭后写入设备的已读记录，同一资源号再次进入跳过。

## Unity 编辑器连接与账号登录

默认本机游戏 API 为 `http://127.0.0.1:7728`，显式进程环境 `ASTRAL_FOUNDATION_URL` 优先。普通 Editor 与开发构建必须使用账号登录，不再由 Debug 或缺少测试标志选择游客。编辑器适配器选择 GameHome，停止 Play 后恢复原场景和自有环境设置；batch 保持显式测试配置。

健康检查用`/health/live`与`/health/ready`，版本检查为`/api/entry/version`；裸`/health`不是本服务端点。内容 Feed 端口不能填作游戏 API。较早的连接排查曾验证 Editor 访客／内置资源进入主页；该历史证据不适用于本轮必须账号的正常流程，也不替代签名下载或 Player 验收。[具体红绿与边界](../Delivery/EditorServerFix.md)


游戏首场景是 `Assets/Game/Modules/Home/Scenes/GameHome.unity`，可从 **Tools → 游戏主页 → 打开启动场景** 打开。

普通 Editor、Development 和 Release 均先严格探测游戏服务，再检查签名资源。无法连接时显示退出／重试；有资源更新时明确确认下载；资源可用后显示账号表单，预填上次成功登录的账号和受平台保护的密码。没有游客或旧服务失败放行。认证及默认区服令牌交换后直接停在轻触页；点击右下角“不凋零的回忆”才打开当前单区服列表，返回后仍等待轻触。

本机记忆在 Windows 使用当前用户 DPAPI，Android 使用 Keystore AES-GCM 与 no-backup 目录；密码不明文保存到文件、PlayerPrefs、日志、配置或命令行，游戏令牌只在进程中。失败和取消不覆盖最后成功记录，关闭和取消即时清空自己的旧输入。平台不支持安全设施时保持手工登录。源码及设备待验边界见[登录记录](../Delivery/LoginFlow.md)。

## 发布边界

- 首场景、`Bootstrap/Entry*.cs`、`Bootstrap/Resources/Entry/` 内的标题图、字号样式及按钮、公共输入反馈和启动界面所需的字体由母包提供。它们在启动业务程序集、初始化 YooAsset 之前即可使用。改动启动样式、更新状态逻辑或账号请求协议需要重新发布母包。
- 资源准备后的活动背景从经校验的 Foundation YooAsset 包加载。改动 `Config/Tables/entry_title_themes.csv` 的 `current` 行即可换图；图片放入 `Assets/Game/Modules/Home/Res/Textures/Entry/`，文件名遵守项目 PascalCase 规则，原始地址保持稳定。用 **Tools → 导表** 生成客户端配置；导表校验文件存在与唯一，构建确认配置和 Sprite 都有正确资源地址。首张配置使用 `entry/backgrounds/26_halloween_bg`；若配置或图不可读，则保留母包里的湖景。
- 资源来源和校验记录见 `Assets/Game/Bootstrap/EntryAssetSources.json`。启动背景使用已解包 CFX 的原始图层合成静帧，活动背景是参考图的原始图。目前源包只有英文 Logo；未用参考截图直接裁切素材。

- 外观以 `title.csb` 的节点为资源来源。补丁面板使用 `n_patch_ask_popup/window_frame` 对应的 `renew_popup_bg_2.png`，面板透明度为 216/255，背景黑色遮罩为 127/255。Unity 线性色彩项目按原界面透过的亮度换算这两层透明度；选服使用另一张 `renew_popup_bg.png`。圆角绿钮沿用原始轮廓和按下素材，正常态加强暗部与底部高光；补丁按钮文字使用偏暗的常规字重。
- 启动页通过首场景的 `entryFont` 明确引用 Common 的 `EpicSeven.asset`。其源字体与启动包 `font/daum.ttf` 哈希一致；原包布局额外引用的 `daum_zl.ttf` 不在当前解包目录。共享的 Foundation 演示字体保持原样。

## 服务端配置

先应用 MySQL 迁移 `009_entry_account.sql` 与 `010_player_inventory.sql`。账号选服成功时为当前区服初始化英雄背包，客户端通过已选区服的会话读取。正常服务不允许游客，新建与既有游客会话均被拒绝。[背包方案](../Plans/HeroInventory.md)在首场景的 `FoundationBootstrap` 设置服务地址 `baseUrl`，本机也可临时用 `ASTRAL_FOUNDATION_URL` 指向测试服务。生产服务使用 HTTPS。已有内容 CDN 的清单、签名 URL 与公钥仍按[客户端地基](../Architecture/Client.md)配置；这三项要成组配置。普通完整包三项为空时使用内置资源，仍查询服务端最低应用版本。Windows 最小母包从构建时固定的公开配置获取端点。首次启动下载配套签名资源。

- `Entry__MinimumAppVersion` 控制强更，例如 `1.0.1`；为空时不要求强更。版本低于门槛时显示「请前往QQ群下载最新版」，停止进入大厅与下载热更。服务端选服接口再次检查版本以处理配置在两步之间发生变化的情况。应先确认新版安装包已在 QQ 群提供，再上调最低版本。
- SMTP 配置包括 `Entry__Smtp__Host`、`Entry__Smtp__Port`、`Entry__Smtp__From` 和服务商要求的 `Entry__Smtp__Username`、`Entry__Smtp__Password`。默认端口 587，通过 STARTTLS 发信。验证码及认证信息不会写入客户端首选项或操作日志。凭据配置在服务进程环境中。
- `Entry__AllowLegacyArenaGuests` 默认 `false`；只有隔离的历史协议测试显式配置 `true`。注册采用邮箱验证码、账号与密码，再由选服接口签发游戏会话。真实 SMTP 开通与本机隐藏输入步骤见 [SMTP 接入](SmtpSetup.md)。

## 热更操作与验收

R86 使用 Windows、Android 0.4.2，Android 内部版本号为 5。R85 继续使用 0.4.1。更新启动代码需要更换客户端，强更包必须提升应用版本号并同步调整 `StageHost` 的 `MinimumPlayer`。资源版本、母包标识或 Android 内部版本号不会触发入口的最低应用版本判断。仅替换待发布目录不会改变正在运行的 R85。

在隔离环境检查 `/api/entry/version` 返回 0.4.2，再用 0.4.1 验证「当前客户端版本过低」和最低版本号在资源检查前显示。0.4.2 应通过门槛并继续检查资源。新版本对外开放前备好双端安装包，保留旧资源供增量更新复用。

强更通过后，客户端先获取并验签清单，才会计算还缺多少下载内容。缺少内容时弹出「更新补丁」，列出补丁大小，点「进行」才请求资源文件；点「取消」后提供重新检查或退出，不进入认证与主页。当前资源版本继续有效。已有部分文件时走原有续传。下载页面显示完成量、总量、速率和百分比，然后等待完整性校验与业务代码预检。安装并校验新资源后显示「更新完成」，点「退出游戏」后重新打开即可启用。再次启动可使用已安装的同版资源。所有正常入口在资源和主题准备后完成账号准入，轻触后才进入主页；补丁失败提供重试或退出。版本标识 `App:` 取自本机应用版本，`R:` 在初始显示安装包内置版本，资源准备后显示实际使用的资源版本。

- 共享内容回归：`dotnet run --project Tests/Content`，验证签名错误、空间不足、断点、取消前无资源网络请求、确认后字节进度、版本可恢复。
- Unity 验证：在 PlayMode 运行 `EntryFlowTests` 与 `EntryScreenTests`，验证默认账号表单、注册返回时清除密码和验证码、选服返回、版本过旧或版本接口缺失时不准入、默认区服准入后等待轻触，以及更新弹窗的确认、取消和生命周期。
- 发布前分别使用 Windows 和 Android IL2CPP 母包与**同母包签名热更**演练：无更新 → 触发强更 → 热更取消 → 下载中断重开 → 更新完成提示 → 退出重开进入主页。当前母包上线后再验证真实 SMTP 发信，不用编辑器预览替代设备验证。
