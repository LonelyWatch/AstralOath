# Dungeons

## 入门关

每类副本按服务端的 `difficulty` 升序渲染，`0` 是「入门」，`-1` 表示未选择关卡。切换类别时列表回到顶部，返回已选关时保留其选中状态。通关、解锁、体力、名称和奖励沿用原接口，不将入门与难度 1 的进度合并。

## 通关掉落

结算列表在 525 单位宽的区域中放四列 128 单位方格，列距 3，行距 6。长按装备和扫荡奖励调用同一个 SingleSlotEquipmentBinder.ShowPreview，保留已获得装备的实际套装计数。副本结算的遮挡、伤害退场与追加动作顺序由战斗演出层负责，奖励直接读取权威回执。

## 2026-12-19 通关状态排版

难度条采用绿色边框，通关图标、锁和说明分开排版。录像 13 分 16 秒的绿勾左上角在 2348 × 1320 画面中的坐标为 (1434,365)。选中描边仍由当前难度决定，通关判断保持独立。

## 2026-12-19 难度完成标记

每个难度的 `cleared` 由服务端按角色和关卡的历史胜利记录计算。可进入且已通关的行显示绿色勾和「完成」，未通关继续显示「可进行」。扫荡的连续胜利计数独立计算，后续失败不抹除首次通关。布局由 `DungeonUiAuthor` 生成，`DungeonThemeCapture` 的第一行使用已完成样例。

## 副本和配队资源收集

三个副本预制体、美术索引与文案注册在 `Dungeons`，共享配队资源在 `CommonFormation`。编辑器重新生成主页后由 `DungeonCollect` 恢复归属，配队图集保持原有打包方式。新资源应同时通过归属测试和实际构建映射检查。

失败时 `DungeonRewardBinder` 复用战场已有暗层，返还提示和操作按钮显示在暗层上方。独立打开收据、没有战场负责压暗时才开启结果页自己的暗层。

## 备战与结果

装备副本开战时，若服务端返回 `equipment_inventory_full`，备战页保留当前编队，以关卡名称为标题，复用扫荡的单按钮提示框说明背包容量不足。关闭后可以重新开战。重新挑战或下一关遇到同一错误时回到对应备战页并显示提示。空位需求由服务端按本场实际掉落的 2 或 3 件检查。

战斗目录与备战页保留顶栏操作。收起详情与显示编队使用 0.16 秒交叉淡入，切换按钮随状态到位，避开排序和搜索。登场敌人和首领攻略的敌方头像单击查看静态资料，按下、抬起、等待详情期间保持亮度。详情只展示当前怪物配置的技能和免疫效果。

末波结束从 CLEAR 过渡到奖励页。失败时保留 FAILED 循环并读取战斗收据的体力返还，结果按钮仍可查看统计。战斗结算与奖励到账由服务端处理。

副本目录与难度之间的用户点击通过 `CategoryTransition` 在全黑时换页。恢复选择、切换右侧副本类型和刷新数据直接更新当前页。难度与备战之间仍采用预加载的快速过渡。

备战页的头顶信息由通用编队的 `FormationLayout` 按四个站位分别定位。等级徽章压住单层血条的左端，血条按原框的 62 × 16 比例显示，绿色区域占 56 × 6。复核时给 `DungeonUiCapture.Run` 传入 `-dungeon-heads-only -dungeon-capture-root <目录>`，可检查四种分辨率下的首帧。

副本的结算、扫荡资格和编队由本模块处理，不提供战斗记录入口。备战选人区使用通用编队的备战布局。折叠按钮单独占位，搜索与排序的子控件由 `FormationLayout` 一次排好。

扫荡响应丢失时，回到该关确认原请求，找回收据后重新读取当前余额。正常战败按入场费用向下取整返还一半体力，主动退出或平局不返还。怪物等级读取关卡模板，难度一普通怪 20 级、首领 30 级。

