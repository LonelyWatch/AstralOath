# Common UI

`RewardNotice`/`RewardNoticeBinder` 位于HotUI，只接收调用者传入的显示文案、头像、物品数组、数值字符串与可选原SFX；不引用Mail/FoundationDemo，不领取或发放奖励。它复用原 `friend_calculate` 的alpha横板、共用HeroAvatar星级/等级、UGUI物品模板和 `UIPanelBase` 淡变；181.4秒小物品pop仍用ItemTooltip。`ScopedUiAudio.For(scope)` 共用OneShots并将父token取消切回Unity上下文淡退，范围未显式Dispose也不会留下尾音。原21.520帧、源cap、工具和当前待Unity/Player验收边界见 [工具来源](../../../Tools/Attendance/README.md)；不把原片+11展示成项目已实现友情点结算。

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

战斗技能图标可保持按住时的原亮度。共用角色滑条在玩家输入或惯性带动卡片跨过焦点时播放原版短音，初始化、筛选和代码定位保持安静。[原声匹配及回归](../../../Docs/Development/RosterScrollAudio.md)

GameButton 的按压覆盖整颗按钮的子图和 TMP 文本。控件已有按下态贴图时，底图使用原图自身的明暗；没有该贴图时，底图随文字、价格和图标同时变暗。这个通用控件位于 AOT 程序集，Windows 旧母包无法通过业务热更替换其实现。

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
- `GameLongPress` 统一 EventSystem 鼠标左键和触屏，使用非缩放时钟，默认 0.45 秒。移出、拖离、禁用及失去焦点取消。已消费的长按不会触发 `GameButton` 的点击，短按及键盘提交沿用原生 Button。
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

- `GameToast.prefab` 在安全区下方显示已有本地化提示。使用 `GameToast.ForInstance` 绑定嵌套预制体，并让 `GameToastBinder.Show(message, owner)` 持有页面或浮层的 `BindingScope`，最新消息替换前一条并在 2 秒后关闭。底板不拦截点击，音效由触发控件决定。蓝色装饰使用原版 `img/_cm_popnoti_bg.png`，SHA-256 为 `c777f0234957bd5107edacb105cc3f6c93796d099802c9ad50c63dd08c39b897`。

## 通用触点和键盘反馈

根 Canvas 配置 `GameUiFeedback`。普通点击、确认和关闭弹窗用 `UiConfirm.wav`（`event:/ui/btn_normal`），返回和取消用 `UiCancel.wav`（`event:/ui/msgbox/btn_cancel`），受限操作用 `UiBlocked.wav`（`event:/ui/popup/down_neg`）。可见但不可点击的控件按需启用 `GameButton.BlockedFeedback`。需要等输入校验再决定是否播放反馈的按钮可设为 `Sound.Silent`，由 Binder 在得到校验结果后调用 `GameUiFeedback.Play` 播放对应音色。返回图标按返回语义，点击弹窗外的关闭区按关闭语义。各反馈在 Canvas 级音频源播放，关闭窗口时声音正常播完。资源来源见 `Res/Textures/UiFeedbackSource.json`。

聊天输入底栏可使用 `OnScreenKeyboardInset` 获取原生键盘边距。组件只移动拥有焦点的输入容器，收键盘后还原。Android 11 及以上读 IME Inset，Android 10 从窗口可见区域估算。

`ui_touch_def` 主体采用原版 Spine 2.1 网格和淡出曲线，按录屏收细外圈。外围粒子采用原版贴图、两组发射参数、色带与叠加混合，环淡出后仍短暂可见。32 帧共用一个图集和一组固定池容量，每次点击有不同粒子方向，拖动取消且图元不参与射线。`GameButton` 的 Sprite Swap 使用预制的正常／按下纹理，附属箭头等图片可共用同一按压状态。`DesktopDisplayMode` 管理 Windows F11、无边框全屏和可缩放窗口，窗口尺寸在本次运行内恢复。

玩家名细阴影共用 `Res/Materials/Resources/PlayerNameShadow.mat`，与 EpicSeven TMP 字体及同一图集配套。它使用细黑底阴影，不对全局字体实例改写；新增使用场景应为对应 GameText 指定该字体与材质。

HeaderBackButton 与 TopBarToken 供顶部导航复用。全屏子页由 UIPageLayers 独占显示；透明确认窗可以压在任一页之上，BindBack 跟随窗口的 BindingScope。GameButton 的可选 pressedContent 与按下图同步移动并在释放时复位。

