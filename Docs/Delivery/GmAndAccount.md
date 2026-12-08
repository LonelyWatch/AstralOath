# GM 左右布局与账号准入

## 2026-12-08 范围与依据

按用户明确要求，将 GM 主分类移到左侧、功能放到右侧，保留现有深色、按钮、库存子类与底栏。参考是已实际查看的项目开发工具旧图及当前源的同态采图，不宣称 GM 来自原游戏界面。当前源码阶段默认关闭游客；创建本机测试账号，并检查注册、选服与最新英雄发放。

基线为 `30292164`。六份原有字体、材质与导入设置不在本轮修改范围。没有修改旧账号库、关机、打包或部署正式环境。Root 未恢复已取消的跨聊天协作；并行子任务仅属于本聊天。

## GM 图像与布局

[可打开的三尺寸、十状态对照](../../.artifacts/GmLayoutFix/Review.html) 直接引用 60 张原 PNG，包含 1920×1080、2464×1200、1280×1024。资源、库存三子类、滚动到底、锻造、邮件编辑／冻结长文及诊断均逐张查看。左右区分开，主类选择高亮、滚动末项、状态及底栏无重叠；不新增音效或动画，未进行听感验收。

- [修改前当前源采图](../../.artifacts/GmLayoutFix/Before/Rects.json)：生产 Binder／WindowCoordinator，内存 HTTP 夹具，零经济写。更早的同步邮件截图只拍到悬浮入口，已排除。
- [三例真 RED](../../.artifacts/PreviewApiFix/GmLayoutRed/Results.xml)：均准确败在旧横排分类中心位置，不是编译失败。
- [最终三十态](../../.artifacts/GmLayoutFix/After2/Rects.json)：固定输入与当前源，真实渲染，未生成示意图替代实机。
- [独立预制审计](../../.artifacts/GmLayoutFix/Preservation.json)：778 YAML 文档身份、顺序和 meta 保留；128 个实际变化的 Rect 仅改四个布局字段，原 139 个 owner 的所有权保持。

## 最新英雄与实际账号

旧 R66 的实际 Host 只含 130 人，当前目录 140；差集恰为最新十人。GM 列表来自服务端，名称来自客户端 HomeHeroArt，不能靠修改客户端白名单补齐旧 Host。当前规则仍隐藏三名尚未开放角色，因此可发目录是 137，不是 140。[来源与差集](../../.artifacts/GmLayoutFix/HeroSource.json)

新独立本机 Host 在 `127.0.0.1:7728`，MySQL 33591，仅用于本轮开发账号；没有迁移或替换旧玩家库。已真实注册 demo01、demo02、demo03。凭据仅保存在本机 Private 目录并单独交给用户，不纳入 Git。仅 demo01 实际获发一名 `c4003`；其余两个账号没有 GM 发奖。[真实 HTTP 62 项断言](../../.artifacts/AccountLoginFix/HTTPReceipt.json)

Unity 正常入口真实使用 demo02 完成登录、区服选择、资源检查、轻触、主页和最新英雄搜索，不依赖游客或夹具替代服务。[登录](../../.artifacts/AccountLoginFix/UnityFrames3/Login.png) · [选服](../../.artifacts/AccountLoginFix/UnityFrames3/Realm.png) · [轻触](../../.artifacts/AccountLoginFix/UnityFrames3/Ready.png) · [最新英雄](../../.artifacts/AccountLoginFix/UnityFrames3/NewestHero.png)

## 注册、选服与验证边界

服务端默认禁止新建游客，并拒绝既有游客令牌访问房间、库存、GM 和选服。客户端删除正常启动的游客分支；缺少版本接口不再静默准入。注册仍需邮箱验证码，测试已覆盖错误密码、错误或重放验证码、重复账号、缺会话、错误区服与重复选服身份／初始库存一致。注册返回登录时清除密码和验证码。

服务器定向真库 68/68 与完整独立库 2790/2790、零跳过均通过。第一次无库回归的旧访客测试失败，已仅对受控 fixture 显式启用访客；第一次与常驻 Host 共用测试 schema 的两个观战测试失败保留，最终改用独立测试实例验全套，没有改业务断言。[服务端收据](../../.artifacts/AccountLoginFix/Completion.json) · [最终 TRX](../../.artifacts/AccountLoginFix/ServerDbIsolated/Full.trx)

Unity 联合 PlayMode 最终 9/9、零跳过，含账号流程七项、真实账号一项和 GM 采图一项；后续仅补等待淡入结束后采图的真实账号复验 1/1。首次真实账号 QA 错把 prefab 克隆名当作原名，且未等待卸载，导致该例与随后一例受污染而失败；已修正测试查找和 UnityTearDown，保留原失败，未通过改产品隐藏问题。[首次失败](../../.artifacts/PreviewApiFix/AccountAndGmGreen/Results.xml) · [联合通过](../../.artifacts/PreviewApiFix/AccountAndGmGreen2/Results.xml) · [最终真实账号](../../.artifacts/PreviewApiFix/AccountLiveFinal/Results.xml)

GM／启动 EditMode 初次 19 通过、7 条环境条件跳过：已有签名配对文件触发六项跳过，另缺 live 检查开关。GM 布局与邮件合同 12 项当次通过；原配对文件按 SHA 暂存后，启动专项实际 14/14、零跳过，结束恢复原文件字节。[初次条件边界](../../.artifacts/PreviewApiFix/GmAndStartupGreen/Results.xml) · [隔离复验](../../.artifacts/PreviewApiFix/StartupIsolatedGreen/Results.xml)