准备页右下角的扫荡入口复用黑色通用按钮和 `IconMenuQuick` 闪电图标。未达条件时图标暗化，仍可点开说明。提示与次数选择共用 `SourceConfirmation` 渐变横幅，横向贴屏，独立于编队区域的缩放。选择次数和领取展示分别使用 `QuantitySelect` 和 `RewardNotice`。账号达到 10 级且该关卡曾连续通关两次后开放。实际资格看目录下发的 `sweepRank` 和本关 `sweepUnlocked`，后续败北清空连胜计数仍保留资格。可选次数上限取 `sweepLimit` 与当前体力可支付次数中的较小值。修改准备页时保留 `BuildSweep`，已有旧版预制可单独运行 `AstralOath.Editor.DungeonUiAuthor.AddSweep` 补齐按钮与数量弹窗。

副本难度与配队双向切换使用黑场，准备页复用 `FormationPresenter` 的页内待机模型。选队仍等待服务端确认，切回最近已完整显示的队伍时复用角色和渲染纹理。长按奖励时应在弹板出现后继续验证原物品格的射线命中，覆盖装备、材料和退出页面。整理模式保持普通点选。

结算页根据服务端发奖实例区分装备和普通道具。副本奖励格里，单件装备只显示等级和套装图标，数量大于 1 时仍标数量。普通道具即使只有 1 个也标数量。奖励总数独立计算。装备长按展示通用单件装备详情，松手或移出即隐藏。金币、材料仍用通用物品弹板显示实际持有量。

备战敌情通过`monster/ui`读取原怪物UI投影，仅持有原头像、技能图标与文字；动态详情及战斗仍按需读取完整`monster/art`。两个索引和`common/item-tooltip`须由`DungeonCollect.Synchronize()`唯一登记在Foundation的HomeArena，并由必需地址表与真实构建图检查覆盖。物理资产存在或Editor夹具可读取不代表发行地址可用；漏包修正须检查最终清单及实际客户端备战入口。

客户端副本目录、备战和只读结算展示。模块只依赖 Core、Common 和 UI，不静态引用 Home、Arena 或 BattleScene。角色、图片、公共搜索筛选、账号栏和战斗统计由组合层通过 `DungeonUiServices` 注入。

备战直接嵌套Common的 `TeamFormation.prefab`，使用与竞技场相同的 `TeamFormationBinder`，不另造阵位、名单或队伍侧栏。`CreateFormationRendering`、`BindFormationFilter`、`BindFormationPortrait` 由组合层注入原模型／地板特效、筛选及卡图服务；Common和本模块均不静态引用Arena实现。右侧敌情和奖励仍由本模块管理。标题绑定 `dungeon.prepareTitle`，关卡名称独立显示；准备页只表现本项目实际的开场满血，不伪造跨场伤势。

副本嵌套实例的准备血条使用同源`game_hud_bar_norm_n`单槽框，保原GUID、62×16及1.44×.9有效尺寸，不把双槽资源底板带入准备。此为页面皮肤覆盖，不更换共同预制或修改竞技场默认；个人资源由战斗当前行动角色的独立区域展示。

`DungeonMenu`、`DungeonReady`、`DungeonReward` 是普通 `UIBaseView`，业务分别由同名 Binder 管理。预制只通过 `BindingMap` 连接业务。使用 `UIViewRegistry` 注册这三个类型，资源地址为 `dungeons/menu`、`dungeons/ready`、`dungeons/reward`；图像索引为 `dungeons/art`，`Configs/Labels.json` 的 `rows[{key,text}]` 由组合层以 `dungeons/text` 读取并合入语言服务。

目录将七个服务端 type 分为五组。装备和强化石各有两个子类；难度、账号等级门槛、战斗及装备可用状态完全采用服务端快照。备战保存四个位置及空位，同一英雄模板不能重复；同模板副本按原编队行为替换／移动。失败写入保留供重试，开战须等待写入成功，选择队伍失败不切换当前显示。队伍数量和名称来自服务端，不在界面固定为五个。

`DungeonPageDto.revision` 对应服务器的无符号数字版本。目录 `OpenAsync(scope, selected)` 可在重新读取准入状态后恢复返回前的类别与难度。角色 `elementId` 明确选择通用等级徽章的属性底图，模型头顶复用 `HeroLevelBadge` 与职业图；四位置只改变显示布局，服务器的槽位顺序不变。`DungeonItemDto.itemLevel/setIcon` 由组合层从真实装备收据填写，普通材料保持数量格样式，不从模板字符串推算等级或套装。

