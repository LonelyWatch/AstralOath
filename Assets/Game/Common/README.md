# Common UI

## 共享物品图

`ItemIcon` 图集收录知识罐商品纹理的两个精灵。商品使用 167 × 158 的整图，物品格使用 116 × 128 的 `KnowledgeBottle`。作者和绑定由各模块负责，Common 不引用商店或背包。见[同步方法](../Editor/README.md#知识罐)。

## 通用确认与可变窗口

`HotUI/ConfirmationLayout.cs` 统一设置确认弹板的标题、正文和按钮区域，业务层负责文案、取消及确认处理。复用时避免在嵌套预制和运行时分别覆盖同一布局。`SafeAreaLayout` 根据可用区域及窗口尺寸刷新画布。分屏时使用 `CanvasScaler.ScreenMatchMode.Expand` 保留可用范围，测试覆盖超宽、等宽和窄屏。

配队页将当前选择的英雄实例按站位传给 `TeamFormationOptions.ShowEffects`。写入完成后由业务层调用 `SetHeroPower`，更新当前队伍合计和名册中对应的战力。无需保存队伍、重置滚动位置或再次加载头像。

## 英雄条刻印档位

`HeroGradeStars.ShowLock` 在卡片绑定名称、代表英雄和刻印后显示锁标。传入当前实例的闭锁图，未锁或复用到其他实例时传入 `null`。锁标不接收点击，与刻印一起受禁用态变暗影响。`TeamFormationBinder.LockBadges` 以实例 ID 为键，切队或刷新战力时为皇冠、在队标记与长名字重新留位。

`HeroGradeStars.ShowImprint` 在通用卡片头像右下角显示由业务层传入的档位图。多字母图标保持相同高度，沿右边缘向左展开。图标不接收点击，随整卡一起变暗。复用卡片时传空会清除上一名英雄的图标。

配队名册通过 `TeamFormationBinder.ImprintBadges` 按实例编号查找档位。已上阵的代表英雄同时拥有刻印时，将上阵勾放到皇冠左侧。

## 英雄名册排序

背包、传送与模拟战选人默认按等级降序，编队默认按战力降序。玩家选定数值排序后，仅同值英雄按名称升序排列，切换主排序方向时保持这个规则。手动选择名称时可切换升降序。获得顺序仍按原始实例顺序或其逆序排列。`RosterFilterControls.HeroNameComparer` 以简体中文比较显示名，忽略拉丁字母大小写。刻印材料名册也使用该比较器。

打开和关闭筛选窗不重置手动排序。再次选择当前排序项可切换方向，重置时恢复入口默认值。药剂选人、预禁用和召唤心愿的独立网格仍按各自规则排序。

## 配队与物品说明

`TeamFormationBinder.RefreshStartAvailability` 仅重算出战条件，保留队伍、排序、滚动位置和存盘状态。钱包通知由调用方随页面生命周期订阅。刻印材料的说明和稀有度底框按物品编号解析。升光音效 `UiAscensionLight.wav` 由刻印页按作用域加载并释放。

音乐、界面音效和语音依据 `ClientPreferences.Revision` 响应音量变化。淡出时可以降低音量，恢复音量不会让已经淡出的声音重新响起。编辑器批处理运行时在场景加载前静音当前进程的监听器。

星辉熔晶以 `reforge_crystal` 和 `ReforgeCrystal` 两种标识匹配 `ItemFrames` 的五级底图。只提供精灵的通用长按弹板同样显示传说品质。

`ListEntrance` 记录视口实际写入的位置，最后不足 0.001 个设计单位的平移直接回到布局原点，退出时恢复输入与透明度。

`ArtifactCardLayout` 的双列模式与 `OwnedBadgeLayout` 共用徽章比例，`ArtifactDetailLayout` 单独排布立绘竖星和技能页签。横星数量由 Home 绑定器决定，通用布局不读取背包数据。

`SoftTextShadow` 按页面和原字体材质复用轻投影，窗口释放时还原材质。顶栏资源、召唤角色名与台词采用相同规则。`TowerPanelLayout` 控制段位与积分轨道的相对位置，进度按本档和下一档的门槛差计算。

## 顶部单件奖励

`SingleItemReward` 嵌套 [RewardItem](Res/Prefab/RewardItem.prefab)。物品标识传给 RewardItemBinder.Show，每次展示都用 ItemFrames.Resolve 重新取底框。数量用同一物品格的底部居中布局。分类和名称使用 RewardCount 描边，蓝条的边光和星点位于图文下方。RewardSpark 只校正这块亮色底板上的星光，其他界面沿用各自材质。

## 编队与技能说明

TeamFormationBinder 根据调用场景决定已上阵按钮与候补操作。InfoPanelBinder 和 HeroSkillButton 接收当前技能的实际强化档数。按顺序点亮已强化项，灰显剩余项。图鉴等没有持有实例的入口按零档显示。

英雄与组合自选复用 [HeroSkillButton](HotUI/HeroSkillButton.cs)。切换预览时将技能目录的 `burnCost` 传给 `SetSoulCost`。无消耗时隐藏灵魂火，10 点显示一枚，20 点在左侧加一枚。第二枚仅首次需要时创建，跟随第一枚缩放并随预制实例释放。

## 列表进场与费用按钮

`ListEntrance` 在布局重建后按渲染帧应用位移与透明度。同帧重复重排不会重复推进，冷启动的长帧也只推进最多五分之一。切页或关闭立即释放渲染回调，恢复视口坐标和点击状态。调用方在首次展示缓存时调用一次，后续刷新只更新内容。

`ButtonDefaultLayout` 的 GreenCost 样式在左侧留出按钮宽度的 5%，图标、单行金额与标题各有独立区域。自行接管布局的确认页通过 `FitAmount` 复用字号自动缩放与边界限制。

## 大文档分帧复制

`TextAssetSnapshot.CopyAsync` 由持有资源租约的主线程发起。1 MiB 以上的预览文档在分配前让出当前帧，后台申请数组。播放时各调用方每帧合计最多启动两份大数组，分片上限 4 MiB，合计复制上限 8 MiB。正式加载接管时可以停止主动等待。每次从原生视图复制前检查取消，只有独立副本传给后台解码。预算每帧更新，在子系统注册时重置。

## 单件装备布局

`SingleSlotLayout` 管理已穿戴、候选和列表三栏，标题下的遮罩与候选栏共用位置。穿戴和卸下各占一行，强化按钮独立于主操作。排序和容量图标随可用宽度排版，`SlotRowLayout` 负责列表内图标、主属性和名称。Common 只处理几何与显示，不读取换装状态。

## 强化材料

装备强化的五格由 EnhanceMatLayout 统一居中。按窗口高度限制整体宽度，避免在宽屏上从表盘扩展至左右分隔线。

## 物品底框和可领取提示

5★月光英雄自选箱使用 [SpHeromselect3.png](Res/Textures/ItemIcon/SpHeromselect3.png)，原图为用户素材库的 `item/sp_heromselect_3.png`。邮件和背包通过 `RookieRewardArt` 共用该图标，更新引用时运行 `ArenaUiBuilder.UpdateShopRewards`。物品键 `moonlight_hero_choice`、图标键 `sp_heromselect_3` 和精灵名 `SpHeromselect3` 都使用与背包 5 级品质相同的 [ItembgStuff5.png](Res/Textures/ItemCard/ItembgStuff5.png)。

`ItemFrames.Grade` 按物品键映射物品表的品级。天空石、誓约书签用 3 级，神秘奖牌用 4 级，银河书签用 5 级。新增物品先核对原物品表的 `grade`，再将项目键和必要的图标别名归入同一档。缺少物品键的旧入口可按已登记的图标名解析，其余默认 1 级。装备提供的显式底框优先。调用通用领奖窗时给 `RewardNoticeBinder.Item.ItemId` 传稳定资源键。

`RewardNotice` 和 `ItemTooltip` 通过各自的 BindingMap 持有一套不可见的五档底框引用，行复用时重新选图。原图位于 `Res/Textures/ItemCard`，随该目录图集收集。用 `ArenaUiBuilder.RefreshItemFrames` 在编辑器中刷新两份预制、竞技场以及收集器。不会在滚动与长按过程中读磁盘。

`ClaimHalo` 是复用触摸粒子贴图的 UGUI Image，沿方框边缘移动，不接收点击。宿主切换显示状态，领奖结果由业务层处理。半透明深色弹板可在作者工具中使用 `SourceOverlay.ApplyPanel`，按原始透明度合成后再计算显示曲线。仅给背景图与栏底使用，文字与奖励图保持原材质。

`TowerPanelLayout` 为竞技场侧栏的关卡奖励留两行高度，分别容纳常规胜利奖励与首通预告。积分、段位、邮件和领取条件均由业务层提供。

`BindingMap` 在首次查找时校验整个实例并按键缓存索引。替换条目数组、编辑器验证或显式 `Validate` 会重建或使索引失效。运行时保持条目和键不变。每次查找仍检查目标是否存活、位于当前层级且类型正确。缓存归预制实例所有。

每日任务的声誉沿用背包货币分类，`RewardItemText` 以资源键 `reputation`、`dailyGoldBoost` 提供长按说明。声誉原图在 `Res/Textures/ItemIcon/TokenClan.png`，由背包与邮件共享。增益截止时间由邮件绑定层传入，通用奖励层只显示收到的文字。

## 按钮等待与文本亮度

异步操作调用 `GameButton.SetAvailability(业务可用, 提交中)`。提交期间禁止重复点击，保留可用时的亮度。业务条件不满足时仍使用禁用色。TMP 在字形重排时会把父文字当前的渲染色复制到子图集。`GameButton` 识别已经继承压暗色的子页，恢复交互时同步恢复父文字与继承色，保留独立设置的颜色和透明度。检查入口为 `ButtonDisableLife`。

## 2026-12-19 短奖励横板与商品卡

`RewardNotice.CompactItems` 仅在短回执上设定字号、分隔线和底色，关闭后还原模板。长数字根据物品框的可见宽度缩放。`ItemTooltipBinder` 接受调用方提供的偏移和宽度，仍在安全区域内择边。未传参数的物品框沿用 24 单位间距与 480 宽度。

`ShopItemLayout` 区分一般、首充、礼包和竞技场，首充标牌消失时保留两行商品的位置。神器详情、列表和筛选按容器尺寸计算布局。

## 2026-12-19 滑栏、奖励和确认横幅

通用英雄滑栏在相邻卡的半步位置一次切换前后层级，额外预加载的顶行单独淡出。奖励底图按可见区域补偿阴影边缘，维持图标和装备底板尺寸。物品可选绑定长按检查，绑定随当次弹窗销毁。神器出售为确认横幅增加带奖励的布局，普通确认不占用该行。

## 通用顶栏的资源加号

`TopBarToken` 的加号以资源图标中心为原点。原始 `top_bar_token.csb` 的 `n_begin` 下，图标和加号是同级节点，中心分别为 (−17, 2) 和 (−7, 15)。项目把加号嵌在图标下，使用中心差 (10, 13) 和原始边长 28，再乘以 `HomeDesignScale`。调整时只运行 `ArenaUiBuilder.GenerateTopBarToken`，保留实例自己的显隐规则与根按钮热区。`AnchorTokenRender` 在四种屏幕比例下直接检查加号的四角和实际白色笔画中心。

## 英雄列表的传送模式

`RosterPageLayout.SetTransferHeader` 同步切换右侧工具栏与滚动区域。传送页收起容量和底栏后，头像视口延伸到屏幕底端。回到英雄页时恢复原有工具栏字号、边框和底栏高度。搜索和排序仍保留原来的点击区域，图标透明度按当前颜色空间换算。

## 遮罩、短提示和单排奖励

`InfoModal` 的深灰底保留暗部层次，`FeatureNotice` 按横向渐变提示的叠层单独调节。用 `OpacityTests` 检查实际渲染，不能只按 Image 的 alpha 推算。邮件、商店、英雄传送和副本扫荡通过 `RewardNoticeBinder.Presentation.CompactRow` 共用领奖布局。普通物品按三列排列，单排居中，双排沿用同一横幅。按 1080 高的画布计算，横幅高 711，列中心距 157.5，行中心距 150。超过两排时只滚动物品区，关闭后重置滚动位置、惯性和模板尺寸。带头像、进度或逐项说明的特殊布局，以及商店寄送礼包的双行说明，保留各自样式。参见[原片 177.4 秒的六件奖励](../../../Docs/Delivery/BagSourceReview.md)。

`GameToastBinder.Show(message, owner, cue)` 可为成功提示指定声音。省略 cue 时使用通用预制体的默认声音。重复提示只保留最后一条，页面关闭时一并释放。

## 角标与名单

邮件与频道共用 `HotUI/UnreadCounter.cs`。按实例的底板高度换算单个数字的宽度，多位数只延展中段，无未读时隐藏整组。英雄横条及编队内嵌的候选横条均在皇冠上加深色描边，收藏底图使用 `Res/Materials/FavoriteTint.mat`。修改一处时应同时验证两个预制体。

## 信息长按与编队

`GameLongPress` 的阈值为 100 毫秒，按住中拖离仍会取消。普通弹板和遮幕每帧最多前进总进度的三分之一，显式起点或有编排曲线的演出沿用时间轴。通用红点保留底图本色，数字与加号由现有数字控件绘制。

`HeroRosterCard.DisplayPower` 用英雄实例的技能强化总和、收藏及代表标记绘制横条。编队从侧栏添加新英雄时显示可落位的加号与替换按钮，选择位置才保存。再次点击、切换队伍或更改选择会退出待放置状态。

竞技场和副本的 `TeamFormationBinder` 将队伍行、站位、战力、血条与增删图标的组件引用保留在当前页面作用域内。首次显示的角色就绪后，页面只在用户尚未切队、加队或修改阵容时尝试预备最近的另一支有效队伍，同距离先选后一个编号。预备复用既有 `PreloadTeam`，不向服务端写选择，也不更新显示中的阵容。切换仍需等服务端确认。验证入口为 `FormationEdgeTests.RepeatedReadySquadsOnlyRefreshChangedControls` 和 `FormationModelTests.ReadySquadAfterIdleCommitsWithAcknowledgement`。

英雄养成的底部操作区由 `GrowthActionLayout` 排版。达到当前星级的等级上限时，调用方通过 `SetPromotion` 的 `offer` 参数 切换为单个居中入口，材料预览和提交仍由英雄页控制。

`EnhanceMatLayout` 负责普通装备材料列、经验图标和数量对齐。`ArtifactUpLayout` 负责神器技能区、预览条、材料槽与列表的响应式布局。两者只根据当前可用区域放置控件，经验、金币和结果由对应页面绑定器提供。

OwnedBadgeLayout.Placement.RosterArtifact 只用于英雄槽的六边形神器。按 123 × 137 设计框定位到右上斜边，背包卡片和奖励图标仍用各自的布局。

普通浮层用 `UIPanelBase.Panels`，独立容器用 `WindowFade.ForPanel`。关闭中重开会从当前透明度继续。`ListEntrance` 只移动列表视口，窗口销毁或换页签时复位。需要按已编排时间点播放的演出保留原有时间轴。

音量通过 `ClientPreferences` 读写。播放时选择 `AudioBus`，基础音量只乘一次总音量和分组增益。滑动调节时更新当前播放，退出设置时保存。普通按钮隐藏即解绑，设置标签内随窗口存活的本地操作使用 `BindForWindow`。

`ClientPreferences.FrameRate` 读取本机 `AstralOath.settings.frameRate`。仅接受 60 和 120，缺省或旧值异常时使用 60。`SetFrameRate` 在切换时应用并保存，`ApplyFrameRate` 供启动层只读恢复。桌面端统一设置 `vSyncCount = 0`，避免垂直同步覆盖 `Application.targetFrameRate`。

用 `RosterFilterControls.ConfigureSets` 注入可选套装 ID 和角标查询函数。`RosterSetChoices` 复用两列滚动列表，缺少的行按现有行样式补齐，窗口关闭时释放新增行和点击事件。

编队的备战模式由 `FormationLayout.ArrangeReadyTools` 同时设置搜索、排序及内部图标的尺寸和中心线。父按钮缩放后不再由另一套布局重写。竞技场保留独立的紧凑比例。

## 战斗记录布局

`RecordsLayout` 负责列表和详情外框。战报行增加对阵图标与两个胜方标记的布局位置，业务端根据结果显示其中一方或全部隐藏。详情采用统一缩放，按可视宽度和高度中较小的缩放比显示完整的五行卡位。内部卡位和统计切换由页面预制与业务绑定控制。修改时用 `ReplayReviewTests` 检查窄屏、宽屏和参考比例。

## 共用队伍配置

`TeamFormation.prefab`／`TeamFormationBinder` 是竞技场与副本的同一份编队表现及选择行为。原竞技场的队伍侧栏、四个阵位、上下文动作、聚焦名册和开始按钮从原页面抽取；页面仅管理自己的背景、标题、敌情、奖励和业务请求。`FormationData` 传递实例ID和模板ID、队伍及作用域委托，不引用业务程序集。模型、灯光、卡图及筛选由组合层注入；窗口关闭释放所有订阅和图像持有。

槽位固定为1右前、2下、3上、4左后；修改显示位置不能重排服务端槽号。相同模板的另一个持有实例会替换或移动，保留该实例的成长／装备身份。名册只池化可见卡，侧边加减操作及普通编队编辑保持滚动位置。保存失败保留待重试写入；开战先等待写入成功，队伍选择失败不切换显示队伍。PVE准备页的满血条在等级徽章右侧，由 `ShowHealthBars` 显式启用，竞技场默认关闭，不作为战中生命值来源。

`TeamFormAuthor` 只从现有竞技场源抽取一份公共编队预制，`NestReady` 嵌套相同来源；共用小图与HP素材放 `Res/Textures/Formation/Controls`，共享搜索／筛选预制放 `Res/Prefab`，移动保持原GUID和稳定地址。

`FormationLayout` 是两页共用区域的唯一响应式布局所有者；默认PvP布局保持原样，PvE实例用 `ConfigurePve` 显式覆盖阵位范围、人物视口和右栏底部的开战按钮，不放大整份预制；外围PvP页只安排自身排名、敌方与历史面板。`TeamFormationBinder` 放在 `HotUI` 的热更通用程序集，DTO、选择算法和Rect组件保持稳定层，不能将UI helper反向引入AOT。共用筛选原效果图、状态图、属性图、名字弹板、禁用材质和字源随原meta迁入Common；TMP字体asset和原材质参数不因移位重建。

## 桌面显示切换

`DesktopDisplayMode` 继续管理 F11 和显示状态通知，记录已使用的窗口尺寸；从初始全屏首次退回窗口时，回退值为2348×1320，与PC启动默认一致。Windows客户区的原生等比约束由Bootstrap窗口所有者负责，Common不反向依赖Bootstrap。

## 下拉选择与数字步进

`OptionDropdown` 与 `NumberStepper` 是普通 View，分别由同名 Binder 管理交互，预制只保存 `BindingMap`。已有按钮或输入框嵌套这两个控件即可复用，不要求重建页面。下拉选择接受当前有效选项、显示转换与选择回调，弹出列表可滚动，外侧关闭区拦截点击，关闭作用域销毁列表并解绑。数字控件保留手动输入，左右减加按调用方的最小值、最大值和步长提交；失焦校正，编辑中的字符串不因刷新被覆盖，端点使用通用按钮禁用状态。

## 目录图集与跨页图标

项目 Unity Sprite Atlas 使用 V2，`CommonAtlases.SynchronizeFolders` 维护目录 packable。每个精灵源目录只有一个图集所有者；添加同用途精灵到该目录后，无需编辑逐项精灵名单。`UiAtlasPackRule` 展开目录内真实 Sprite，并使精灵和图集进入同一个 YooAsset 依赖包，普通页面通过原 Sprite 引用取得图集，不增加页面私有预载。独立 Sprite `.asset` 的九宫格变体仍保留各自边界和身份。

金币、天空石、行动力、旗帜等跨页道具图统一归 `Res/Textures/ItemIcon`，业务预制引用原 GUID；生成工具通过 NamePaths / NameMap 保持逻辑资源地址。大幅背景、整身立绘、手工采样帧表留在明确的 Standalone / Full 目录。骨骼 `.atlas`、TMP 字形页使用自身采样格式，不属于 Unity Sprite Atlas，不机械转换。目录归属改变需同时维护导入工具、作者、来源路径及图集依赖回归，不能把大背景误收进 UI 小图图集。

本轮目录收集与图标移位的实际前后审计在 `.artifacts/AtlasReview`；该条是使用约定，最终打包和原生验证结果以本轮交付文档为准。Unity 2022.3 支持把文件夹拖入 Objects For Packing：[官方工作流](https://docs.unity3d.com/cn/2022.3/Manual/SpriteAtlasWorkflow.html)。

普通业务读取提示复用 `DelayedLoadingHint.RunAsync`：操作立即开始，超过 350 ms 才显示 hint；关闭和代际变化由调用者 scope 管理。成功、错误、空结果仍由真实请求写入，不由定时器覆盖。该类位于稳定 AOT 的 `AstralOath.Client.Common` 程序集，热更页面与保留的 AOT 调用方共用。`HotUI` 子目录仍属于独立热更程序集，命名空间不能代替程序集归属检查。

`GmPanelLayout` 将五个主分类放在左列，右侧为对应功能；库存子分类与底栏保持原归属。原生 ScrollRect、布局组和 fitter 继续负责内容与行，不以任意锚点编码固定矩形。作者刷新入口及 BindingMap 合同由 FoundationDemo 的 GM 维护。

2026-12-06 通用弹窗按实际显示矩形判断整页遮罩和内嵌挡点击面板，按住这些空白区域时保持原亮度。操作按钮沿用各自的按压反馈。共享奖励提示的三个固定内件继续使用原测量位置，由作者同步中心锚点。

2026-12-06 字体资产核对保留 EpicSeven 与 DinmedNumbers 的加粗字距设置。动态字体缓存以已提交字形表为基准，保留原字源与回退引用。确认音效使用现行 Vorbis 导入规则并继续预加载。

物品提示框的外框、分隔、物品底和默认行动力图现由 Common 持有，保留原素材 GUID、九宫格和显示行为。金币与行动力使用 ItemIcon。金色按钮的普通及按下贴图各只保留一份，装备侧的原九宫格由同一贴图生成的 Sprite 保留。两处倒计时引用同一个 ScoreClockDigits 位图字体。

## 通用贴图归属和艺术字

Common 散图按按钮、弹板、HUD、物品卡、道具图标、反馈等用途分组。点击脉冲的 32 帧整图由程序逐帧采样，单独放在 `Res/Textures` 根目录。图集入口为 `CommonAtlases.Generate`，输出到 `Res/Atlas`。

`Res/Textures/ItemIcon` 提供签到、背包、资源栏和商店可直接引用的道具图。TokenLight、SpHerobox3、SpArtibox3、MaMoragora1、MaElemental2 随原 .meta 从签到目录迁入。Shop 的 Leaf 副本与 TokenLight 字节相同，商店引用收敛到 TokenLight 的 GUID。

`WhiteDigits` 保留 0–9、加号和 TMP 所需下划线，`HeroLevelDigits` 用 0–9、斜杠和 M 表达等级文本。M 对应 61×30 的整块 MAX 字形。字体工具从只读源图生成字形，强化源校验入口为 `Tools/Arena/ImporEnhancDigitB644.py --check`。

`WhiteDigits` 和装备物品等级字体保留工作区已调整的零粗体额外字距。购买弹板数量材质保留现用的描边比例。装备按钮的小号黑、白普通及按下贴图保留各自的九宫格边界、Sprite 身份和导入配置。

## 2026-12-05 共用购买弹层与数量控件

QuantitySelect供钱包、商品购买及强化嵌套，四按钮、整数Slider与计数文本只有一个显示/输入实现。PopupBackdrop/Rule/Title/Exchange组合原边框、分隔和淡变；大板拦截点击时保持亮度，操作按钮使用各自的按下样式，资源不足使用共用禁用态。现金仅配置同两枚按钮的皮肤，不复制业务弹板。

EquipmentCardLayout的ItemProfile默认关闭，仅现金两实例改原方图/数量footer；旧默认布局正控保持。11个新稳定资源地址由CommerceCollect逐项追加，旧收集器和B05资源字段保全；Editor生产Yoo服务加载与生命周期已实际验证。Common序列化/API改变需在打包时核对AOT母包，当前未构建或分发新包。[源入口、GUID与实测](../../../Docs/Delivery/CommerceSpectate.md)


## 固定文字与响应按钮锚点续修

2026-12-04 已采用响应按钮53个展开引用及文字/价格17个展开引用。已有按钮、Directory、Tower和Growth布局持有各自尺寸变化后的重排，默认Check/GreenCost文字保留实际父宽和左右边距，局部价格继续由原页面持有；没有新增控件容器或替换GUID。实际Common508个owner、4064状态及16968矩形最大角点差0.000732像素，Directory原生181行、筛选/密码与滚动验证通过。源预制与嵌套覆盖按逐字节范围审计后采用，内部结果在`.artifacts/anchor-review/Caption17Core4V4`；本轮不另写截图报告。

`ShopItemLayout`候选在既有商品根集中管理十个矩形，按实际root/羽边/按钮父尺寸排列；原native Grid、目录/购买active状态和价格文本写者保持。价格使用既有禁用HLG的显式区域，不创建wrapper或轮询；实际After由协调者统一验证。

`RecordsLayout`候选在既有页面根和消息行模板上分别管理18及9个矩形，按实际父矩形响应；原生列表继续拥有真实行162高，隐藏模板可随content为零或更高，不冻结为实例尺寸。Common不引用业务；实际After由协调者统一验证。

`RoomChatLayout`候选只在既有页面与两种消息模板上管理响应式聊天列、固定纵向内件和底部Composer；不引用业务、不轮询、不改原生VLG或缓存消息高度，键盘writer的现有底部抬升保持。实际四比例Before已冻结，After由协调者统一验证。

## Roster 外槽39已采用

`RosterPanelLayout`仅接管共享筛选面板的39个现有外槽：trait组/标题/Options/19按钮及八个排序外槽。按真实父宽高与Default、Promotion、Awakening三种列/行语义布置，隐藏slot保留；不统一缩放、不添加wrapper、不保存逐节点min/max表，原pivot和已验Trait/Set/Sort内件保持。控件仍由BindingMap与原Binder引用；Common不引用Arena/Home业务。已先真实RED再生成、Play2/2通过并由Root采用两资产；24 owner/244状态的105静态角色加root/parent共26108个quad，最大角点轴差0.000570px，其它旧字节/GUID/meta精确保留。证据入口为`.artifacts/filter-panel-anchor-check`，唯一Before SHA为`1100900eb186711755db52a35f5618e27cb9a3ce2aa93fb278d571b863497a2e`；自然淡入后的资格记录不代替原版像素、Native或实页输入验收。

Roster续批53（8能力外行及45 Main角色）已先真实RED再生成、After2/2通过并由Root采用；原39保留，新增标准文字拉伸与边缘归属，13边界另列。对原Before与自然Before独立核53928个quad，最大轴/角点差0.000570px；源仅53四vector、Home仅两实例清理61条覆盖，其余字节/GUID/meta精确保留，未扩为视听或Native验收。

Roster最后14个源角色（13响应边界及能力CP图标）已严格采用Clean候选，移除82个有效非标准节点；面板使用标准全拉伸与实际父边距，局部`CaptionIconLayout`管理实际文字尾端。独立Edge2实际2/2通过，六入口含resize/scroll共7682个quad最大几何差0.000440109px、CP误差0；原92角色字节、UID/Map/meta保留。Editor退出仍会重排三资产，字节闭包未通过，Rejected缓存未采用；不据此宣称Native或完整实页验收。精确候选及边界见`.artifacts/filter-panel-anchor-check/Edge/CleanV2.json`。

## PlayerAvatar 内件锚点已采用

PlayerAvatar 本批仅迁移 280 个继承内件和 4 个额外样式内件，63 个外层根继续待审。源在原 GUID、28 个旧对象/组件 ID 和平面 BindingMap 内新增 AvatarArtwork；AuthoredHeightLayout 统一按真实高度缩放，PlayerAvatarLayout 用真实宽高比调整局部 X 边界，保留 Image.preserveAspect、原遮罩、图形字段与点击穿透。非方形佩戴者、Directory 动态行及隐藏后改尺寸不以方形或父尺寸零推算。

只运行 CommonUiPrefabs.GeneratePlayerAvatar，再运行 ArenaUiBuilder.RefreshPlayerAvatarOverrides；后者读取执行时当前三个消费者，只刷新 Draft 双头像、Home 外框与 GrowthBag 头像的 8 个 Rect 和显式参考样式，不重建页面或覆盖其它独立迁移。Run02 先实际 RED（Edit 1 过 4 败、Play 1 过 2 败；Render 输出 30 Before 后末尾合同失败），再窄生成 exit0+0、Edit5/5 和 Play3/3、0 skip；30 对图和四组样式原像素裁片均已实际看完。27 对 RGB 完全相同，最大均差 0.00011471994063105847、最大通道差 4/255、最多312像素变化；四组样式120个ROI差0，110条真实父层测量差0、没有零轴。Root 已经全SHA和12旧基线门严格采用四个prefab，原meta未复制；Main VerifyAdopted严格通过。PlayerAvatar 的采用SHA为 `16c85cac42c43c2b42a053105f6d420c039e80ae0a2a92e7e85abeb766d18c48`，其余三份准确SHA及范围见[Run02采用报告](../../../.artifacts/player-avatar-anchor-review/Run02/CandidateReview.md)和[回执](../../../.artifacts/player-avatar-anchor-review/Run02/Adoption.json)。

正式PostPlayer重扫为16158有效节点/6654保存Rect/5795非标准候选、unresolved0；较PostStat6079移除284、0新增非标准候选。严格保护28旧身份和70有效实例的外层合同；新增AvatarArtwork增加70有效节点，不能称全集身份不变。63外层根仍待审；诊断板未覆盖完整实页，部分保存源仍仅蓝底，不代表真实业务头像已全部可见。原版同状态缺口、实页焦点/按压/滚动、Native、音效与新包分发仍未完成。

## 通用头像固定内件续验

HeroAvatar在原GUID内新增中心126×126的AvatarArtwork，复用AuthoredHeightLayout；脸、职业、星轨与嵌套等级使用明确设计单位。ShowStars按本地边界只更新anchoredPosition，零星级复用时重置。原56个ID、BindingMap和图形组件保留；窄GenerateHeroAvatar不重建等级、字体或消费者。实际Edit15/15、Play5/5、0跳过，28对图片逐张核验，21对完全相同、7对只有极微GPU舍入差，图形角点最大0.0002517px。完整实页与Player、原版星环残差仍单列；另一份PlayerAvatar及药品外槽未因此视作完成。证据见`.artifacts/anchor-review/Avatar/Ready.json`与[全量对照](../../../.artifacts/anchor-review/report.html)。

## UI 锚点续修

固定内容默认中心锚点与明确设计单位，边缘/背景/视口按归属使用标准锚点，见根AGENTS与通用规范。TopBarToken的Plus已同步SharedHeader生成入口和原GUID预制，使用实际Icon布局尺寸；四比例前后矩形和像素通过（各1项Edit/Play、0跳过），像素均差0。证据和全项目未完批次见[续修记录](../../../Docs/Delivery/UiAnchorReview.md)。夹具通过不代替69处引用的实页交互/Player；角色卡实际父容器、运行时重写和尾行回滚已纳入下一段对应测试。

第二批共享HeroRosterCard保留361×112设计根，固定图标、姓名和位图数字使用中心锚与原设计位置/尺寸；底图、裁切与暗层标准填满固定卡槽。FitPortrait仅改头像宽度并保留右缘，战力后的属性/星星与队伍标记只改固定位置，不重写比例锚。独立生成入口为`ArenaUiBuilder.GenerateHeroRosterCard`，不生成编队、主页或全Battle目录，已有预制GUID保留。Root先实际RED后窄生成，卡Edit2项、Focused/Grid各1项通过，追加影尾合同再先红后绿；Main预制与测试镜像逐字节一致。Focused四比例PNG相同，最大四角浮差约0.000244px；完整实页与Player仍单列未验。来源、实际参数、截图/JSON和全量剩余见`.artifacts/anchor-review/report.html`。

第三批`NotificationBadge`只将66×45作者组内默认Enhancement文字改为中心固定60.06×40.5，保留位图font/material、字号、字距和reverse排序。`ArenaUiBuilder.GenerateNotificationBadge`只读取现有数字字体，依次保存同GUID角标，再窄刷新ChatEntry的`unreadBadge`和ArenaRoom的`channelUnreadBadge`文字零sizeDelta覆盖；20处未读变体继续合法填满固定组66×45并保持原offset/font，不继承增强文字的新固定尺寸。原完整装备生成仍共用这一角标入口，真实`NotificationBadgeBinder.Set`的右缘固定布局不变。`GenerateHeaderBackButton`单独生成同GUID返回控件：根99×99中心固定，NativeBack面图375×99、中心偏移(138,0)，只根接收raycast，保留原SpriteSwap、焦点/按压及Back反馈声；它不重建已验证的TopBarToken。两个入口合计只预期改四个预制，EquipmentSlot、Token及字体资产不在窄生成写入范围。

本批已先实际RED再由Root窄生成/GREEN，精确Edit6/6、Play3/3、0跳过，四个同GUID资产严格核仅几何变化后已采用Main。本代理逐张实际打开20张After；四比例前后20对PNG的SHA相同、208个glyph quad角点与RGB差0，23份Before未改，两源未读覆盖正确；全量快照实际减少95+19=114。证据与源SHA清单位于`.artifacts/anchor-review/BadgeBack/Ready.json`，逐项自检在VisualReview.md。默认几何诊断图人工显示+0且后绘制plate遮部分字，真实Binder在0级隐藏文字，独立真实+9/+15/dot/隐藏合同作为增强画面依据；完整Home/Summon/装备/聊天入口、音效试听、OS输入、Player及新包仍未验收，全项目仍余7151候选，不称全量完成。

共享HeroRosterFilter的套装行内件续批已先取得Edit4项几何RED及完整SetRed6 Play1项RED，四比例六owner共24组测量、可达Source/Tower/Home三态36张非空图片和SHA均核对。`ArenaUiBuilder.GenerateSetAnchors`只迁移既存源预制20项×4件的80个Rect，后续生成复用同一helper；三个图形以左边缘锚和固定设计尺寸/左距表达，文字标准stretch并保留固定左右margin。双列弹性宽、72行高、10列间距与滚动/真实选择、禁用、重置及开关回调保持，全部实例继续引用原GUID。Root窄生成exit0、Edit20/20（Set4+Effects8+Gate8）和Set Play1/1已实际通过0skip；24owner外尺寸差0，36帧已逐图核对，六张Home/Tower2464参考PNG的SHA相同/RGB差0，其它宽度按合同纠正比例拉伸。候选严格审计只有原80个Rect的五类布局字段允许变化，其它组件全文相同；Root已实际看图并严格采用到Main F669…，meta/GUID保持，CheckSets after再次通过。原混合Play的独立Effects Before环境错误保留，补正确env后该类1/1通过（BeforeMainRun同run另StatCapture1过），不当产品失败。剩余来源继续按真实容器审计，精确回执和未完边界见`.artifacts/filter-anchor-review/SetReady.json`，全Filter和完整页面/Native尚未完成。

Set Before曾有空Canvas和无关宿主弹层遮挡，原回执分别保留BlankBefore/OccludedBefore；最终采集只临时隐藏并恢复filter外Graphic，不更改真实父容器和回调。AllSymbol使用原IconMenuAll白底图，原片99.872可见；SetAll在viewport外，Bottom首行被viewport裁切。两者均为原有状态，来源核验后未认定缺陷，不强修图块或添加未确认的吸附；未注入套装目录的旧测试仅开放速度和暴击。Draft/两药水不可达套装窗只作标明的布局探针。觉醒药水实际首排序组已有真实Binder2/2 GREEN，不添加sort_stars_on假alias。正式PostSet已确认80×6共480移除且0新增、Filter剩195来源/1168候选；该快照尚未含下一35来源/210引用，续批实际GREEN与未采用状态见下一段。完整页面/Native和分发另验。

HeroRosterFilter类别内件35来源/210有效引用已先取得6Edit和1Play有效RED，再由Root窄生成exit0、实际Edit26/26（Trait6+Anchor8+Size8+Set4）及Play7/7（Trait1+RosterFilter4+Potion2）、0skip。六owner四比例24组/840件/48After已逐SHA和画面核对：四张Home/Tower2464参考PNG相同/RGB差0，父层/group/options/slot尺寸最大差0，active/text/sprite与药水可达性保持；其它比例按固定图形合同有实际变化。Roster专用wrapper只固定16图标和5数字、14个All/空标签标准fill，19响应槽和三组父层不冻宽；共用BuildFilterChoice/WornBag及旧Gate/Effects/Set保持。候选56fe…严格只有原35Rect五类布局字段变化，meta/GUID与其它组件保持；Root测试镜像Hero含Refs06f9，其实际24父层合同守住，采用脚本只提议唯一Filter预制。Main仍F669、Root看图/严格采用及210消失重扫待执行；证据和差异见`.artifacts/filter-anchor-review/TraitReady.json`。

## 业务禁用按钮暗态核对（2026-12-03）

业务将 `GameButton.interactable` 设为 false 时，应让其拥有的整颗按钮底图、文字、费用和图标一起变暗，`Transition.None` 也适用，恢复时保留每个图形原有颜色与透明度。父级 `CanvasGroup` 暂时关闭输入或弹窗淡入不属于资源不足/业务不可用，不应另加整组禁用暗色；独立子 Selectable 各自拥有反馈。大弹板关闭面沿用 `KeepBrightnessOnPress`，不因本项恢复整板按压暗化。

技能冷却等由业务独立拥有显示状态时，可显式设置 `GameButton.KeepBrightnessWhenDisabled=true`，让输入仍不可交互而图形保持自身颜色；冷却遮罩继续由所属表现层管理。默认值false保留普通按钮的禁用暗态。运行时切换该选项会撤销已捕获的旧禁用乘色并重算当前状态，后生成子图也不再额外压暗；持有方关闭时恢复原选项。此属性属于Common AOT控件，旧母包不能仅靠业务热更获得。

原片依据为既有 P2 的 `p2-0720-0728.mp4`：本轮实际查看确认前和确认后原帧，终禁「完成选择」亮态转为「等待中」连底/字一起暗。截帧、来源时间标注、已知版本/倍速缺口和红绿状态保存于 `.artifacts/button-disabled-review/Report.md`；不能用项目截图冒充原片。新增 `ButtonDisabledTests` 与 `ButtonDisableLife` 覆盖三个 Transition、原作者颜色恢复、CanvasGroup、按压转禁用、异步 busy/取消/重绑和池化。协调者实际 Edit RED 4/4 失败后已实施：不覆盖 Graphic.color，普通图形以独立 renderer 缓存按 RGB×0.5 压暗，alpha 保留；ColorTint 底图保留作者 disabled RGB 但修正默认 alpha 衰减，有专用 disabled Sprite 时保留原图。状态切换先清旧反馈，隐藏时释放，重开按自身业务属性重建。Play RED/GREEN、原页面与 Player 均由协调者继续统一运行，不以源码实现称已验收。

原始 Play RED 已自行读取联合 XML，ButtonDisableLife 精确6项为1过5败、0跳过，大弹板按压保护已过；不能把联合26项中的其它模块结果并入本控件。补查 TMP 3.0.7 源码发现 fallback/图集子网格可晚于首次禁用生成，第7项用真实 `TMP_SubMeshUI.AddSubTextObject` 得到有效 RED：R 应低于.612而实为.68，1失败0跳过。收到后才加入仅自身业务禁用期间的 Canvas.willRenderCanvases 回调，遍历不分配临时集合，原有 Graphic 不重写，仅缓存新增 owned Graphic 并暗一次；隐藏/销毁解绑并恢复。最终11项 GREEN、真实页面与 Native 仍待协调者，不能以当前源码或旧回执称已通过。具体来源和过滤器见上述报告。

`RewardNotice`/`RewardNoticeBinder` 位于HotUI，只接收调用者传入的显示文案、头像、物品数组、数值字符串与可选原SFX；不引用Mail/FoundationDemo，不领取或发放奖励。它复用原 `friend_calculate` 的alpha横板、共用HeroAvatar星级/等级、UGUI物品模板和 `UIPanelBase` 淡变；181.4秒小物品pop仍用ItemTooltip。`ScopedUiAudio.For(scope)` 共用OneShots并将父token取消切回Unity上下文淡退，范围未显式Dispose也不会留下尾音。原21.520帧、源cap、工具和当前待Unity/Player验收边界见 [工具来源](../../../Tools/Attendance/README.md)；不把原片+11展示成项目已实现友情点结算。

`Presentation.BlurBackground`默认false；显式开启才由普通HotUI `NoticeBackdrop`借现有BindingMap协程，在帧末捕获一次实际下层（含Overlay顶栏），以独立临时RT/材料作横纵三角RGBA核，再恢复默认UI材质显示快照。新调用者await `OpenAsync`；旧`Open`包装观察异常。准备时透明组及子组禁止越过父淡变，保持透明点击面阻挡下层；内容/声音在准备结束后才进入原UIPanelBase淡入，关闭先完成淡出再随opening释放。父取消立即隐藏、停协程、归还RT与材料；3秒失败降级到原横板并记录warning，尺寸改变清掉旧快照，均不能算模糊视觉通过。

`FriendBackdrop.mat`的range6（以720高计）/sample5来自原21.520帧的项目拟合起点，并非已取得的原runtime uniform；`NoticeBlur.shader`保留原方向核vec4，在线性项目以texel中心还原gamma再双线性采样/累积，避免先线性过滤后转换的偏差。`MailBackdrop.mat`独立range0，不接入现有Mail领奖链；其它modal没有自动开启blur。每次2464×1200的3个ARGB32 RT约33.84MiB，完成后只留1个约11.28MiB，是计算值，GPU耗时/实际峰值/颜色与方向仍待Root测量。

本轮Root已实际留存Edit红4/4、Play红3fail/1skip；后者EOF捕获项因Editor batch不派发WaitForEndOfFrame而明确跳过，不是通过。新增`NoticeBackdropTests`、`NoticeBackdropLife`与回归`RewardNoticeTests`/`RewardNoticeLife`的绿灯、生成预制、原图/修前/修后、实际声音和新母包Native由Root统一执行。来源、准确过滤器与当前边界见[实施草案及记录](../../../.artifacts/entry-filter-review/RemainingAudit/BlurPlan.md)。源码存在不代表真实友情业务、已到账、Native或已分发。

`RosterFilterControls`由主页、模拟战、竞技场及两灵药的同源筛选实例消费，继续只接受字符串、筛选数据和回调，不反向依赖业务类型或资源。能力排序使用独立子列表，套装多选提供 `AcceptSets`，原 `SelectedSet` 单选入口保留；`Matches` 可显式传当前等级上限，省略仍为60，主页按实例星级传入30/40/50/60。控件重开保留选择、独立Opening Scope移除监听，点板内不关闭；无对应DTO选项保持可见禁用。两灵药只以内联能力容器作实例布局覆盖，不复制预制。实际红绿与参考边界见[本轮筛选](../../../Docs/Plans/RosterFilter.md)。

源效果槽保留未实现条目，选择/反选同时控制各项原绿色底与check勾；禁用排序只改变原RGB，保持透明点击面alpha和隐藏Image状态。套装空选择使用原All精灵，真实选择后隐藏。Common只消费BindingMap和稳定key，不读取原游戏表或引用业务资源；原82表、专用原图和字体/框尺寸由Arena编辑期生成器提供，名称反查由持久Nodes源表生成。

## 2026-12-02 通用提示与资源身份

所有提示继续调用 `new GameToastBinder(view).Show(message, ownerScope)`；同一Binder重复Show会取消上一次提示并从头上浮。共同使用原Notice背景、0.25秒上浮/1秒停留/0.5秒原地淡退，使用不随timeScale变化的时间；关闭/销毁及owner取消会复位并释放声音。通用预制自己持有UiBlocked（与原baloon_message PCM相同）的弹出音，调用方不再追加同一Blocked提示音。与按钮自身的点击反馈分开。原片依据、7项通过回执、尚未实际听验及受控/Player界限见[实施记录](../../../Docs/Plans/UiNameRepair.md)。

`SourceAssetKey.Of/Resolve`返回原资源身份，供原图、Spine纹理、音库、状态图标与稳定地址使用；`LabelFor`只把原basename转换为Resources的物理basename。SourceKeys来自持久NameMap，不重命名协议值、BindingMap key、shader或原资源内部字段；更名不能只改Unity Object.name后继续以它作source key。NodeLabel在Core，Common只依赖其节点边界；见[ADR018](../../../Docs/Architecture/Adr/ResourceNaming.md)。

共享HeroLevelBadge以30×27原坐标为缩放基准，元素色底24×21、偏移(-0.99,+1)，文字点阵26×34按0.55、字距7.7和中心(-0.04,+1)布局；各入口仅摆放同一预制，不单独拉伸图片而固定文本字号。图形回执6/6与布局41/41已过，最终普通头像和站位Player实拍另验。

## 2026-12-01 英雄界面与单文本数字修订

本轮现行源码、原片依据和逐状态验收范围见[实施记录](../../../Docs/Plans/HeroUiEntryFollowup.md)；截图、测试失败与修复、包身份和未完成项以 [R60 交付记录](../../../Docs/Delivery/R60UiFollowup.md) 为准。Common 的等级、宽卡与强化角标合同已改变，需要新 AOT 母包；当前新母包待构建，不能沿用 R59 的 Player 结果声称本轮已通过。

英雄数字统一由整串 `GameText` 配合原图位图字体绘制：`HeroLevelDigits.asset` 保存原橙色 `hero_lv_*` 字形，`EquipmentEnhancementDigits.asset` 保存白色 `itxt_num*_b` 字形。字形原 RGBA、透明留白和 advance 保留，调用方用字号、字距和锚点适配原布局，不再按每个字符创建 Image。`HeroLevelBadge` 使用 `value`，Binder 的入口为 `Show(BindingMap,int)`，仅该共享徽标保留 D2（`01`、`09`）。`HeroRosterCard` 使用 `rosterLevel`、`power`、`speed` 三个 GameText；各消费页决定启用哪一条，MAX 保留静态图片。背包、宽卡、资料与 HUD 的等级保持原不补零格式，宽卡 CP 不加千分位。

两份字体的最终材质使用 `Res/Materials/SourceBitmapNumber.shader`（`AstralOath/UI/SourceBitmapNumber`），唯一绘制 pass 为 `UsePass "UI/Default/Default"`。包装层只为 TMP 补 `_CullMode=0` 与 `_Padding=-1` 元数据，避免回退 SubMesh 因父材质缺 CullMode 报错，以及非 SDF 默认 padding 额外扩出 1 像素透明 quad；原混合、PNG 描边、图集和既有 GUID 保留。字体材质就地迁移并显式重置这两个值。`SourceTextVariants` 同时收集无关键字、`UNITY_UI_CLIP_RECT`、`UNITY_UI_ALPHACLIP` 及两者组合的四个 UI 裁切变体。

纯 `UI/Default` 是对照实验，不是最终可直接供 TMP 使用的材质。受控透明 RT 的 `+15` 样本中，旧 TMP Bitmap 将均匀 alpha 128 写成 64；纯 UI/Default 恢复覆盖框，未裁切样本严格 mask 差异为 0、最大 RGBA/alpha 差异为 1。真实 Mask 与 RectMask2D 的两组实验最大图像差异均为 1 LSB；RectMask 边界存在 alpha 127/128 的量化跨阈值差异，不能将其 raw mask 写成 0。包装 shader 的整合回归与包/Player 状态以交付记录为准，不能用这些局部实验宣称全页面或 Player 逐像素一致。

`InspectionPanel` 在热更 UI 层复用 AOT `InfoPanelBinder` 的主卡和关联卡布局，并将主卡竖向中心对齐技能按钮中心；靠近边缘时按安全区夹取整组位置，关联卡保持原间距。松手、取消或窗口释放沿用公共淡退及绑定清理。`HeroSkillButton` 的源图透明边由具体页面的图标/边框实例覆盖处理，按钮尺寸、可见图形尺寸和间距分别核对，不通过缩小整颗按钮掩盖边框错位。

`SourceBackdrop.mat` 是可复用的深灰幕样式，保持 Image 顶点为白色，把精确色值放入材质 uniform，避免 Linear Canvas 的 8 位顶点色使暗部在 12/21 间跳档。刻印实例采用该样式；仍由 `UIPanelBase` 控制淡变和整板按压保护。原片白墨/黑底亮度约 60/14，末次实拍为 60/16，未宣称其它底图的每个像素完全一致。

共享弹窗渐变位于 [HotUI/WindowFade.cs](HotUI/WindowFade.cs)，随 `AstralOath.Client.UI` 更新。页面与战斗可使用相同的打开、反向关闭和生命周期取消逻辑。非 UGUI 的 Spine 网格通过透明度回调同步过渡，面板完成退出后再隐藏根节点。[统计弹窗连续帧](../../../.artifacts/battle-result-fade/qa/statistics-fade-frames.jpg)

`EnterAsync(seconds, AnimationCurve)` 允许调用者按原片配置入场透明度曲线，未传曲线时仍使用既有 SmoothStep。英雄升星结果的幕下遮挡与正文各持有独立 WindowFade：遮挡按固定顶栏图形的实测可见度换算线性混合，正文保留较慢的淡入；退出和取消沿用通用逻辑，不在动画回调中结算。

带成功音等固定时间标记的演出可调用 `EnterAtAsync(startRealtime, seconds, opacityCurve)`。起点使用 `Time.realtimeSinceStartupAsDouble` 对应的绝对秒数；首个渲染帧按照已过去的时间取曲线进度。普通窗口继续使用 `EnterAsync`。弹板在松手时立即释放交互，淡退到零后才隐藏视觉根节点。

竞技场队伍战斗力使用 `Res/Fonts/DinmedNumbers.asset`，从已有 Dinmed 数字字库烘焙数字与千分位分隔符。签到日历、邮件附件和背包物品都嵌套 `Res/Prefab/ItemTooltip.prefab`（GUID `79e2dfcb8d249b64986d726e1ecc7dce`）。`HotUI/ItemTooltipBinder.cs` 由热更程序集 `AstralOath.Client.UI` 编译；业务提供标题、图标、稀有度、数量、说明与长按锚点。锚点贴近屏幕边缘时共用浮窗会自动避让，放开或关闭页面时由绑定作用域收起。物品详情可单独显示，背包的右侧常驻详情保留所选物品。[背包长按实拍](../../../.artifacts/r57-visual/after/bag-box-tooltip.png)

2026-11-28 R45候选新增`Res/Prefab/SingleItemReward.prefab`（地址`common/single-item-reward`），供业务嵌套使用同一单项奖励蓝条。64帧原底、PMA星图、源CFX/粒子审计位于`Res/SingleItemReward`，加色材质在`Res/Materials/SourceAdditive`；既有图集/材质移动保留GUID。预制只挂通用控件/BindingMap，普通`SingleItemReward`/`SingleItemRewardBinder`留在已登记Mail热更程序集，Common不引用业务类型。调用者在权威成功后传入图标和纯文本，以累计unscaled时间推进；267ms源burst为50+30粒子，关闭/重播清理，不结算或发奖。验证、原片与包状态见[本轮计划](../../../Docs/Plans/HomeSocialVisualFix.md)，以最终交付证据为准。

字体既有边界：`EpicSeven.asset`的回退依赖仍包含旧FoundationDemo目录的`FoundationFont.asset`，两文件均有本任务前用户改动。本轮未修改/移动它们；共享奖励沿用Common字体，回归核对没有新增Mail或其他业务素材依赖，并单列继承的字体依赖。不能据此声称历史资源目录债务已清理。

公共未完成提示资源为`Res/Prefab/FeatureNotice.prefab`（`common/feature-notice`）：复用原`msgbox_renewal`底板、装饰与关闭箭头，点击关闭并有Common受限提示/关闭反馈，区别于2秒自动消失GameToast。普通View/Binder和独立窗口组装放既有热更FoundationDemo，Common不依赖Profile/Chat，也未新增稳定AOT类型。最小来源与覆盖率转换记于`Res/Textures/FeatureNotice/SourceManifest.json`；实际Play验证一次关闭、重开和父作用域解绑。[本轮依据与验收](../../../Docs/Development/HoProfiChReferen9C52.md)

11/28用户再次否定内容43的文字视觉，44候选直接修共享SourceConfirmation：首问/说明采用源RGB180全不透明并同29号；圆角按钮保持原字体/Normal/400，白色SDF描边从.28降至.06。Canvas已转换顶点色，预先.linear的候选实拍117灰失败，直接RGB180后实拍180，与原片核心灰度一致。实际测试MailPrefab8项、Play7项及受控图片已通过，Native44/新包仍待本轮集成，不称已分发。源参数、材质字段或Editor通过不能替代实际Player的灰度/笔画检查；43shader缺失修复虽然正确，字色/字重仍需另行比对。

邮件等原版大横幅确认现可嵌套 `Res/Prefab/SourceConfirmation.prefab`，统一 `surface/title/body/cancel/confirm/cancelLabel/confirmLabel` 契约。圆角蓝/金按钮分别嵌套 `Styles/RoundedBlue/ConfirmButton.prefab`、`Styles/RoundedGold/CancelButton.prefab`，保留原节点388×128、.53缩放后的切片端帽与 UiAccept/UiCancel 原声。它们与装备直边样式各自独立，业务不再直接拼底图。编辑入口 `ArenaUiBuilder.SourceMessageBox.cs`，最小导入 `Tools/Arena/ImporMessaBButto8E14.py`；调用者改嵌套文案后须记录 prefab overrides。详情与当前验收边界见[邮件UI复核](../../../Docs/Delivery/MailUiFollowup.md)。未修改Common运行时代码，不因新增预制资产自动要求强更。

普通装备强化角标用原 `_upgrade_num_orange` / `_upgrade_num_red` 九宫格纹理，`NotificationBadgeBinder.Set` 接收当前最大强化等级（普通装备 15；神器随突破增加）。+0 隐藏编号，未满橙底、满级红底，通知红点仍使用原通知纹理。复用时重置纹理、颜色和标签；同一等级的上限改变也会重画。生成入口 `ArenaUiBuilder.BuildEquipmentSlotAssets`，来源清单 `Res/Textures/EquiEnhanBadSour94B4.json`。[强化方案与验收行为](../../../Docs/Plans/EquipmentEnhancement.md)

`UiAudioPlayback` 为每次二维播放创建独立音源，保留该次播放的音量、音高与混音通道。音源所属的 Canvas、控件或演出关闭时，正在播放的声音按非缩放时间淡出 0.20 秒。重叠点击和新页面的音量各自独立，音效自然结束时立即回收。已接入通用点击、召唤演出与获得语音、战斗合击提示、灵魂燃烧、竞技场门和胜败结算。角色普通日语语音的 `VoiceService` 和 FMOD 原生事件另有各自的播放生命周期。[本轮证据与限制](../../../Docs/Delivery/EquipBattleRevieD89B.md)

Foundation 通过 `ui/audio/<小写文件名，不含扩展名>` 收集这些音效。每次播放由 Bootstrap 对已安装且与传入对象相同的 AudioClip 单独持有 YooAsset 句柄，播放结束释放。窗口立即释放自身的预制和配置句柄，音效尾声继续引用所需音频包。启动内置音和运行时生成的 AudioClip 使用直接引用。该改动涉及 Common 与 Bootstrap AOT。

原版横幅确认窗使用 `SourceMessageBox` 或 `SourceWideConfirmation`，分别按 `msgbox.csb` 与 `equip_change_popup.csb` 的源图、切片及透明度绘制；源渐变上不再叠实色内层。两张用途副本保留不同 cap，亮白细边单独换算线性覆盖率，来源和哈希见 `Res/Textures/ArenaCommonSource.json`。`SoftModalSurface` 继续供开发 GM 自有弹窗使用，不作为原版业务弹窗的替代。[原素材复核](../../../Docs/Development/UiMaterialReference.md)

`SourceMessageBox`的覆盖率校正图使用Point采样：白色低alpha细线与不透明深色相邻，普通直通alpha双线性插值会在二者交界生成比原线更亮的1px接缝。11/28实际图形复拍中峰值中位约124降至60–86（随底层内容不同），PNG/GUID不改、只修此特定源图的采样，其他UI继续原过滤方式。原帧与修前/修后见本轮邮件复核。

原文字描边还依赖编译后的shader变体。42实际DX11包的TMP Mobile shader虽保存OUTLINE_ON名称和正确材质，却剔除了四种对应程序组合，导致Editor正常、Player变细。`ArenaUiBuilder.SourceTextVariants.cs`生成SVC，通过Foundation显式`common/source-text-variants`收集器/PackShaderVariants进入shared shader bundle；不向只允许层级组件的BindingMap塞入资源，不修改Common/AOT或GraphicsSettings。43实际bundle vertex/fragment各8程序、四种描边组合完整，1080/4K原生确认图已实际查看并恢复描边；验收检查实际shaderbundle两个stage的编译组合，再看Native图，不以SVC.Contains代替。

启动 Canvas 保存页面与装备反馈的原音引用，按钮关闭后声音可继续播放，根 Canvas 关闭时才开始淡出。背包和英雄页的返回声与竞技场取消声可分别配置。[原声音轨与验收](../../../Docs/Delivery/InventoryAudio.md)

战斗技能图标按住时保持原亮度。共用角色滑条在玩家输入或惯性带动卡片跨过焦点时播放原版短音，初始化、筛选和代码定位保持安静。[原声匹配及回归](../../../Docs/Development/RosterScrollAudio.md)

`GameButton` 默认按下不变暗。通用确认和取消按钮启用 `DimOnPress`，文字、价格和图标随按压变暗，专用按下贴图保持自身明暗。复用这两种预制体制作勾选框或回放工具图标时，在实例上关闭 `dimOnPress`。独立的按下贴图、内容位移和禁用态仍可使用。这个通用控件位于 AOT 程序集，Windows 旧母包无法通过业务热更替换其实现。

Common 提供通用组件和资源，业务文案、图标数据、事件和生命周期由调用方持有。

2026-11-26–27：装备及神器入口共用 `Res/Prefab/Styles/{Blue,Black,Green,GreenCost,Check}/ConfirmButton.prefab` 和 `Styles/Gold/CancelButton.prefab`，继承现有通用 button/label 契约；金币底、勾框、选中底作为嵌套绑定管理。编辑入口为 `ArenaUiBuilder.CommonInventoryButtons.cs`，源图由 `Tools/Arena/ImportBagButtonsC31A.py` 最小导入。大横幅或其他原版样式不自动合并为装备蓝按钮，范围见[本轮验收](../../../Docs/Delivery/EquipmentFollowup.md)。

强化角标两张源图均为30×30，cap(12,11,3,8)换算为Unity border(12,11,15,11)，不能以显示宽39/44计算右边界。`AuthoredHeightLayout`按宿主高度统一缩放原尺寸组，数字和底板不分别拉伸；`NotificationBadgeBinder`按当前上限选择普通39/满级44宽，通知点恢复31宽。原图坐标补偿保留暗边/阴影留白。

`NotificationBadge` 当前直接启用既有 `label(GameText)` 绘制 `+N`，使用 `EquipmentEnhancementDigits.asset` 的原始字形和前缀 15/数字 16 的 advance。`+0` 关闭编号，有通知时保留原红点；从 `+15` 切回 `+3` 或红点时重用同一文本，不生成、隐藏或保留逐字 Image 兼容节点。`BitmapNumber` 是历史实现类，当前角标预制与 Binder 不再依赖其组件或 `number` 绑定。此次 Common AOT 合同变化须随新母包交付，旧母包内的校验与绘制实现不能由业务热更替换。

11张数字字图使用现有`AstralOath.ImportOverride`，显式RGBA32/Uncompressed、26×34、不缩NPOT、不生成mip；保持原PNG及GUID。只写meta无压缩会被通用导入器重新覆盖，`ImportEnhancementDigits.py --check`现同时检查导入配置，`EnhancementDigitImportTests`强制走实际导入后检查Texture2D及目标平台设置。11例有效先红后绿，图形Editor44项通过；不能从旧Compressed配置倒推旧小图实际发生GPU BC失真，Native格式另由开发Player验收。

装备卡左上物品等级使用 `Res/Fonts/EquiIteLeveDigit6455.asset`。这个静态 TMP 字体从项目已有的 EpicSeven.ttf 烘焙 0–9，内含数字图集和带细暗边、短阴影的材质。方形缩略图与网格共用同一份预制。右上红标显示该实例的强化等级。

普通装备网格使用 `EquipmentItemCard.prefab`，包含品质底、装备图、等级、套装、佩戴者、选中框、主属性以及嵌套的强化角标。装备详情、单槽比较使用 `EquipmentStatRow.prefab`，名称靠左，数值靠右。两份预制只挂基础控件与 BindingMap，使用它们的装备 View/Binder 归属 Home 热更程序集。父页面可在嵌套实例上调整尺寸和字级。[原版录屏及复用范围](../../../Docs/Development/EquipmentUiReference.md)

国服 11 月 21 日录像 01:34 的左侧戒指，品质底可见宽约 139 像素，套装标约 55 像素，佩戴者圆框约 73 像素。R28 把 84×84 物品图与自带透明边的 96×96 品质底拉到同宽，武器遮住了底色和部分边框。网格与方形缩略图现共用一个方形父节点，按底图 96、物品 84、套装标 44、头像 48 的设计尺寸排版。头像使用嵌套的 `PlayerAvatar`，蓝底、圆形裁切和金框随佩戴者一起显隐。

取绿色品质底 Alpha 大于 128 的 7,036 个像素，在 96×96 坐标系查看上层物品 Alpha 小于 16 的位置。R28 铺满的竞技场武器特写仅露出 35 个底纹像素，恢复源尺寸后可露出 674 个。训练武器现按模板分别使用全剑图，两件各露出约 63% 的品质底。实际绘制还包括角标和佩戴者。1478×720 复拍中，套装标可见宽从 25 增至 34 像素，佩戴者金框宽 44 像素；原片按相同高度折算约为 34 和 46 像素。

`EquipmentSlot.prefab` 内置底板、空位符号、装备图和一个嵌套的 `NotificationBadge.prefab`。各界面在自己的预制体中摆放槽位实例并指定底板、占位图和位置，`EquipmentSlotBinder.Set` 绑定当前物品和强化值。空槽只显示占位图，有装备时显示实际装备图，强化等级大于零时角标显示 `+N`。`NotificationBadgeBinder` 也可独立用于无数字红点；重复绑定会清除上一件物品的图和角标。

- `Res/Prefab/ConfirmButton.prefab` 提供九宫格绿底、按下状态、`GameButton`、`GameText` 和本地点击音效。右键 `UI/通用确认按钮` 可创建预制体实例，通过 `BindingMap` 的 `button` 与 `label` 绑定行为及本地化文本。当前战斗暂停菜单复用该按钮。
- `Res/Prefab/InfoPanel.prefab` 与普通 C# `InfoPanel` / `InfoPanelBinder` 配套。父界面传入预制体、Canvas 容器、来源图标和文本。Binder 复用主面板和关联说明，支持纯效果卡和带魂力、冷却、燃魂、强化分区的主卡；页面超长可滚动，弹板被限制在可用安全区。暂停、关闭或销毁所属界面时关闭并释放。
- `GameLongPress` 统一 EventSystem 鼠标左键和触屏，使用非缩放时钟，默认 0.10 秒。移出、拖离、禁用及失去焦点取消。已消费的长按不会触发 `GameButton` 的点击，短按及键盘提交沿用原生 Button。
- Unity 菜单 `Tools/UI/生成通用预制体` 由同一编辑器入口重建。预制体只挂标准 UI、项目基础组件和 BindingMap。战斗通过场景直接引用这两个预制体。长按说明默认使用 Common 的 EpicSeven TMP 字体。其他内容包采用地址加载时，在该包内登记相应预制体及字体依赖。
- 点击声从源 FMOD `event:/ui/btn_normal` 通过原生 WAV 渲染并裁剪静音，播放不依赖场景 FMOD bank。视图贴图与 WAV 的来源见 [本轮验收](../../../Docs/Delivery/BattleInspectionUi.md)。

技能说明主卡保留原图透明阴影并由 InfoPanelSkill 材质在 Unity 线性色彩空间校正实心区域。排版参数从可见边框向内留白。跟随锚点移动只更新位置，安全区或内容变化时才重新测量文字。


使用长按触发 InfoPanelBinder 时传入触发源 GameLongPress。面板在该手势结束、移出、取消或控件禁用时关闭；按住期间面板不截获原触发源的指针。短按仍按普通点击处理。

## 竞技场复用组件

- 英雄详情和模拟战目录使用同一个 `FocusedRosterScroll`。它按舞台高度排布 361×112 卡片，常规模式在 720 高参考画面中让实色牌面高 89、相邻中心距 59，焦点上方容纳两张前序卡。焦点卡覆盖邻卡，右边缘延伸出屏幕。改变窗口比例会保留当前滚动位置，鼠标滚轮和拖拽松手吸附到对应的可选行，由业务 Binder 决定如何预览或选中。
- `ConfirmButton` 和 `CancelButton` 使用竞技场原版绿、棕正常及按下贴图。两者通过 `button` / `label` 绑定文本和行为，分别引用原版普通确认声 `UiConfirm.wav` 与取消声 `UiCancel.wav`，由 Canvas 级音频源播放。快速关闭面板时音效可继续播放。标准尺寸为 288×91.5，对应原版 1280×720 参考系的 192×61。正常图和按下图使用相同的原版九宫格切边，31.5 号粗体近似原版白色细描边，文字中心略向上。业务界面可按参考图覆盖实例尺寸。
- `ChoicePopup` 提供占满父容器的 `dismiss`、可定位 `body` 和模板 `choiceTemplate`。单列选项可用普通 C# `ChoicePopupBinder`，多列筛选可向同一个 body 添加控件并绑定 dismiss。父界面负责将 body 约束在自己的安全区。
- `PlayerAvatar` 通过遮罩、原版圆框和可选的房主标记及徽章显示头像。调用方提供已加载的 Sprite 和资源生命周期。可通过 `PlayerAvatar.FromInstance` 绑定现有实例。预制体自身不拦截点击。
- 菜单 `Tools/UI/生成竞技场通用预制体` 重建这些 Prefab，右键 `UI` 可直接创建实例。原版贴图、源 CSB、尺寸及校验值见 `Res/Textures/ArenaCommonSource.json`。

- `GameToast.prefab` 在安全区下方显示已有本地化提示。使用 `GameToast.ForInstance` 绑定嵌套预制体，并让 `GameToastBinder.Show(message, owner)` 持有页面或浮层的 `BindingScope`，提示在所属父节点内置顶，最新消息替换前一条。上浮 0.25 秒、停留 1 秒并原地淡出 0.5 秒。底板不拦截点击，默认使用 UiBlocked 声音。蓝色装饰使用原版 `img/_cm_popnoti_bg.png`，SHA-256 为 `c777f0234957bd5107edacb105cc3f6c93796d099802c9ad50c63dd08c39b897`。

## 通用触点和键盘反馈

根 Canvas 配置 `GameUiFeedback`。普通点击、确认和关闭弹窗用 `UiConfirm.wav`（`event:/ui/btn_normal`），返回和取消用 `UiCancel.wav`（`event:/ui/msgbox/btn_cancel`），受限操作用 `UiBlocked.wav`（`event:/ui/popup/down_neg`）。可见但不可点击的控件按需启用 `GameButton.BlockedFeedback`。需要等输入校验再决定是否播放反馈的按钮可设为 `Sound.Silent`，由 Binder 在得到校验结果后调用 `GameUiFeedback.Play` 播放对应音色。返回图标按返回语义，点击弹窗外的关闭区按关闭语义。各反馈在 Canvas 级音频源播放，关闭窗口时声音正常播完。资源来源见 `Res/Textures/UiFeedbackSource.json`。

`OnScreenKeyboardInset` 获取原生键盘边距。聊天底栏等指定了单个输入框的容器按整体底边避让。登录和注册这类多输入框表单留空 `input`，跟随当前选中的子输入框底边移动整个表单。焦点移出或收起键盘后还原。Android 11 及以上读 IME Inset，Android 10 从窗口可见区域估算。

`ui_touch_def` 主体采用原版 Spine 2.1 网格和淡出曲线，按录屏收细外圈。外围粒子采用原版贴图、两组发射参数、色带与叠加混合，环淡出后仍短暂可见。32 帧共用一个图集和一组固定池容量，每次点击有不同粒子方向，拖动取消且图元不参与射线。`GameButton` 的 Sprite Swap 使用预制的正常／按下纹理，附属箭头等图片可共用同一按压状态。`DesktopDisplayMode` 管理 Windows F11、无边框全屏和可缩放窗口，窗口尺寸在本次运行内恢复。

玩家名细阴影共用 `Res/Materials/Resources/PlayerNameShadow.mat`，与 EpicSeven TMP 字体及同一图集配套。它使用细黑底阴影，不对全局字体实例改写；新增使用场景应为对应 GameText 指定该字体与材质。

HeaderBackButton 与 TopBarToken 供顶部导航复用。全屏子页由 UIPageLayers 独占显示；透明确认窗可以压在任一页之上，BindBack 跟随窗口的 BindingScope。GameButton 的可选 pressedContent 与按下图同步移动并在释放时复位。

### R47热更接入说明

`FeatureNotice` 通过 `CanvasGroup` 淡入和淡出，时长分别为 0.18 和 0.16 秒，由 Binder 负责取消和释放。整板背景及空白区按下时保持亮度。运行时可设 `GameButton.KeepBrightnessOnPress = true` 暂时抑制按压暗化，设回 `false` 后恢复控件配置。
技能详情共用 InfoPanel.prefab，右侧每个状态或机制各实例化 SkillEffectPanel.prefab。战斗、英雄与资料页通过长按共享该布局、图标和状态色。强化等级与每档效果独立排版，长说明可换行；当前项目所有强化档均点亮。CommonUiPrefabs.GenerateSkillPanels 生成两个预制；当前生命周期与竖向跟随由热更 `InspectionPanel` 适配，Common AOT 的数字合同变化另须随新母包分发。
### 三处英雄目录的公共卡条

竞技场编队、英雄页与模拟战选人以嵌套预制引用 `Assets/Game/Common/Res/Prefab/HeroRosterCard.prefab`。斜边遮罩、宽头像、焦点底板、职业、元素、星级和数字位置共用一份布局。卡面常量美术位于 `Common/Res/Textures/HeroRoster`；运行时角色资源和不同页面的数值由所属模块绑定。卡面按原图宽度在遮罩里对齐。滑动、近大远小和松手吸附沿用 `FocusedRosterScroll`，页面选择仅影响自己的业务。

执行 `AstralOath.Editor.ArenaUiBuilder.GenerateSquadRosters` 可同时更新公共卡与引用它的三个预制。EditMode 的 `ThreeRostersUseOneNestedHeroRosterCard` 检查三个页面实际挂载的是同一个嵌套资源。

竞技场关卡列表和通关阵容的方形头像共用 `Res/Prefab/HeroAvatar.prefab`。头像包含脸、边框、可选职业和星级，以及嵌套的 `HeroLevelBadge.prefab`。布阵双方的头顶等级也使用同一个等级预制。等级用单个 GameText 显示两位数，1 级为 `01`；头像和布阵标记采用 `mob_icon.csb` 的 26×34 字形、55% 缩放与 7.7 源单位步距，底片相对框偏移 (-.99,+1)。徽章以 30×27 作者尺寸等比适配；战场 `hp_bar.csb` 的 53% / 8 步距由独立场景布局保留。执行 `ArenaUiBuilder.GenerateTowerShop()` 会依次生成等级、头像与竞技场预制。白字字体为 `Res/Fonts/WhiteDigits.asset`，源图身份 `itxt_num*_b` 由 SourceAssetKey 保留，元素和竞技场专用底片由所属页面提供。

飞翔灵药、觉醒灵药的候选列表与竞技场的关卡、通关阵容嵌套同一份 `HeroAvatar.prefab`（GUID `4555729892a9d08438d32554f911def3`）。`HeroAvatarBinder.ShowStars` 按本次实际星数取首尾星的边界，将它们的中点对齐头像中心。换人和换星级会重新计算位置。英雄名单和模拟战右栏使用宽型 `HeroRosterCard`；这类星级跟随元素与战力数字排列。

### 弹板与长按提示

热更程序集 `AstralOath.Client.UI` 中的 `UIPanelBase` 统一管理独立 View 与预制内部弹层的 CanvasGroup。按住整板时保留原色，普通按钮保留局部反馈。整页覆盖与大内板按输入面自身四角的实际几何判断，不用锚点跨度编码大小，也不计溢出的子图形；同矩形的固定中心与拉伸布局保持相同反馈。先实际RED 2过3败后修复，新5项与原生命周期4项（含已发刻印真预制）合批实际9/9、0跳过，核实整板不变暗和普通按钮保留按压反馈；未据此新增截图、音效或业务验收。开窗期间复用父页的 `Panels`，同一节点的连续开关从当前 alpha 反向。`InspectionPanel` 继续使用原 `InfoPanel`、`SkillEffectPanel` 和 AOT 卡片排版，在热更层管理靠近图标的长按、松手退出与窗口取消。接入和作用域示例见[UI 通用规范](../../../Docs/Development/UiBinder.md#弹板的生命周期与按压)。

三枚技能共用 `HeroSkillButton`。它的强化角标嵌套 `NotificationBadge.prefab`（GUID `fc3dae0edbad437d8f6855644e86ec78`），沿用橙色底和位图数字。调用方用 `SetRank` 传入该角色当前技能阶数，默认与零阶时隐藏。

三处宽英雄列表共用 `FocusedRosterPresentation` 和卡面遮罩 `hero_bg_mask`。按选中位置的连续距离，上一张轻微遮暗、再上一张进一步遮暗，已滑到下方或回收至展开列表的卡片会恢复。可见的英雄星级共用原始金星 `cm_icon_star` 和觉醒星 `cm_icon_star_j`，连续星图前部按实例觉醒阶数着色。宽列表保留卡面原锚点，圆头像按实际星数居中。英雄概览四个成长入口嵌套 `RoundActionButton.prefab`，图标与文字可覆盖，三枚技能嵌套 `HeroSkillButton.prefab`。[原片 01:54](../../../.artifacts/r59-avatar/orig-overview-whole.png)

### 结果横板的共用背景渲染

`Editor/ResultBannerArt.cs`给RewardNotice、邮件获得奖励和英雄成长结果指定同一原PNG：`Res/RewardNotice/RewardBanner.png`（GUID `282efd8e4ee040d0ba513d0fed5bb3f3`），切片0/30/0/30。背景共用ResultBanner.mat（生成GUID `b9433358902c2d84591c9359aa49fe97`）的SourceOverlay专用本地过滤变体；普通深色图和分隔规则线仍用默认SourceOverlay材质GUID `9b78526e42b944eeb5aa7c2106e59474`。共享的是背景渲染函数与资源，不宣称三个业务窗口嵌套同一个完整预制。实例分别保留原580/474/491高；成长结果另按原473高裁剪区域叠alpha242原图，避免用实心色或黑条替代。文字和普通关闭箭头保持各自原材质，不套背景合成。

原21.520秒的场景/心形由真实Home透出，原PNG只有alpha230深蓝渐变。先前清空Canvas截图缺下层场景，现图验用真实HomeWindow，不往横板画入场景图。实际原图、CSB、失败回归与边界见[结果横板复核](../../../Docs/Delivery/ResultBanner.md)；最终生成/GPU绿灯、三入口实际照片及原生包以协调者本轮回执为准。

SourceOverlay现输出预乘能量，使用One/OneMinusSrcAlpha，Gamma分支同样预乘coverage；不改变原alpha或蒙版字段。实际原生尺寸白17/58像素的误差由直通混合73→修后残差4→预乘0，ResultBannerGpuGreen中7/7通过（含原5类黑色脚部/蓝底/深色/两种蒙版GPU）。分数缩放的原预乘过滤和真实Home同底图仍另作验证，不能把原生尺寸0误差扩大为任意底图/缩放完全相同。

原5/3分数缩放曾真实出现74级交界尖峰，专用ResultBanner材质现启用RESULT_BANNER_GAMMA_FILTER局部变体，只为同一原PNG执行四texel原gamma预乘插值，默认素材仍原单采样路径。没有改PNG或import设置，没有生产读屏/RT。SourceTextVariants经四组合真实红后保留原TMP4+bitmap4、默认overlay4、专用overlay4，共3shader/16variants，并沿common/source-text-variants以PackShaderVariants收集；最终Yoo/Native仍需实际开窗验收。成本与非精确合成边界见[结果横板复核](../../../Docs/Delivery/ResultBanner.md)。
共享`RosterFilterControls`的独立能力菜单按原片先隐藏主筛选的其他分支，保留原菜单锚点与外侧关闭面；选择属性关闭整个overlay，下一次打开先恢复原分支的active及Graphic状态。业务监听仍由开窗BindingScope拥有，隐藏时不重新绑定或修改GameButton基础合同。两药inline能力不进入此模式。三种效果窗打开时只给对应主行保持原白底、黑字和反色All/count徽章，关闭、切组、切到套装或能力时恢复；套装触发键保持原黑底。普通绑定地图提供`effectName_<group>`与`effectBadge_<group>`，Common不引用Arena业务类型或资源路径。
三效果主行闲置文本使用原白色alpha127，开启时黑色alpha255。共享BindingMap新增`abilityPower`图像，独立主能力行以图标展示CP；可选toolbarPower由页面提供，精灵取共享列表的原CP图，文字尾部按原39设计像素边长排放，非power恢复原文字对齐与隐藏图。资源仍由生成预制/所属业务提供，Common没有新增路径依赖。FilterInkRed记录该增量真实失败，新的生成/图形回归由协调者执行。
缩小开关使用所属预制提供的`compactOff`/`compactOn`两组原图状态，保留`compactCheck`旧绑定指向开启标志。Common在原点击与每次开窗时同步组active/标志enabled，不新增提交或异步业务；Home实际缩小、关窗重开和恢复由真实页面回归检查。CompactRed记录修前4条实际失败，源PNG/尺寸与源码检查不代替最终图验。
最终CP排版用新字符串preferred width，ASCII冒号和图标末端+6的源组合关系不受窄toolbar父框钳制；原透明quad可outset，不覆盖冒号。FilterCaptionDiagnostic保留实际负间距，FinalFilterCaption 14:52实际Home完整用例1/1通过，七图及放大图均已实际看；普通scope、开关、其它排序合同未变。这里只是Editor界面/交互证据，不称Native签名包或声画全部通过。

### 装备属性行的锚点闭包调查

EquipmentStatRow当前由HeroInventory28、SingleSlotEquipment18、EquipmentReview18共64个嵌套实例复用，源Label/Value两个具体GameText及Binding保持原身份。47行使用69/1/30可变宽列；管理当前8行、隐藏标题的预览8行、带主属性图标1行存在不同列策略，另17个实例附加图标须防止参与新文本HLayout。不能把所有行硬冻465或直接统一成默认两列。新调查/测试及实际红测范围见[属性行锚点闭包](../../../.artifacts/stat-row-anchor-review/Audit.md)：首次11项4过7败中仅1条为有效业务RED，另6条是Scene→页面→Common原源追踪不足的夹具错误，已修追原源、尚待协调者重跑。当前仅调查/夹具，无公共行产品迁移，不称全部入口或图形通过。
补齐传递上下文：HeroInventory还嵌套SingleSlotEquipment/EquipmentReview各一次，所以三入口实际展开100个placement（Hero64、Single18、Review18），三宽测300条；64仍指唯一直接作者定义。新夹具计数与画廊分页已同步，不能仅按直接64漏掉36个传递出现；实际修正RED/Before仍待协调者回执。

有效修前回执已补齐：Red2 Edit12项8通过4失败（本批11项7通过4失败，另既有cutin1通过），Play画廊1/1、15PNG已逐张查看。300条实测Current/Preview三宽均421.344、MainIcon412.8，其余Default随父宽255.805–668.059变化。源现按内置HLayout表达默认69/1/30和管理三种配置，保原重叠、隐藏标题、17个附加图标与具体组件身份；管理生成器同步复用配置。窄入口GenerateStatRowLayout仅编辑原Common源及三个原消费预制，不重建页面。当前源Ready，尚待协调者生成、GREEN、修后15图/矩形与持久身份审计；不能把修前画廊绿当迁移完成。准确范围/字段审计见同一[属性行锚点闭包](../../../.artifacts/stat-row-anchor-review/Audit.md)。

### 装备属性行迁移已采用

2026-12-03：上述属性行的“待生成/待GREEN”阶段已完成，Root实际审看三宽后严格采用EquipmentStatRow与HeroInventory两份实际变更，SingleSlotEquipment/EquipmentReview字节未变，0份meta复制；Main独立审计未知差异0、别名改号0。原11个源文档、Label/Value具体GameText/BindingMap、17图标及全部字体/样式保留，明确新增99个布局/空间文档。内置HLayout维持四种列策略；根LayoutElement只将flexibleHeight设0，保既有min/preferred，阻止内部填充向父VLayout申请余高；布局测量后恢复两个原序列化styleHash0。

Green2曾在测试绿后发现40位置/宽的真实行高增长及两个hash变化，HeightRed两项实际失败后才修源。Green3实际Edit29/29（13属性行+16主引用）、Play1/1，0跳过；64唯一定义/100位置每宽/300实测最大误差0.000122，原0.003容差未放宽。15对图已逐张查看，12帧RGB完全0，余3帧合计97像素、最大RGB3；这不是整页/Native/声画或分发通过。失败、前后图、准确源码位置及采用回执见[属性行独立对照报告](../../../.artifacts/stat-row-anchor-review/Report.html)。

2026-12-03 普通确认按钮新增CaptionLayout内部所有者：101处普通文字使用原生水平布局的两侧空间，27个cost/check及特例保持原几何；Root不增加LayoutElement，避免影响外层父布局。保留原Label与BindingMap/GUID。实际3宽度303项最大误差0.00014，采用18个实际变动预制；剔除Unity保存产生的142条非目标覆盖并保33旧文档原文，meta未改。Main重扫5471→5370；本轮免报告，只有内部几何JSON，不借此声明整页/分发通过。

2026-12-03 通用装备卡新增EquipmentCardLayout语义布局所有者，保留全部原节点/字体/外框九宫格和方图、材料框配置；source默认、32方图、管理/Review/英雄已穿6槽/材料网格等47位置×5比例真实235项通过，6330组矩形/字形四角最大差0.00031px。Edit3/3、Play两入口与两字号精确回归共4/4；采用5个预制，meta不改。Main重扫5370→5026，其中源内件250、卡内头像/角标外框各47；不是新生效了无关控件。JSON前后数字的Single/Double假失败已保留，改为同Single精确相等而不放宽.003几何阈值。Caption生成器另在真实Unity重跑24资产+24meta字节幂等通过。

签到日格已采用单个 AttendanceDayLayout 原生 LayoutGroup 集中五角色布局：实际 116 个实例记录、580 个内件矩形（含 root/parent 共 812 quad）通过，最大角点差 0.00015401948 像素，小于原 0.003；字号与 worldScale 精确保持，原 Root224、28 个外根、绑定与既有 ID 保留，0 份 meta 复制。该组仅几何布局验收，28 外根锚点另批处理。

ShopLayout仅在既有ShopWindow根集中管理6个响应式矩形，另24个有真实固定父证明的内件由作者入口转换；不接管原商品Grid/Scroll或共享确认按钮的动态居中。四比例40态Before已录，当前为待实际After的布局候选，不据此验收交易、截图或Native。

## 国际服缺失名单首批十人

SourceKeys追加本批新资源的原身份映射，供Pascal物理文件名还原技能、图标与纹理源名。SourceKeys属于Resources内置数据，分发前须核查母包边界，Editor通过不表示已分发。见[接入记录](../../../Docs/Delivery/HeroReleaseBatch1.md)。

2026-12-03：EquipmentCardLayout、ArtifactCardLayout、PlayerAvatarLayout在编辑器拒绝持久asset上的布局写入；三个真实canary先失败，修后12生命周期控制项（普通scene、LoadPrefabContents和实际PrefabStage）及Manage28两项共14全绿。原计算、player编译分支和meta不变。先前Unity额外重序列化为ac29的Hero候选未采用；纯28候选57ddb经导入/测试/退出原文稳定才采用。HomeStageLayout仅管主页4个图片根的中心/高度，人物宽度仍归原HeightControlsWidth。

2026-12-03 通用奖励固定内件7处（展开11条）经实际2/2复测与严格原文核对采用，1352矩形最大角点差0.000032像素；原网格模板/实际clone分别核验，未新增运行时节点或组件。多比例几何核对只改变布局表达，未声称新的像素、音效或交付包验收。

2026-12-04：共享装备卡的对称 Fill 改为直接计算 sizeDelta=upper-lower 与 anchoredPosition=(lower+upper)*0.5，保原拉伸锚点、居中 pivot 和布局含义；三处实际调用均为对称边距。修前5项实际全失败：保存源选框、129普通框、147方图图标、142材料选框均出现非零浮点残差，独立de6消费者导入/重载也不保持原文。只读trace的30次调用均已被持久asset保护挡住，未据此扩写无效guard。共享源仅SelectionOutline中心两float的0候选，既有新建/重生成Configure调用继续使用同一个稳定Fill。当前源码已改，源窄生成、5项及12生命周期复测、精确de6导入/退出稳定性待Root验证；旧含52条新增覆盖的00669候选仍未采用。原失败及调用证据保留于 .artifacts/bag-page-anchor/SerializationDrift。

2026-12-03 锚点续改：新增 BannerTextLayout 由原提示横幅和确认面板分别管理3/2个响应文本，保存标准横向拉伸/中心Y，按实际父尺寸计算正文栏边距，旧文字样式/按钮/遮罩保持。原源与Mail/Shop保存消费者实际2/2，640矩形最大角点差0.000141像素；限定5个Rect四向量+2原GO各一引用/组件，meta和其余原文不变。RoomChat、Records、ShopItem的新增布局分别经真实列表和四比例核验采用，纯节点验收不声称新的音效或像素验收。

2026-12-03 对称Fill改为直接sizeDelta=upper-lower、anchoredPosition=(lower+upper)/2，保留原锚点/pivot/持久资源guard；原选框仅两AP浮点残差归零，实际修正距离0.000000534，18个居中/持久资源/Scene/PrefabContents/Stage/晚期导入回归全通过。新增ReplayControlsLayout接管原回放栏14处位置，8个原Rect+6嵌套根/标签仅换标准锚点，原样式和共享GUID保持，实际2/2、360矩形最大角点差0.000370像素。

2026-12-04：GameToast 三个布局角色（七个保存入口展开21）已取得原始1260条节点、252阶段测量；初始隐藏缓存、624/140原生ARF、真实进入/替换/缩放/停留/淡出流程均保留。候选新增单一ToastLayout监听原Notice尺寸，基准变化保留当前AP相对旧rest的动画位移，活跃Binder只在本次显示范围订阅基准变化，关闭解绑；组件仅显示期间监听Canvas渲染，持久asset禁止写入。声音与时钟业务保持，源窄生成仅三Rect四向量及Notice一个组件引用/一个新Mono文档；实际After与采用待Root验证，未打包。

默认按钮锚点已实际采用：Gold/RoundedGold 默认标签、GreenCost 价格三内件及 Check 勾框共6处源定义（35条展开），V3 实际4/4通过。四比例508个实例/4064状态、16968矩形独立核对最大角点差0.000732像素；资源、颜色、缩放、身份和原生 Caption HLG 状态精确保留。`ButtonDefaultLayout` 按实际按钮尺寸布局；Replay三标签、EquipmentReview刷新与Tower开战价格以5条显式实例归属关闭默认布局，Tower原价格缺省零轴另显式保留，避免继承新默认尺寸。7资产仅声明的布局、原隐式根身份alias、新owner及实例归属记录；其余原文、顺序、GUID/meta不变。V1/V2失败证据保留，未打包。

2026-12-03：头像消费框10处已实际核对并采用：竞技场目录/模拟战、神器佩戴者、成长选择企鹅及背包企鹅共4资产，88帧360条/14168矩形最大角点差0.00015像素，尺寸与缩放精确。Directory 首次隐藏模板补原生初始化回调；保留12个原隐藏缓存，原GUID和其余原文不变。仅节点验收，不另写报告；未打包。

2026-12-04：装备槽共有布局候选新增EquipmentSlotLayout，显式绑定原EquippedItem/SlotSymbol，27消费者用语义profile/index配置；24个已重绑到WornCard.icon的Map.item归原卡片所有者。管理原生ARF保高度，4个已采用Gear列根保持；原52阶段4104条节点及原4/14/2三类边界证明、10拒绝负例保留。仅锚点候选，实际After及采用待Root核验，未打包。

2026-12-03：通用提示Toast21与物品提示Tooltip12实际各2/2通过并采用。Toast7入口1260条/252帧原生ARF及实际进场/替换/resize/停留/淡出轨迹保留，稳定/归基准几何最大角点差0.000504像素；Tooltip4入口72帧216条，原Show安全边距、缩放及clamp writer未改。源只改原Rect四vectors及Toast单原节点owner；原meta/GUID与样式/音效保留，音频不属本轮节点核验范围。未采用失败Shared35，未打包。

2026-12-03：5个末尾弹层锚点已核对并采用：Directory选择框、Mail/Shop确认条和BattleResult徽标原点/背景条。复用原页面布局owner，结算View按实际父尺寸计算位置、Binder渲染订阅随scope释放；同步生成入口。4比例20组原根/父/完整子树前后矩形.003像素内，源仅3原PI/2原Rect四vectors，0新文档/GO且meta/GUID/其余原文不变。仅节点验收，未打包。

2026-12-03：共享按钮35已实际4/4通过并采用7个严格候选。508实例/4064状态/16968矩形最大角点差0.000732像素，颜色、资源、scale/pivot、HLG、禁用/选中/按压状态逐叶精确。4样式复用原隐式rootGO身份物化布局owner，5明确本地布局实例关闭默认owner；Tower3价格保留12个原继承零轴，Records首次隐藏模板显式发布实际宽度。未采用V1/V2失败候选，原meta/GUID与其它原文保持。节点验收，不另写报告；未打包。

2026-12-03：装备槽78、属性行24、固定按钮23已联合实测并采用最终5资产；Slot→Stat→Fixed每个中间源字节严格衔接，未将未单独测过的中间Hero冒称实测。最终Edit3/3、Play8/8；Slot4104行/52帧/36原生显示转移及10拒绝负例通过，最大角点差0.000346像素，45原生高度比和scale精确；修正左helm/armor原450位置及首行隐藏槽初始化，采用原parent边缘差维护184.950012精度。Stat21原PI展开24位置；Fixed15原PI展开23，Potion2由真实布局回调维护；Common508/4064与Flow44状态同步核对。新增组件、376个缺失轴等仅在声明原文闭包内，meta/GUID/原节点身份保持。只节点验收，未打包。

2026-12-04：15处原按钮消费根（23条展开）已与Slot/Stat同批实际通过并采用。13处按已证固定父居中，药水弹层2处由原 LayoutPotionPicker 按实际父尺寸同步；仅原PI八轴，0新增节点/组件。原508实例4064状态及真实回调44状态复核，全部16968+1188矩形在0.003像素内，保留响应resize、资源、状态与原meta/其余原文。仅节点验收，未打包。


2026-12-04 `HeroLevelBadge`、`SourceConfirmation` 的独立源根改为中心锚点，现有消费者的明确定位覆盖保持；`RosterTemplateLayout` 只维护 3 处隐藏横卡模板的暂存尺寸，不随模板复制到真实卡片。最终 Main 原基线与候选实际 EditMode 2/2 通过，70 个保存根、260 个真实入口矩形及 36 个原生横卡克隆的最大角点差为 0.000244 px（阈值 0.003 px）；仅 7 个根及原父节点上的 3 份组件引用/3 个组件文档变化，GUID、meta、原具体节点身份不变，详见 `.artifacts/control-root-anchor/FinalDependency/ActualAuditCurrent.json`。


## ASCII 来源身份

来源清单使用 [SourceOrigins.json](../../../Config/SourceOrigins.json) 登记的 ASCII 来源 ID 表达外部原始目录，仅 Editor／离线作者在恢复、重导入和审计时结合显式参数或 `ASTRAL_SOURCE_ROOT` 解析物理根。该来源字段不是运行时加载地址；资源的稳定地址、原生内部标识及 GUID 保持原有含义。请通过所属作者更新来源记录，不把本机完整目录或中文原目录重新写入清单。

## 信息弹板与长按提示

`InfoModalAuthor` 生成 `InfoModal.prefab` 的圆角银边蓝色渐变底、标题规则和关闭区；副本首领攻略与献身阵位说明嵌套同一来源GUID，以实例尺寸和内容覆盖表达差异，不拉伸购买横幅代替信息面板。原素材 `RenewPopupBgAlpha` 保持原GUID与九宫格边界。

`HoldTooltipBinding` 由Home迁入 `HotUI`，统一管理 `GameLongPress` 的绑定、取消和作用域解绑，现有英雄与新怪物详情使用相同的 `InspectionPanel` 及相关状态卡，不为怪物新造同款弹板。

## 共用备战显示

`TeamFormAuthor` 从原竞技场作者抽取共享队签、队员、名册、筛选和编辑控件，保留原子树的绘制顺序与嵌套身份。`FormationLayout` 的PvE实例配置只维护本页的轨宽、四位置、地板、信息标签和动作区；不会缩放整个共享根或修改竞技场默认配置。准备页HP使用原灰框、填充和分隔纹理表示满血，属于备战显示，不表示跨场保留伤势或真实战斗结算。

共用改名弹窗沿用同一个预制对象及原绑定层级，以所属根 Canvas 的四角转换到原父节点局部坐标，用标准居中锚点及设计尺寸形成全画布遮罩；设计画面留黑边时仍需覆盖页头和右栏。画布尺寸变化时跟随适配，关闭、换队或作用域释放会恢复原布局和兄弟顺序，不能将绑定对象移到 `BindingMap` 所有权外。Canvas 配置在对象启用后执行。

共用名册筛选弹板仍由所属 `WindowCoordinator` 开关，沿用原 `RosterFilterControls`、预制与关闭作用域。打开启用后给同对象配置所属Canvas之上的排序和独立GraphicRaycaster，避免嵌套页中后绘制的神兽或说明越过筛选底板；不移动绑定对象或另建同款弹板。

## 原文字样式作者

Editor `SourceTextAuthor` 使用已核验的 EpicSeven 原字体，根据原字号、节点缩放、描边像素和颜色生成用途独占的持久材质。字号换算为 `sourceSize × sourceScale × designScale`。当前字体实际 SDF 每图集像素变化为 `1/(2×GradientScale)`；原 Cocos 描边向外扩，TMP 默认居中。因此 `OutlineWidth = pointSize×outlinePixels/(2×sourceSize×GradientScale×ScaleRatioA)`，并令 `FaceDilate` 同值以保留原白色笔画。不能把原作1像素写成 TMP 的1.0，也不能侵蚀字面。原sRGB描边色在材质边界按项目色彩空间转换。DungeonTabOutline 与 StatTitleOutline 共用该入口，保持原主字体、主材质及 meta 不变。实际像素回归检查白色字面保留及外扩距离，材质字段不能替代同词画面对照。

`Textures/DungeonBackdrops` 共享七张原整幅背景供副本菜单与静态战场使用，来源和类别配置由 `Config/Dungeons/Backdrops.json` 及正式作者管理。`CommonAtlases.Generate` 明确排除此用途独占目录，防止未来自动把大场景加入UI小图集；其它目录的原有收集规则不变。背景保原尺寸、sRGB、无压缩且不修改原PNG，不迁移既有其他用途资产或改变其GUID。

## 选队期间的操作反馈

`HotUI/TeamFormationBinder.cs` 的 `PickSquad` 等服务器确认后再切换队伍。等待期间锁住选队行、添加队伍、名册加减和战斗开始，临时锁定保留可用按钮的亮度。原本不可用的按钮维持禁用样式。收到结果后按实际队伍和容量刷新，选择失败保留原队。

## 副本配队的背景显示

`ReferenceBackdrop.mat` 启用 `SourceOverlay` 的 `REFERENCE_BLACK_LEVEL`，用于已对照过的副本配队和设置页不透明底图。只赋给背景 Image，默认半透明合成和结算横幅保持各自的采样方式。队伍栏使用 `Formation/Controls/TeamShade`，随共用控件图集收集。`DinmedNumbers` 支持整数、原有分隔符和波次使用的 `/`，不用于角色或技能名。

## 切队刷新与黑场采样

共用 TeamFormationBinder 保留右侧名册的焦点、滚动位置和已绑定头像。队伍变更按四个有序实例 ID 比较，仅在站位变化时提交角色预览并更新战斗力和卡片标记。改名、选队失败或相同阵容仍刷新按钮和当前队伍行。筛选与滚动继续由名册布局负责。

首次打开时，`TeamFormationOptions.IsRosterVisible` 决定是否立刻绑定右侧名册。竞技场默认可见，副本默认收起。收起期间只根据已有英雄实例处理阵容、战力和开战条件，尺寸变化与队伍切换均不创建名册卡片。第一次展开时再绑定筛选和滚动、排序并请求视口附近的头像。再次收起会停用聚焦滚动，保留已创建的卡片及其头像，下次展开按当前队伍更新标记。关窗仍由页面作用域释放头像和事件。用 `FormationEdgeTests.HiddenReadyRosterBuildsOnlyOnFirstReveal` 核对 512 名英雄时收起、切队、调整尺寸及重复展开的调用次数。

整屏黑场使用 WindowFade.ForCurtain 或 CurtainProgress。即使图片上传占满一帧，每帧推进的标准化时间最多为全程的三分之一。普通弹窗和带绝对时间的演出保持原时钟。

### 配队控件与操作声音

共享 TeamFormationBinder 使用 FormationRendering.OwnsSeatVisibility 区分带动画的队伍与普通头像队伍。带动画的站位等表现层完成整队交接再换图。GameUiFeedback 的 TeamAdd 只在英雄实际进入队伍时播放，TeamSwitch 只在队伍发生切换时播放。移除、换位、仅打开名册或点满员队伍不播放上阵音。

## 组合召唤与入门关资源

副本场景来源索引包含七条入门关路由，复用现有背景，不引入业务代码。