## SMTP 与待办

本机邮件捕获已验证完整注册流程；随后真实 QQ 邮箱 SMTP 已配置并实际发送，用户确认收到。发送与外网注册的边界、凭据保存和启用步骤见 [SMTP 步骤](../Development/SmtpSetup.md)及下节本轮记录。

稳定启动层与 Common 的布局控制器有改动，Player 必须使用新母包；本轮仅源码、本机 Host 与 Unity 验收，旧 R66 不会自动获得这些修改。新的全平台安装、外网验证码注册、听感与原生 Player 验收均未执行。

工作区保全另有边界：验收期间原本干净的 HeroInventory 出现序列化重排、float32 等价格式变化及三个约 1.85e-6 的位置覆盖。已保存原／后字节、按 YAML 身份和 override 键审计，再恢复任务初始的干净 HEAD，不把它混入本轮。EpicSeven 字体当前 SHA 与任务初始不同，初始字节没有精确副本，写入来源未完整定位；保留当前用户工作区字体及观察副本，排除提交，不用旧镜像覆盖。其他五份既有资源的 SHA 仍一致。因此不声称所有外部资源字节不变，也不将这些截图外推为干净字体或 Player 验收。[保全审计](../../.artifacts/PreviewApiFix/WipAudit/Disposition.json)

## 测试账号口令与真实发信

按用户后续要求，三个 demo 账号的口令统一重置。仅修改本任务 33591 的独立 schema 中三个精确用户名／邮箱匹配的账号，保持身份及业务数据；使用各自随机盐与原 PBKDF2-SHA256 600000 次迭代，原入口及游戏会话同时撤销。私有凭据文件已同步，口令不写入本报告。[定点重置收据](../../.artifacts/AccountLoginFix/ResetReceipt.json)

`Server/Host/Entry/EntryEndpoints.cs:87` 原先把注册的 12 字符下限用于登录，导致数据库中正确的六字符摘要也返回 401。现登录只校验非空及最多 128 字符，仍执行 `EntryStore.Login` 的真实摘要比较；注册的 12–128 字符策略未改。`Server/Tests/EntryAccountTests.cs:115` 新用例先正常注册随机账号，再在隔离库设置短摘要，覆盖正确登录／同身份选服、错误短口令、空值、超长输入及短口令注册拒绝，没有生产账号特例。

实际 [RED](../../.artifacts/AccountLoginFix/ShortPassword/Red3/Red.trx) 为正确短口令收到 401；此前两次测试清理 FK 错误保留，未当作业务 RED。最终 [账号专项](../../.artifacts/AccountLoginFix/ShortPassword/Green/Green.trx) 6/6、[完整独立 MySQL](../../.artifacts/AccountLoginFix/ShortPassword/Full/Full.trx) 2791/2791、零跳过。重建并仅重启本任务 7728 Host 后，三个实际账号的用户名／邮箱登录、选服身份一致、背包读取、旧口令失效及注册边界合计 [23/23 断言](../../.artifacts/AccountLoginFix/ShortPassword/LiveReceipt.json) 通过。此次没有启动 Unity 或改 UI，按行为及数据验收，不复用旧截图冒充本轮口令验证。

邮箱授权码以 Windows DPAPI 保存在本机 Private 下，仅通过子 Host 环境传入。正常验证码接口向用户指定邮箱发送一次，SMTP 接受后返回 204，挑战变为可用；用户随后确认实际收到。[发信收据](../../.artifacts/AccountLoginFix/RealSmtpReceipt.json)与[收件确认](../../.artifacts/AccountLoginFix/SmtpInboxConfirmation.json)。尚未用该外网验证码完成新账号注册，不读取或保存邮件正文及验证码，也未打包或部署其他环境。

## 文件入口

- `Assets/Game/Common/GmPanelLayout.cs`、`Assets/Game/Editor/ArenaUiBuilder.DevelopmentGm.cs` 与 `.Mail.cs`：五主分类及功能区域坐标；`GmAnchorAuthor.RefreshLayout` 窄刷新 `DevelopmentGmWindow.prefab`，不是全量重建场景。
- `Assets/Game/Bootstrap/EntryFlow.cs`、`FoundationBootstrap.cs`：正常启动仅账号路径；`Assets/Game/Editor/EditorPlayStartup.cs`：默认 7728 和原有租约恢复。
- `Server/Host/Arena/ArenaEndpoints.cs`：游客策略默认关闭；现有 `ArenaStore.Authenticate` 同时执行旧令牌限制，没有新增另一套鉴权。
- `DevelopmentGmLayoutTests`、`GmAnchorProbe`：布局红绿与实际 GM Binder 采图；`EntryFlowTests`、`EditorPlayStartupTests`、`AccountLiveTests`：账号、选服、生命周期和真实本机账户。
- 服务端 `EntryAccountTests` 与五份显式访客测试 fixture：新默认合同、真实注册／旧游客拒绝和受控旧协议行为。精确源文件及 SHA 在 [SourceReceipt](../../.artifacts/AccountLoginFix/SourceReceipt.json)。
- 根、Bootstrap、Common、FoundationDemo、Server README、GameEntry、ChangeLog 与 ProjectStatus 同批维护；[SMTP 指南](../Development/SmtpSetup.md) 对应当前工作区的本机辅助脚本，凭据及构建产物不纳入 Git。