`ReadHeroes`、`ReadEnemies`、`ShowModel`、`ShowMvp`、`BindAvatar` 与 `MountRosterTools` 的资源和订阅归传入的 `BindingScope` 所有。英雄目录先读权威库存与属性元数据，公共名册按可见项加载，铭刻弹板仅通过`BindAvatar`读取选中成员头像；不预读全库存头像。网络委托接受取消令牌；页面请求最长十五秒，通用加载提示延迟350毫秒。关闭页面取消请求并释放模型、列表、事件和图像引用。`Start` 只转交当前阵容；客户端不结算战斗、不发放奖励、不调用领取接口。

结算仅显示组合层提供的 `DungeonRewardDto`，未知英雄经验不显示虚构数值。`InspectItem` 组合现有物品提示，`ShowStatistics` 组合战场的己方统计。`DungeonReward` 中隐藏的 `terminal` 子 `BindingMap` 供战场复制到结束动作层，键为 `leave/lobby/repeat/next`、对应 `Label` 及 `repeatCost/nextCost`；这些动作由战场协调者绑定，结算确认前不显示。

唯一资源作者是 `DungeonUiAuthor.Generate`，菜单 `Tools/副本/生成副本界面`。外部来源根遵循 `Config/SourceOrigins.json` 中的环境变量；只读取 `SourceManifest.json` 显式声明的PNG并校验SHA，不读取整包。精选材料品质及图标身份也记录于该清单，金币没有推断材料品质。作者写本模块三预制、图像索引、独占Cards目录与V2图集，并同步清单声明的Common Formation图像／控件、对应V2图集及源字体／叠图用途材质；不覆盖公共字体缓存，不重建旧控件、场景或资源收集器。公共账号栏、返回按钮、英雄名册卡、头像、等级徽章、物品卡及按钮保留嵌套预制GUID。

五个目录类别是项目自己的映射，选用原竖卡图像作为插图，不代表原作存在同名类别。目录与备战背景分别使用显式来源索引；怪物模型、肖像、技能和状态资料来自独立的 `MonsterArtIndex`，战斗数值、技能选择、关卡和波次由服务端配置。小图图集仅收所属用途文件夹，整幅背景、骨骼图集、角色卡图和怪物头像维持各自资源归属。原首领机制的实际实现与未完成项以同版本玩法验收为准。

## 结算与库存整理

结算作者在 `Editor/DungeonUiAuthor.Reward.cs`，沿原MVP页的蓝底／黑色斜纹、头像账号条、四人底条和右侧四列物品组织；按钮、物品格、头像、等级数字和短提示均嵌套现有公共预制或沿用同一字源。账号进度只在收据提供 `rankExpCurrent`／`rankExpRequired` 时显示，英雄上限来自 `maxLevel`。没有英雄经验、亲密度或加成的本项目收据不显示虚构数值或占位进度。

`OpenInventory`、可选的`CanSellReward`／`SellRewards`、`Notify` 由组合层注入。整理模式只改变显示和选择，不发放或删除物品；选项必须有真实库存实例并通过当前库存政策。独立Binder回归使用注入的出售回调验证取消与成功后的显示，生产环境尚无装备出售事务／报价接口，不能把该回归当作已实现出售。用户要求本轮先完成战斗流程，原版售价核清后再接出售。材料与货币默认不可售，使用现GameToast单次反馈。普通／出售动作区用CanvasGroup互斥，取消整理后保留原按钮绑定和滚动位置。

备战、首领攻略与结果页奖励使用同一`EquipmentItemCard`嵌套GUID及原中性方形底图，金币不虚构品质。普通详情由`DungeonItemHold`统一长按触发，松手、离开或关页取消独立作用域；组合层从权威背包读真实持有量，奖励数量不代替余额。装备保持专用属性详情并同样按长按生命周期释放。服务端装备收据携带本次入库的明确实例GUID，客户端不按模板猜所有权；旧测试收据没有该字段时不伪造实例，需同源新战斗验收。

统计继续调用既有 `BattlePartyStats` 的三类指标和同一源列预制。独立 `DungeonRewardCapture` 使用真实界面、原骨骼与该统计组件，夹具收据和贡献值须在产物中明确声明，不能替代真实HTTP开战／云记录／出售和战场返回验收。音效与连续动画以实际视听记录为准。

## 备战敌情和辅助说明

