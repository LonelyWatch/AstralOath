# Arena

`BattleRecords`普通View/Binder通过认证GET读取本人/全区20条游标页，详情和回放分开；`StartupNavigation.Records`接目录原预留入口。原 `pvplive_history_item`、`inbattle_replay` 和官方回放帮助图作为依据，原控件最小切图5张；未提交战斗指令或奖励。后端732项副库通过、入口/磁带合同已跑；真实列表及两模式回放截图、历史资源和最终Player待验，见[本轮证据](../../../../Docs/Delivery/EntryUiReview.md)。

HeroRosterFilter保留既有GUID与 `arena/hero-roster-filter` 地址，新增主页主英雄入口共用，能力值改为独立子列表；模拟战与编队分别按其数据能力启用排序。20项原套装选择保留，当前只有Shared实际支持的速度/暴击可用，其余置灰；编队通过Common `AcceptSets`匹配真实生效套装，避免多选变为不筛。未改变战斗套装规则或未实现的锁定/亲密度/刻印数据。来源、失败回执及未完成图形/Player验收见[筛选方案](../../../../Docs/Plans/RosterFilter.md)。

本轮命名与共用UI同步：节点规范名与源资源/服务端身份分离，绑定key和稳定地址保持；相关资源读取改用公共source key，Editor物理路径经NameMap边界。人物亮度、共享徽章、通用提示、实际红绿回执及未完成的文件迁移/Player验收见[实施记录](../../../../Docs/Plans/UiNameRepair.md)。当前已分发仍为R59，不能用历史Player结果验收新源。

## 2026-12-01 公共英雄数字与提示修订

普通竞技场、首通阵容和两药候选共用的 `HeroLevelBadge` 改为 `value(GameText)` 与两参 `HeroLevelBadgeBinder.Show`；小徽标仍显示 `01`。模拟战队伍槽保留 levelRoot 外壳，用 `levelValue(GameText)` 显示原不补零的等级。模拟战宽卡的速度和持有英雄宽卡的战力分别使用公共卡的 speed/power 文本，保留原格式、透明边和布局步距，不再读取 speed0..2、power0..6 或数字 Image 库。两份位图字体材质使用 Common `SourceBitmapNumber`，只包装原 UI pass 并补 TMP 元数据；四个 UI 裁切变体由 SourceTextVariants 保留。MAX、星图、段位图标与倒计时演出不作数字字体替换。

英雄详情、两药与战斗的技能提示由热更 `InspectionPanel` 复用 AOT 卡片排版，主卡竖向中心对齐技能中心，关联说明整体避让安全区。相关预制/生成器与运行时必须同批更新；Common AOT 合同改变要求新母包，不能向旧 R52 母包直接下发这组新预制。依据见[本轮计划](../../../../Docs/Plans/HeroUiEntryFollowup.md)，截图、失败/修后回执与新母包构建状态见 [R60 交付](../../../../Docs/Delivery/R60UiFollowup.md)。当前新母包待构建，不称本轮 Player 已通过。

R59 签名包再生成目录/编队预制以同步共用控件引用，继续使用原有 GUID。签名来源使用实际隔离编辑器工程；48 项完整图形回归含目录刷新、权威钱包和英雄列表，原 R52 入口已升级 R59，Windows 胜利、失败与开场战败实际通过，原生钱包与页内数字比对一致；[本轮回执与残差](../../../../Docs/Delivery/R59UiReview.md)。