### R47热更接入说明

FeatureNotice预制新增既有CanvasGroup，普通FoundationDemo Binder负责0.18/0.16秒淡入淡出和取消释放。大面板的背景/空白阻挡控件按语义在各热更View/Binder运行时设GameButton.KeepBrightnessOnPress=true；不能只关Selectable.transition，因为GameButton仍递归压暗子图形。真实小按钮维持原反馈，Common控件源码和AOT边界不变。本轮用户免回归，无新连续视听验收。
技能详情共用 InfoPanel.prefab，右侧每个状态或机制各实例化 SkillEffectPanel.prefab。战斗、英雄与资料页通过长按共享该布局、图标和状态色。强化等级与每档效果独立排版，长说明可换行；当前项目所有强化档均点亮。CommonUiPrefabs.GenerateSkillPanels 生成两个预制；当前生命周期与竖向跟随由热更 `InspectionPanel` 适配，Common AOT 的数字合同变化另须随新母包分发。
### 三处英雄目录的公共卡条

竞技场编队、英雄页与模拟战选人以嵌套预制引用 `Assets/Game/Common/Res/Prefab/HeroRosterCard.prefab`。斜边遮罩、宽头像、焦点底板、职业、元素、星级和数字位置共用一份布局。卡面常量美术位于 `Common/Res/Textures/HeroRoster`；运行时角色资源和不同页面的数值由所属模块绑定。卡面按原图宽度在遮罩里对齐。滑动、近大远小和松手吸附沿用 `FocusedRosterScroll`，页面选择仅影响自己的业务。

执行 `AstralOath.Editor.ArenaUiBuilder.GenerateSquadRosters` 可同时更新公共卡与引用它的三个预制。EditMode 的 `ThreeRostersUseOneNestedHeroRosterCard` 检查三个页面实际挂载的是同一个嵌套资源。

竞技场关卡列表和通关阵容的方形头像共用 `Res/Prefab/HeroAvatar.prefab`。头像包含脸、边框、可选职业和星级，以及嵌套的 `HeroLevelBadge.prefab`。布阵双方的头顶等级也使用同一个等级预制。等级用单个 GameText 显示两位数，1 级为 `01`；头像和布阵标记采用 `mob_icon.csb` 的 26×34 字形、55% 缩放与 7.7 源单位步距，底片相对框偏移 (-.99,+1)。徽章以 30×27 作者尺寸等比适配；战场 `hp_bar.csb` 的 53% / 8 步距由独立场景布局保留。执行 `ArenaUiBuilder.GenerateTowerShop()` 会依次生成等级、头像与竞技场预制。白字字体为 `Res/Fonts/WhiteDigits.asset`，源图身份 `itxt_num*_b` 由 SourceAssetKey 保留，元素和竞技场专用底片由所属页面提供。

飞翔灵药、觉醒灵药的候选列表与竞技场的关卡、通关阵容嵌套同一份 `HeroAvatar.prefab`（GUID `4555729892a9d08438d32554f911def3`）。`HeroAvatarBinder.ShowStars` 按本次实际星数取首尾星的边界，将它们的中点对齐头像中心。换人和换星级会重新计算位置。英雄名单和模拟战右栏使用宽型 `HeroRosterCard`；这类星级跟随元素与战力数字排列。

### 弹板与长按提示

热更程序集 `AstralOath.Client.UI` 中的 `UIPanelBase` 统一管理独立 View 与预制内部弹层的 CanvasGroup。按住整板时保留原色，普通按钮保留局部反馈。开窗期间复用父页的 `Panels`，同一节点的连续开关从当前 alpha 反向。`InspectionPanel` 继续使用原 `InfoPanel`、`SkillEffectPanel` 和 AOT 卡片排版，在热更层管理靠近图标的长按、松手退出与窗口取消。接入和作用域示例见[UI 通用规范](../../../Docs/Development/UiBinder.md#弹板的生命周期与按压)。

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

## 国际服缺失英雄首批十人接入

SourceKeys追加本批新资源的原身份映射，供Pascal物理文件名还原技能、图标与纹理源名。SourceKeys属于Resources内置数据，分发前须核查母包边界，Editor通过不表示已分发。见[接入记录](../../../Docs/Delivery/HeroReleaseBatch1.md)。