备战右栏按任务、横排敌人、固定奖励与首领攻略组织。敌人点击由 `InspectEnemy` 组合现有 `HeroInformation`，RootComposition的 `StartupNavigation.DungeonEnemy` 从实际 `MonsterArtIndex` 读取原职业、星座、简介、技能、免疫与模型，不登记成库存英雄。队伍与技能显示沿用当前关卡检查快照的身份；同一怪物模板的重复敌人仅在敌情目录中合并，战场单位和波次不合并。

首领使用检查接口的 `rank=Boss`，攻略内容显示该怪物实际技能和免疫资料；没有源或实现的神兽、支援和祝福入口保留原位置并禁用。攻略和献身位置图使用公共 `InfoModal`，其开关由页面自己的 `WindowCoordinator` 与独立作用域管理。献身效果只显示组合层提供的真实 `formationEffect`，未提供时明确显示信息不可用，不假称拥有或没有某项效果。

PvE实例使用 `FormationLayout.ConfigurePve` 覆盖四位置和按钮范围，仍是竞技场同一预制、同一选择Binder；服务器槽位保持右前／下／上／左后。制作依据为用户2026-12-10录像09:45–10:15完整帧；生成、实际交互和多视口截图的通过状态以对应交付记录为准，源码实现本身不等于视觉验收通过。

备战实例由页面所属的`ReadyFormationFit`在共同Binder捕捉seat原点前应用静态父矩形，不修改Common预制或动画seat偏移。四阵位的源坐标及尺寸由`DungeonUiAuthor.BuildArt`写入`DungeonUiArt.readyFloorCenters/readyFloorSize`；`readyFloorYOffset`、队列宽与顶边是同分辨率原片校准，区别于原包常量。换位、切队、保存、名册与滚动继续由共同Binder持有；窗口释放时解绑布局回调。

## 共用队伍写入合同

`SaveSquad(DungeonSquadDto, CancellationToken)` 保存同一条 `number/name/heroInstanceIds`，`AddSquad(CancellationToken)` 返回完整权威列表；新增号码由组合层沿竞技场的pending-number方式提交，失败重试不能改为下一号码。备战启用原共用改名笔、改名弹窗及同一加队动作；未接受的写入不能触发开战。`DungeonHeroDto.classId/activeSets/filterEffects` 透传实际角色与装备资料，避免只复用筛选外形而丢掉真实筛选条件。

`maximumSquads` 来自权威列表；0表示该消费者没有给出上限策略，保留竞技场既有行为。正值约束新增而不删除或隐藏已有队伍。对应按钮状态及异步动作结束后的可用性由通用Binder维护，不能仅在HTTP拒绝后才提醒，不能在客户端写死20。

PvE准备页保留本项目的真实“添加队伍”操作，与参考录像的“管理队伍”入口存在功能差异；不以更换文案冒充管理流程。顶部原加成与祝福图标、神兽及辅助说明按原素材显示，未接入相应玩法时保持禁用且不填入虚构加成数量。页面独有标题、地板皮肤和分隔装饰用同源实例覆盖，不能以修改公共源默认值影响竞技场。

开战价格显示当前消耗／权威持有体力。原横、竖装饰线分别复用Common的Bar1／Bar4，以原九宫格保留端头和菱形尺寸，只伸展中间线段；不得把整张装饰图简单拉长。左轨遮底和蓝色站位圈的色值归PvE实例，不覆盖竞技场默认外观。

准备页的左轨沿原 `formation.csb` 祖先 `_bg.visible=false` 关闭本实例的 `SquadListBackdrop`，保留竞技场默认状态。不能对蓝底施加反色来凑截图；动态队签自身背景需要按实际源及父级合成继续核对。队伍区底栏横线使用原 Bar2，源色与透明度由实例表达。

奖励 MVP 立绘使用角色原骨骼和同一渲染服务，显示范围按录像稳定帧裁切，不为了完整露出脚而缩小角色。名字定位沿原 `result_base` 节点，使用其实际字号50、缩放1.04与1像素白描边，经共用 `SourceTextAuthor` 转换为78设计字号并复用统计标题的同参数材质；不使用另一字体或额外Bold冒充原描边。四人战斗统计复用原结果页，以实例布局占满同一统计面板；八人竞技场结果预制默认间距不变。