立绘合成着色器支持用两层有色渐变的原始透明度，还原 sRGB 前景。背包的两种灵药在人物材质上启用 `SOURCE_GAMMA_RAMPS`；竞技场选禁沿用现有材质。渐变贴图、颜色、位置均由使用它的窗口传入。[两药对照与像素测量](../Home/README.md#背包图鉴与签到的弹板交互)

R57 的普通竞技场目录、备战和模拟战目录继续嵌套 Home 的 `AccountHeader.prefab`，标题及帮助使用同一生成辅助方法。顶栏图标、货币字基线和内距在 2464×1200 的原片有效画幅下复核。备战的标题变化随 `ArenaTower.prefab` 重生成，既有预制 GUID 保留。[逐页顶栏与状态对照](../../../../Docs/Delivery/N20261130HGroAArB3F6.html#header-tower)

[R56 竞技场与战后统计截图](../../../../Docs/Delivery/N20261130HGroAArB3F6.html#battle)收录了原片和工程中的开窗、关窗与三个统计页签。可对照内容出现的时序、板框和图表占比。

关卡列表按服务端返回的每个防守英雄显示实际星级和等级，角色详情复用通用英雄面板。攻方备战战力读取该实例的实际觉醒，开场以服务端冻结的阵容为准。[百关配置](../../../../Config/ArenaTower/README.md)

竞技场关卡的入口复用模拟战目录外壳。中央按原版 34 秒画面显示三行，100 关使用滚动行复用；公开的关卡只能按已有解锁进度挑战。备战目录支持按名字搜索持有英雄。首通放大镜只展示已经冻结的双方阵容。参见[原版、修前与对照标尺](../../../../Docs/Development/AreTowVisuRevisi3138.md)。

固定防守关卡使用 `ArenaTower.prefab` / `ArenaTower` / `ArenaTowerBinder`。参考本次用户录像 02:11 交战对手列表及 03:26 左右对阵编队、04:29 攻击指南；首通阵容页按用户要求显示个人队伍，项目将中栏换为固定可滚动百关，打开时滚动到当前关（通完后到最后一关）。选关、组队、首通阵容查看和侧栏使用独立作用域；对战记录先保留第三项，商店、模拟战及进入战场由 Foundation 组合。详见 [服务端接口、阵容和奖励](../../../../Server/Host/ArenaTower/README.md)。

编队背景取自 `Res/Textures/Tower/BasePvp.png`，双方阵型地板取自 `Res/Textures/Draft/hero_config_*.png`，中央使用已有的 `_battle_pvp_icon_vs.png`。两侧模型、持有英雄目录的卡绘和星星分别复用 `Configs/ArenaDraftArt.asset` 和 `Res/Textures/Draft/TeamBadges/CmIconStarJ.png`。首通放大镜按服务器记录显示当时双方阵容，使用居中固定尺寸的通用样式底板。按钮沿用通用反馈。

PlayMode 用例 `ArenaTowerPageTests.ScrollsToCurrentStageAndRoutesClearTeamAndOwnedFormationIndependently` 从相同的 100 关运行表载入，构造已过第 54 关的账号状态，核对第 55 关位于视口、上下关权限、首通阵容、可编辑出战队伍与三个侧栏入口。设置 `ASTRAL_TOWER_CAPTURE_DIR` 为 D 盘目录可在带图形设备的 Editor 中输出关卡列表、首通阵容、对阵编队三张受控图。三张图采用测试账号及回调，真实账号进度、奖励和重启恢复在 Server 测试中独立验收。

11/28追加房间右侧「频道 / 竞技场」双页签。左签通过Foundation注入的`ConfigurePublicChannel`组合回调打开现有公共频道Binder/Session的内嵌模式，右签继续房间成员/房间聊天；切换不重新创建房间事件连接。公共页有独立`WindowCoordinator`和开窗`BindingScope`，回竞技场/离房取消并释放公共页，登录Owner继续唯一公共频道观察。Arena运行时没有新增对ChannelChat的程序集引用。

频道签计数与公共顶栏共用登录未读，并复用Common `NotificationBadge`和原数字字库。初次历史不计未读、看旧消息不清新消息、实际显示到底才按频道/ID确认；具体项目行为见[ChannelChat](../ChannelChat/README.md)。实际查看了原11/28录屏32.000s频道框架及本轮用户房间修前截图，数字角标沿用既有top_bar素材；图片和调查在`.artifacts/identity-social-followup/chat/`。本轮按用户明确指示跳过回归、待协调者打包供用户自行验收；新增先行测试未执行，未将源码或预制生成视为原生/视觉/音效通过。

房间表情/预禁人数/禁用保护三处全屏关闭按钮在Binder运行时启用既有`KeepBrightnessOnPress=true`，防止点击空白时整块内容被递归压暗；不改Common，普通小按钮仍保留点击反馈。

11月28日修复开发游客首次连接并发：Home库存、邮件、资料与聊天预取并行调用同一个 `ArenaApi.GetSessionTokenAsync` 时，旧版在首次回执前会发送多次同名 `POST /api/arena/sessions`。R45原生日志中两条 `Social preparation: ArenaRequestException` 均从Bearer建立链抛出；隔离QA服务对应记录MySQL1213死锁与两次503，并非资料/聊天未登录的预期拒绝。正常登录入口已有 `GameAccountSession`，直接复用区服会话，不经过游客创建。

`ArenaApi` 现在按实例用 `SemaphoreSlim` 串行建立首次会话，成功后所有等待者复用；失败或创建者取消会释放闸门，后续调用可重试。每个等待者分别观察自己的取消、入口owner与API关闭，取消一个排队窗口不影响创建者；Dispose先取消在途及排队连接，再关闭HTTP客户端。闸门与关闭信号均不使用原生WaitHandle，在仍可能进入finally释放时不主动Dispose这两个纯托管对象，随API实例回收，调用自身的linkedCTS/注册在作用域结束时释放。

新增真实传输边界回归 `Tests/PlayMode/ArenaConnectionTests.cs`，通过注入 `HttpMessageHandler` 门控并发请求，覆盖8个Bearer仅一次建立、首次503后重试、取消等待者、取消创建者后重试、owner取消及Dispose在途竞态。协调者实际修前RED6项2过4失败：请求数分别8/2/4，Dispose抛 `ArenaRequestException unavailable`；修后PlayMode联合GREEN27/27、0跳过，其中新增6/6，并包含ArenaDirectory、HomeStartup、ChatBinder及ProfileBinder既有回归。实际回执位于 `.artifacts/home-social-visual-fix/arena-connection-red46.xml/.log` 与 `arena-connection-green46.xml/.log`。R46原生冷启动日志和签名交付仍待协调者执行，不将Editor检查称为原生或已分发通过。本项是连接行为修复，无新增视觉或音效。

共享中文目录`Configs/ArenaZhHans.json`本轮新增`home.gear.combatPower`与`home.gear.manageChangeSummary`，供Home换装战力确认使用；Arena选禁与战斗流程没有因此变更。原版布局、项目CP规则及验收边界见[装备复核](../../../../Docs/Delivery/EquipmentFollowup.md)。

共用 `arena-zh-hans.json` 新增普通装备强化、结果返粉及开发GM各部位强化材料的稳定中文key，供Home/Foundation使用；竞技场规则未改。[强化实现与边界](../../../../Docs/Development/EquipmentEnhancement.md)

主页共用的简中文案表 `Configs/ArenaZhHans.json` 补齐装备套装效果、管理页主副能力值和英雄搜索提示；本轮仅调整这些 Home 使用的文案，不改变竞技场权威规则。[原素材复核](../../../../Docs/Development/UiMaterialReference.md)

预禁确认的短闪只跟随当次被点击的头像，镜像头像直接更新禁用标记，避免大面积白光覆盖邻格。原帧、运行截图和验证范围见 [本轮复核](../../../../Docs/Delivery/EquipBattleRevieD89B.md)。

选人立绘、阵型模型和预禁展示的离屏目标跟随画布上的实际像素。双人预禁按每张 4K 像素面积限制内存，完成过渡后释放隐藏立绘。[显示尺寸、原帧及验证](../../../../Docs/Delivery/ClientImageQuality.md)

选禁切换时，Windows 房间事件流的读取可能以三层异常结束。房间已关闭时按生命周期取消读取，仍在房间时走现有的事件游标续接。两条分支分别用原生日志的异常链回归。[复现与验证](../../../../Docs/Delivery/BattleFollowup.md)

共享中文词表包含开发版 GM 窗口的资源、库存、诊断和错误提示键，窗口与网络调用由 FoundationDemo 持有。

房间事件流和选禁请求按请求生命周期处理 Windows 套接字中止。离房取消会退出等待，活跃房间的传输故障进入重连并补消息。选人卡条与英雄页共用跨卡音效。[原声核对](../../../../Docs/Development/RosterScrollAudio.md)

与 Home 共用的中文资源 `Configs/ArenaZhHans.json` 提供神器配戴、筛选、容量上限、技能等级及已收录神器的背景短述。装备页的操作不触发竞技场流程。

普通训练装的描述按模板 ID 存在 `home.gear.description.*`，由背包、配戴和管理详情共用。七件训练装使用本项目文案，切换同部位的两把武器也会更新描述。

首页装备背包、单槽配戴和管理页沿用本模块的中文词库 `Configs/ArenaZhHans.json`。单槽区分「配戴中」「选择中」和两种空状态，管理页使用「当前属性」「预览属性」「更换装备」。各状态与录屏的对应关系见[装备界面参考](../../../../Docs/Development/EquipmentUiReference.md)。

与主页共用的简体中文表 `Configs/ArenaZhHans.json` 中，`home.gear.*` 用于英雄装备槽、背包筛选、穿脱确认和库存冲突提示。[主页装备界面](../Home/README.md)

预禁头像的五个叠加粒子发射器沿用原素材的源透明度混合。落章初始仍可宽幅闪白，之后白芯收缩，红色斜杠显现。主列表和最近选择均按最终画面中头像及邻位的覆盖率回归。[录像逐帧对照](../../../../Docs/Delivery/PrebanFlashR24.md)

预禁英雄的选择效果读取原包 `ui_pre_banned.cfx`，主列表、最近选择使用同一落章和三层粒子。底部头像显示已选阵容。全屏揭示期间两半立绘向相反方向连续移动，每组间隔 28 个录像帧，中央印章贯穿两组。战斗场景预载从揭示结束后开始。卡片列表共用底板投影，选人槽的横头像按原图高度对齐，可容纳薇薇安较宽的透明留白。[录像与验收](../../../../Docs/Delivery/BattleAndSummonR23.md)

模拟战选人期间，己方行动点亮左侧蓝弧，对方行动点亮右侧红弧，另一侧露出暗金属框。换手时切边，同方连续选人或切换预览会接着当前亮暗周期播放。卡槽确认闪光有独立的生命周期。右侧目录与英雄详情共用卡片排列及吸附行为。[原版画面及复现](../../../../Docs/Development/ArenaDraft.md#角色滑条与引导光复核)

战场预载导致单帧耗时较长时，预禁揭示每帧最多推进 0.10 秒，确保逐组显示立绘、灰化和收起。服务端的选人时间仍按权威截止时间计算。结算后由登录导航选择大厅或仍有效的房间，再恢复 Canvas，房间恢复时跳过已经退出的该次对局。

正式启动完成登录和选服后，竞技场沿用该区服发放的会话和稳定玩家 ID。测试期使用服务端发放的访客会话，是否开放由服务端配置控制。 [游戏入口和区服会话](../../../../Docs/Development/GameEntry.md)

模拟战目录、创建房间弹窗和房间页由独立 View/Binder 管理。目录用 ScrollRect 支持鼠标滚轮与触屏拖动。更新目录从服务端查询，可按公开状态、人数、最近创建和房名筛选。创建房名最多 28 字，支持四位数字密码、聊天开关、五个规则选项。进入「基本」房间后，房主可从顶部按钮设置预禁人数（0–3）和第三手禁用保护，在两个席位资料下方勾选一方先手。变更时房间聊天显示系统提示，两席准备复位。客席重新准备后房主可以开始，双方进入选禁。双方确认阵型后，竞技场通过当前 Foundation 资源包进入战斗。详细流程见 [联机选禁与入场](../../../../Docs/Development/ArenaDraft.md)。

区服正式账号的会话同时用于竞技场与英雄背包。测试直进时，由主页启动组合层复用当前竞技场的访客会话。选禁仍使用原有模拟战模板目录，持有英雄背包的实例不参与该规则。

房间打开后向 `GET /api/arena/rooms/{id}/events` 建立一条带区服会话的 NDJSON 连接。`sync` 在首次连接和重连时对齐成员、基本规则的选禁状态与聊天。`room` 更新成员和选禁状态，`chat` 从已展示的历史游标继续读取。消息按 ID 排序去重，发送者立即显示发送回执，回执不会跳过其他玩家较早的消息。服务端每 15 秒检查会话与成员租约并发送心跳；客户端据此更新聊天的相对时间，健康连接每两分钟再做一次完整校准。离开页面会取消订阅及在途读取。

断线后按 1、2、4、8、15 秒退避重连。事件接口不可用时，客户端约每 30 至 45 秒读取房间、草案和聊天，兼容既有房间租约。账号失去房间资格时返回目录。专项 PlayMode `ArenaRoomEventTests` 使用真实房间预制体验证空闲时请求数、拆包与连续通知、聊天补读和关窗后释放连接。

房间长连接使用 0.1.23 母包现有的 HTTP 传输。业务请求共用原有客户端，通知触发的房间、消息和草案补读顺序执行。该母包已裁掉修改 `ServicePoint.ConnectionLimit` 的接口。

事件订阅沿用普通竞技场请求的 `TryAddWithoutValidation`，将固定的 `Accept: application/x-ndjson` 写到请求头。R25 曾在房间已经创建、准备建立订阅时报告 `MissingMethodException`。0.1.23 Windows 母包保留了 `MediaTypeWithQualityHeaderValue` 类型和无参构造方法，裁掉了接收一个字符串的构造方法。发布验证须在已分发母包中实际创建、加入房间，并收到另一位玩家的聊天。

目录由玩家手动更新。设密房间从目录打开独立的 `ArenaPasswordEntry` 预制体。密码保留四位数字，在弹窗确认时提交到服务器，接口只返回是否设密。无效密码、房间操作被拒绝和创建参数错误显示共用的底栏提示并播放禁止音。会话由服务端发放，客户端在同一进程内持有令牌。网络使用与 Foundation 一致的 HTTPS 或本机回环 HTTP 地址。竞技场复用同一个托管 HTTP 客户端发送请求，回环地址直连，请求取消随窗口和入口生命周期传播，退出入口时释放连接。

`arena/directory`、`arena/create-room`、`arena/room`、`arena/draft`、`arena/draft-art` 和 `arena/zh-hans` 加入 Foundation 的 `HomeArena` 收集组。原版素材与截图对照见 `Res/Textures/SourceManifest.json` 和[操作与验收](../../../../Docs/Development/ArenaLobby.md)。

依据 2026-11-14 国服录屏优化。默认按人数降序，重复点击排序项切换方向，选择时保留筛选浮层。搜索需用户主动聚焦输入，提交后可继续修改，取消时解除过滤。创建页默认选中基本，并将规则横栏滚至基本卡。 点击弹窗外空白使用普通点击声，关闭提示将灰色叉号与文案组合居中。密码说明、分隔和输入框随设置密码选项统一灰显。允许聊天选中为绿，不允许选中为红。取消和确认复用 Common 按钮样式。房间聊天按头像、发送者、时间、正文排版，跟随底部时自动续滚，阅读旧消息时保持锚点。

共享的 arena/zh-hans 同时提供主页更多、英雄详情和背包工具栏文案。

模拟战工具条使用目录原版九宫格、分隔线和右栏选中贴图。锁房入场使用独立 ArenaPasswordEntry 预制体，校验失败保留弹窗并触发 Common GameToast。房间标示锁定状态，自己的昵称追加 [me]。聊天相对时间紧跟昵称，房间顶部使用原版黑色渐变，规则文字和成员列表背后都使用原版黑色光晕贴图，从中心向四边渐隐。成员列表从左上开始，每列三人，从上到下填满后再向右增加列。访客会话当前只有名称和头像，没有公会与大区信息。

`WindowCoordinator` 管理目录、房间以及筛选、搜索、创建与密码弹窗。目录交互记录必要的客户端语义事件，创建、进出房和聊天走服务端事务留痕。参见[操作留痕](../../../../Docs/Development/OperationAudit.md)与[录像对照交付](../../../../Docs/Delivery/ArenaRecording.md)。

房间聊天的表情从输入栏打开三列表情浮层，可滚动。底板取自原版 wnd/chat_emoji_tip.csb 对应贴图，使用薄棕边和不透明黑色内底。房间内使用独立的无压缩头像及头像框 Sprite，沿用 Common 头像预制体。服务端与资源导入验证使用同一组 67 个 `emoticon_chat` 资源 ID。客户端显示原版静态聊天图，文本和表情共用消息游标及禁聊规则。源素材及界面对照见[本轮复核](../../../../Docs/Delivery/ArenaUiFidelity.md)。

## 选禁界面来源与验收

选人、终禁和阵型采用原版玩家布局的 1280×720 设计坐标。原版 CSB 记录卡槽镜像、头像边缘锚点、轮廓、圈位和换位按钮坐标。待选框按各槽原版 Spine 附件的尺寸居中，使亮边沿整张底板轮廓呼吸。我方蓝色、对方红色。运行时生成的骨骼模型显示比例须用原作录像对照。当前试用每个源像素约 0.435 个设计像素，并基于初始网格为超宽或超高模型一次性缩小，保留足底锚点。宽屏按统一设计画布等比显示，可能留有边缘空白。

在 D 盘主工程运行 `& ./.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/Arena/InspectDraftLayout.py`，在 `.artifacts/arena-draft/revision` 生成原版布局结构 JSON 和素材图册。等级、数字和星级的独立复核入口是 `Tools/Arena/ImportArenaArt.py --team-badges-only --check`。各组源坐标、对应素材和待核对项见[选禁与阵型原始布局审计](../../../../Docs/Delivery/DraftSourceAudit.md)。

本轮先交付房间设置、预禁、选角闪烁、禁用防护与入场的 Unity 实机截图，用户确认后才构建或发客户端包。

BP 待选框沿槽位轮廓呼吸。服务器确认新增选人后，按本机视角播放原包同槽的 `blue_set` 或 `red_set` 骨骼与粒子。中央立绘保留待机、短暂上跳并用轮廓白闪渐退。录像 4:24 附近的确认卡槽先短白闪，再还原头像细节并退出亮边和星点；原包分层颜色和 Unity 离屏合成的调校记录见[选禁流程](../../../../Docs/Development/ArenaDraft.md)。预禁底栏使用原 CSB 尺寸的头像和金框，红色印章越过金框外沿。终禁起始隐藏立绘，选择目标后用去色立绘与暗卡提示，提交成功播放原包中央 BANNED 和红橙粒子。双方终禁结果公开后，在靠中轴的印章位同步播放缩小的原包终禁爆光与火星，随后保留静态红章。阵型模型的显示面绕原脚点放大 50%，超宽或超高模型保留按原待机网格的限幅。预禁已提交后暗显「选择」，对手选人和本方终禁、阵型已提交时暗显「等待中」。保护槽依源文件镜像并显示本地化说明。配套服务端必须注册预选接口，对手才能同时看到预选卡槽的闪烁和中央立绘。出现只见红框时，按上面的选禁流程文档核对当前服务进程；Windows 成品验收会检查双向预选。选人阶段预载战斗场景和已锁定的角色模型，阵型最终确认后按权威快照接管。两侧弧形进度按当前选禁截止时间填充，空槽、蒙层、轨道在同一设计坐标对齐。双方预禁头像分组，图标和标题整体居中。阵型常规播放 `idle`（缺失时才回退 `b_idle`）。顶部不放返回箭头。右栏小卡按原包斜切底板、肖像蒙版和觉醒星贴图拼装。初始第一张位于第三个视觉槽；滑动时焦点卡保持最高绘制层并向左跨过边栏分隔线，所有卡片贴齐右边界并沿竖向相叠。列表保留上下裁切，只有卡片本身能在边栏外接收点击，空白拖动区仍在边栏内。目录只显示战斗配置中的速度，不显示尚未接入的账号装备加成、锁定状态等资料。筛选底板按原包九宫格切片，详见[筛选说明](../../../../Docs/Delivery/DraftRosterFilter.md)。

共享中文文案表提供召唤普通 UP 标签和愿望单的职业筛选、推荐名单文案。这些界面由 Summon 模块生成。

房间目录左上使用公共 HeaderBackButton，返回先处理当前浮层，再回主页。

选禁目录 `ArenaDraftArt` 按战斗表生成 40 名英雄的头像、卡图、动态立绘与战斗模型。新增状态也要同步更新选禁 Prefab 内的筛选候选，本批在弱化中增加炸弹、吸血之手，强化中增加反射。[角色目录验收](../../../../Docs/Delivery/Roster3140Assets.md#主页与竞技场目录)

BP 角色目录已覆盖 50 人。随机状态候选分别进入实际增益或减益，依目标、暴击或施加状态获得的行动值可用提高行动条筛选。六种新增状态能从相应组进入筛选。[第 41–50 名角色验收](../../../../Docs/Delivery/Roster4150Assets.md)

选禁目录现在覆盖 60 名普通英雄。基础模型由正式角色目录选择，支持同一英雄拥有多个模型文件。塔玛林尔、卡威利、菲奥雷托分别可按歌姬、魔力力场、识破的实际正面效果筛选；修尼尔可解除剧毒，选禁筛选以实际赋予状态和实际技能结果为准。 [第 51–60 名角色资源与验收](../../../../Docs/Delivery/Roster5160Assets.md)

## 第 61–70 名普通角色

第 61–70 位增加 10 张普通选人侧脸，团队、英雄目录与选人资源覆盖 70 人。迪埃妮的穿透抗性提升归入强化，杰诺的冻伤和破裂归入弱化。护盾按璐璐卡的攻击力结算时也能筛出，卡瓦朱触发被动的推进可按速攻值提升筛出。普通召唤结果、英雄详情所用的本批简中获得语、人物简介、故事和日语演员共 40 项。 [本批来源与验收](../../../../Docs/Delivery/Roster6170Assets.md)

开发GM邮件页本轮沿用Arena简体中文文案目录中的`gm.mail.*`稳定key，并新增真实行动力资源名称。Mail运行时仍独立于Arena；文案聚合由Foundation既有locale服务注入，不把Arena战斗作为Mail业务依赖。邮件类型/奖励/模板唯一源为Config/Mail/Catalog.json，具体行为和验收见Mail模块及本轮交付记录。
### 竞技场持久编队

在关卡页选取可挑战关卡后进入编队。03:26 原帧左侧为可滚动的队伍列表，活动队伍右侧有羽毛笔；下方固定添加入口。队伍按账号读取，初始十支空队，每支四个固定阵位。右侧使用英雄页和模拟战共用的 `HeroRosterCard` 与 `FocusedRosterScroll`，播放已有滚动音。滑动及点击卡面只改变焦点。焦点卡左侧可增删英雄；点击空阵位可以直接放入焦点英雄。点场上角色展开本人的移除、详情及其他位置的换位按钮。点目标阵位可交换或移入空位。战斗力左侧的阵型标志与连胜奖励旁的小加号都只显示图标。当前队伍、名称和四个位置自动保存，战斗开始前等待保存结束；请求失败保留待提交的最新状态，避免旧响应覆盖新操作。

四种顶部货币、双方 Rank、玩家昵称与段位、连胜、首通奖励、队伍战斗力都来自服务端或本次选中的关卡和英雄。普通竞技场对手采用项目规定的机器人等级。返回、邮件、频道、背包、快捷菜单和旗帜费用按钮复用已有通用控件。页头问号说明编队操作及挑战规则。首次胜利放大镜继续显示历史快照。

点击绿色出战键，使用当前保存的四个阵位进入普通关卡战斗，空阵位保留原位置。服务端创建战斗时扣除一面战旗，结算后玩家可查看战斗统计并返回关卡列表。首次胜利解锁下一关，重打已通关关卡保留首通阵容。普通竞技场只提供手动挑战。

生成入口为 `ArenaUiBuilder.GenerateSquadRosters`。PlayMode 的 `ScrollsToCurrentStageAndRoutesClearTeamAndOwnedFormationIndependently` 覆盖空队、滚动不写入、加入、换位、切换、改名、添加和按阵位开战。参考为用户 2026-11-28 录屏 03:26 与后续红框截图；录屏未标明原作版本、发布日期和倍速。

### 关卡对手及编队控件

2026-11-29 用户录屏 `Screenrecorder-2026-11-29-11-20-15-386.mp4` 01:34 的 NPC 牌位于列表中央，底部为渐进的金色选中区域。关卡行使用此尺寸及 NPC 标记，保留本项目的挑战状态和通关阵容放大镜。00:40–00:54 展示点选阵容头像。首次点未选中关卡的头像选中该行，再点已选中行的守方头像打开共用英雄详情，显示该 NPC 配置等级；关闭详情返回原列表位置。

编队与模拟战共用 `Arena/Res/Prefab/HeroRosterFilter.prefab`（GUID `35a816b11720e7641839f3379fefda41`），并嵌套英雄目录的 `HeroSearchPanel`。筛选窗以 01:42 为依据，搜索窗以 01:43 为依据。录屏为 2608×1200，左侧黑边 144 像素；截图未标注游戏发布版本、播放倍速。编队窗口默认按战斗力排序，职业、属性、稀有度、等级及生效套装按真实持有角色筛选。当前未实装的好感、刻印排序置灰。

2026-11-29 录屏 02:10–02:18 可见从选中角色、显示可换位置到角色落位的变化。上阵与换位完成播放原版 `ui_hero_config_buffset_back/front.cfx`：背层在双脚下播放 Spine 的 `set`，前层在角色前播放同名动作及 `ui_hero_config_pos_pati1` 星粒。点选场上英雄时改用 `ui_hero_config_buffpos_back/front.cfx`，从 `intro` 接入 `loop`，背层两束粒子绑定原骨骼 `pati1`、`pati2`。资源由 `Tools/Arena/ImportTowerShopArt.py` 从只读来源定向导入，复用模拟战 Spine 渲染器与 `pati_01` 纹理。重新生成场景所用预制和资源引用的入口为 `ArenaUiBuilder.GenerateTowerFormationFeedback`。队伍选中条按 `btn_team.csb` 及录像中的亮边定位，使亮线对齐侧栏可见右缘。

编队、首通阵容与内层队名编辑弹窗经 Foundation 组合层接入通用淡变。返回优先关闭队名编辑，再退出阵容；进战时保持编队作为加载过渡。

2026-11-29 验收对照保存在 `.artifacts/r55-verification/formation-reference.jpg`。选中与落位分别复核：原片 02:10.75 的角色前方出现短时金色光柱，02:12.05 的选中地块透出地面，仅边沿与亮点持续运动。对应 Unity 实拍为 `formation/06a-position-set.png` 与 `formation/06b-position-selected-loop.png`。同轮 `03-tower-formation.png` 的蓝色亮线位于队伍栏可见右缘。`play-final-render.xml` 记录最终编队、战斗及签到取证用例结果。

模拟战房间列表的条件选择、搜索、创建窗口、密码窗口，以及房间内的规则选择和贴图，使用页面拥有的 `UIPanelBase.Panels`。竞技场与模拟战的英雄筛选复用同一 `RosterFilterControls`，编队搜索复用 `HeroSearchPanel`。

普通竞技场关卡头像和战斗准备页的自有英雄详情传递实例等级、星级与觉醒数。关卡数据来自 `heroStars`、`heroAwakenings`，首通阵容和出阵候选取各自记录。模拟战角色使用模拟战目录配置的星级和觉醒，禁用候选展示英雄基础稀有度。三处英雄宽卡（英雄、模拟战、爬塔编队）的滚动遮暗由公共卡绑定统一处理。[原版宽卡](../../../../.artifacts/r59-avatar/roster-detail.jpg)

英雄、编队、选禁与两药复用的筛选使用同一保存预制GUID。2026-12-02录像88.7/99.872/101.928/102.956/104.8/108.9秒用于能力、套装、蓝红效果、一般效果和选中态复核：局部黑框复用原116px图的44/48九宫格，不改全局Common导入；原外影L32/R36/T31/B37在控件范围外。一般效果两列、蓝红四列，原复选图与绿色选中底共用；没有数据的功能仍禁用。两药内联能力排序继续隐藏独立frame，保留原实例布局覆盖。原图/CSB来源、真实Home测试、修改前后截图和未完成验收见[筛选方案](../../../../Docs/Plans/RosterFilter.md)。源码与原图身份检查不替代实际六态/相邻模式/最终Player验收。

编辑期`Configs/FilterChoices.json`提供原表显式顺序的28强化/27弱化/27一般槽、稳定过滤key、55张原始UI图与82条原中文。`Tools/Arena/ImportFilterList.py --check`核原表、全部PNG/meta和中文；`FilterNodeMap.mjs --check`核Nodes持久映射与派生NodeLabels。未实现机制保原槽并禁用去色，不补造战斗规则；原82之外既有项目过滤追加到其后，保留真实功能。世界HUD已有gamma处理图不变。数据、命名闭包通过后才运行`GenerateRosterFilterViews`同步共享源与所有嵌套实例。
2026-12-02最终六态眼验进一步发现能力窗的主板未隐藏、Compact穿层、三种效果行缺打开选中态以及标题弱白条过亮/偏位。真实Home用例先执行为AbilityStateRed，1例聚合33项行为/样式失败后才修。生成器保留原filter_img_deco，以原17像素×1.5固定高度、标题上方6/8像素×1.5和原RGB180布局，透明度25复用SourceOverlay；不换图、不改全局导入。新效果行名称/徽章绑定与共享源预制同批生成，HeroRosterFilter.Validate检查这六项。能力选择关闭整个overlay，开窗恢复及两药inline边界由Common控件管理；具体参考、原图版本缺口和新截图证据见筛选方案，修后实际绿测/眼验仍待协调者执行。
此轮33项修复随后实际7/7（FinalFilterRun3）；独立六态眼验仍发现主行文字白255与CP遗漏，追加FilterInkRed实际9条失败。新增一张原40px cm_icon_etcbattle为`FilterCombat`，独立来源回执由ImportFilterList生成/校验，55效果原图不变。能力列表、主能力行和Home真实toolbar复用它，`abilityPower`纳入View绑定契约；普通Set/三效果文字恢复源alpha127，选中黑255，未实现项继续灰显。该增量尚待新生成/绿测/图片，不能沿用7/7称新包通过。
Ink/CP经新生成后，在CompactRed中新增对应断言均不失败，最后只剩原灰/绿胶囊、×/圆勾及尺寸/状态4条失败。已最小导入三原PNG并按filter_toggle_item源布局替换旧checkbox，View增加`compactOff`/`compactOn`，业务仍由Common原compact状态驱动。ImportFilterList同时核这3张和CP/55效果图；生成入口不变。最终7项与七图、相邻模式和签名Native仍由协调者执行，见筛选方案中逐次红绿/编译失败记录。
随后Editor全局FinalUiRun实际10/10，最后截图自检又发现CP冒号/间距并保两轮真实失败；仅Common runtime按实际glyph数据修复，FinalFilterCaption14:52实际Home完整用例1/1通过。FilterCaptionFinal七张最新图片及放大toolbar均已逐张实看，源排版/状态范围冻结；原账号/角色差异和已知版本原图边界不隐去，最终签名包/原生/音效不借用这些通过结论。

封版时对1509份已提交输入逐字节检查，发现78张本轮新增筛选PNG的稀疏meta与镜像已测试的实际TextureImporter不同，不能将其归为换行噪声。保持PNG字节与主工程GUID，采用镜像已实测的schema13、wrapU/V=0（Unity2022实际枚举Repeat）、Default/Standalone/Android compression1、平台max2048及对应override；本批未设置ImportOverride。范围仅aa81本轮新增78份meta，不改用户原1496份meta、字体或场景。两份Shared普通C#脚本的镜像临时GUID则反向对齐主工程，已核无序列化引用；README同步不参与资源画面。逐项前后SHA及实际语义在`.artifacts/battle-record-review/FreezeMetaReview.json`、执行回执`FreezeReconciled.json`，最终源码/镜像freeze须再次通过，未据此声称Hot60已构建。

## 国际服缺失英雄首批十人接入

模拟战目录补齐这十名英雄的原头像、模型及技能信息，当前战斗源80人，分界前可用77人。背包与发放沿用同一开放边界，配置分界保持c1112。见[接入记录](../../../../Docs/Delivery/HeroReleaseBatch1.md)。

## 第二批十人BP资源接入

ArenaDraftArt仅新增本批十人英雄块，旧80块与其他UI字段保持；正式Draft源清单保留原记录，接入十张原生_l卡图，源无可用_fu时不捏造替代。90人BP资源与独立英雄包从实际Unity生成，采用时保留原meta/GUID及本批限定字段，不覆盖现有竞技场布局。