奖励页左右黑色斜纹保持原 PNG、透明度与尺寸，复用 `SourceOverlay` 公共材质处理原 sRGB 叠图在 Linear 项目中的合成边界。该 shader 保留其既有背景无关近似，不改源图或施加经验 RGB 补偿；实际暗区误差仍以原帧同区域复拍核对。

难度页背景由 `DungeonUiArt.stageBackdrops` 按七个 `typeId` 固定选择，和五种目录卡分别维护。同类型的所有难度及返回后重新打开使用同一主题，不在读取时随机。`categoryArt` 是同页全幅背层Image，复用 `AspectRatioFitter.EnvelopeParent`，Binder按实际Sprite宽高比同步；目录返回或scope关闭清空该选图，目录仍使用通用背景与原分类卡。战场主题由同一正式Presentation映射生成，不能把纵向分类卡放大成场景。

难度页顶部 `stageTopShade` 使用既有 `GrowSWhite`，直接锚到页面根视口顶边并横向伸展。左标题使用原 `dungeon.csb` 的局部 `Grow` 椭圆、透明度178；不能把另处含不透明平台的横向渐隐铺满整个左栏。难度按钮保留原正常／按压图及节点透明度178。原合成沿用 `SourceOverlay`，返回类别目录或释放scope时和所选背景一起隐藏，不残留遮底。原CSB没有定义绿色按钮着色，不能为了接近截图而臆造源色值。

中间难度栏与右侧分类栏沿原 `dungeon.csb` 的相邻渐变层组合：中栏黑色与原绿色204透明度、右栏两层黑色、贯穿两栏的共同右侧暗罩及原细竖线。两栏在页头下方贴右伸展，不使用分离圆角弹板。右侧复用 `dungeon_period_bar.csb` 对应的233×200横向周常卡，卡片根按原240×204转换为360×306设计尺寸，源图自带人物取景、圆角与属性图标；不再把290×522竖图裁成短条，也不增加卡内遮罩。列表视口随页面高度伸展，标题装饰复用原Bar1的支点、180度旋转及偏移。

首次打开已选类型及从目录进入类别时，Binder只将视口外的选中卡最小滚入可见范围。数据回包与右侧换卡不重设滚动位置。横卡、选中框和共同暗罩的来源及SHA集中在 `SourceManifest.json`，由同一作者校验导入；V2图集沿用用途独占的Cards文件夹，新增卡自动收集。

`CommonFormation`保留共用队伍预制及图集的原公开地址；`FormationCtrl`用`UiAtlasPackRule`和无扩展名的原路径固定bundle。自动`UiAtlasDependencies`验证该唯一显式owner后仅补同包成员，不再重复收集图集。`DungeonCollect.Synchronize`幂等创建／校正此条，保留`common/formation-controls`稳定地址；错误或重复owner明确拒绝。

备战页名册在数据可用后启用并绑定，确保每次点击后均可切回敌情。展开时 `DungeonReadyBinder` 将收起入口放在排序控件左侧，`ReadyFormationFit` 为筛选、搜索和底部开战区划出独立空间。开战按钮按可用宽度调整体力数字字号，显示完整的消耗量和当前余额。

## 副本跑动与结算衔接

副本配队页显示后可预载当前关卡的敌人及所选队员，预载不请求扣体力或开战。结算的 DungeonRewardBinder 等待 MVP 立绘绑定完成后通知战斗层解除 CLEAR 遮层，异常退出也释放当次交接。奖励和战斗结果仍取服务端回执。

## 准备页底图

`DungeonReady` 的 `Backdrop` 保留共用 `BaseReady` 原图。共用材质 `ReferenceBackdrop` 单独校准该图的暗部，角色、文字和按钮保持原显示。左侧队伍栏通过 `TeamFormation` 的嵌套覆盖复用原 `TeamShade`，不影响竞技场实例。来源与导入入口见 `SourceManifest.json` 和 `DungeonUiAuthor.InstallReadyLight`。

### 开战和切队

上阵、切队与站位交接交给通用配队和竞技场的同一套模型显示逻辑。准备页确认挑战用 DungeonStart 音效。战斗过场、召唤预热与怪物回合信息由 BattleScene 负责，服务端按开局冻结的怪物模板计算。
