# Home

## 版本公告

[公告配置](Configs/EntryTheme.json)的 `noticeBody` 按版本倒序记录。0.4.3 的 R89 公告列出战斗表现、回放回退、装备整理和养成界面的调整，提示在对局结束后重启。沿用规则 47，具体边界见[在线更新范围](../../../../Docs/Development/HotUpdate.md#r88-到-r89-的在线更新范围)。R88 公告包括客户端覆盖安装及旧包导入、普通竞技场 200 关、强化石与金币副本、战斗和英雄界面调整，保留 R83 至 R87 的历史记录。启动层读取已经激活的版本号并在首次进入时显示，正文独立滚动。详见[本次验收](../../../../Docs/Delivery/Tower200.md)。

## 知识罐

神器强化材料和签到奖励中的 `bottle` 统一使用 `KnowledgeBottle`。两个入口与商店购买结果、邮件附件共用[公共图框](../../Common/README.md#共享物品图)，已有物品键和持有数量不变。

## 邮件定制装备

服务端发放的 `mail_` 模板按实例读取 `displayName`、`displayDescription` 和 `displayIcon`。名称与说明可各自留空，未指定的字段沿用当前等级、套装及部位的本地文案。图片只在 [装备图册](Res/Textures/Inventory/Equipment/GearCards.gearart) 登记的同部位图片中匹配，空值、缺图或部位不符均走原掉落映射。普通装备、训练装备和赛季装备继续按原模板显示。

背包和单件装备详情对长名称启用换行和自适应字号。超出原说明区的定制介绍可在该区域上下滚动，切换装备时复位。重铸前后对比沿用原有的精简信息，不显示介绍。长文回归使用 `BagToolsTests.MailGearLongDescriptionScrollsWithoutChangingTheNextPreview` 检查 40 字名称和 240 字说明。

背包、穿戴详情、强化和重铸使用同一套图文查询。重铸的确认预览保留自定义信息，实际成品由服务端回执刷新。回归入口为 `GearCardArtTests.MailGearUsesOnlyRegisteredSlotArtAndKeepsItAfterReforge`、`BagToolsTests.SelectedGearAndSharedPreviewUseConfiguredNameAndDescription` 和 `ReforgeTests.MailGearReforgePreviewPreservesPresentation`。

## 觉醒技能与刻印阵型

英雄详情长按、英雄信息卡和强化页按当前实例的觉醒次数调用 `Skill.DetailsAt`。第三次觉醒前取原始说明、基础冷却和关联效果，三觉起改用觉醒档。未发生变化的技能共用一份数据。当前实例收到培养回执后优先使用回执中的觉醒次数。

开放型刻印使用英雄阵型，自身刻印使用自身阵型。详情和训练页在原阵型图右下叠放等级图，预览及升级结果沿用各自布局。未激活时保留原图的透明边缘，并根据渲染色彩空间换算透明度。切换页按 104 × 85 与 104 × 106 两种图形比例展示。

`SingleSlotEquipmentBinder.ShowPreview` 只在独立的只读副本上恢复装备详情的透明度与按钮交互。换装面板淡出后，背包缓存保持关闭。扫荡、普通结算、背包、重铸和商店的预览是否接收点击仍由各自的外层控制。

装备详情右上角的锁定按钮沿用背包原图，闭锁为白底黑锁，开锁为深色底白锁。缓存视图重新绑定时从分享按钮读取深色底板，排版时保留当前锁图颜色。回归见 [装备详情与背包锁标测试](../../Tests/PlayMode/EquipmentUiFollowupPresentationTests.cs)。

装备背包按服务端返回的已用数量和容量显示计数。装备管理页按等级排序时，同级优先列出装备分数高的装备。选择分数为主排序时，同分优先列出高等级装备。两项都相同时依次按强化等级降序、实例编号升序排列。

英雄背包与传送列表的数值主排序相同时，按[通用英雄名册规则](../../Common/README.md#英雄名册排序)比较名称。同名同值的英雄保留原有获得顺序。

战斗与战报回放共用 `ArtifactArtCatalog.BattleCue`。输入为触发事件中的神器标识，返回名称和战斗徽记。图鉴由当前登录会话持有，战斗场景不重复加载卡面。

## 英雄条刻印

`HeroInventoryBinder` 按 `HeroInventoryItem.locked` 绑定 `HomeHeroArt.rosterLock`。保护操作成功后立即刷新名册，右侧列表、展开网格、英雄传送与刻印素材共用一枚闭锁标记。锁定只影响保护状态，仍可查看和上阵。详情页的开关与装备、神器各自的锁标分开处理。

英雄、传送与刻印材料使用同一套名册卡。由 `HomeHeroArt.ImprintIcon` 根据原生星级和当前实例的刻印次数查找项目中的七张档位图。三星从 D 开始，四星从 C 开始，五星从 B 开始，均止于 SSS。升星不改变起点，未刻印时留空。图集引用由 `BindImprintArt` 维护。

## 刻印记忆

英雄成长页可选择同组英雄或适用材料，预览属性档位、金币与返还。服务端保存档位、解锁状态和当前模式，使用潜能开发碎片解锁后可免费切换。名册、实例信息、装备预览及战斗按实例读取。每份同组英雄暂按目标原生三星 600、四星 900、五星 1200 金币报价，刻印材料按配置报价。录屏未覆盖的三星和四星价格待验收。未知的石板图标取自该录屏 86 秒处，使用单独的精灵资源。伊利欧斯之力和世界碎片暂用已有的培养图标。

养成页、装备页和刻印材料页共用效果弹板。左右两列分别显示开放型和自身刻印，共用一个滚动区。当前生效的一列同时显示选中标记与档位高亮。解锁入口、材料卡与按钮共用 `RookieRewardArt` 的潜能开发碎片图标。首次解锁会显示碎片的持有量和本次消耗，长按图标可查看材料说明。英雄页和配队页通过 `HeroInventoryBinder.BuildUnlockQuestion` 组合通用确认弹板、材料框和圆角价格按钮。每个窗口只初始化一次独立弹板，打开时刷新库存和绑定操作，关闭时解绑，避免改动转送或升级的确认内容。

名册和养成资料均按英雄实例编号及模板编号匹配。切换后以服务端回执为准，刷新当前刻印标记、实际属性、战斗力和升级页锁标记。切回开放型时撤销自身刻印加成，保留效果列表滚动位置。升级页仅在零档显示锁。刻印提交与转职共用名册写入保护，防止先发出的旧请求覆盖已确认的变更。

刻印页从背包未填充的 `RosterScroll` 复制滚动模板，复用 `HeroRosterCard` 和 `FocusedRosterScroll`。两处名册的行实例和滚动位置相互独立。可消耗的同组英雄优先，组内由 `RosterFilterControls.HeroNameComparer` 按名称升序排列。滑动仅改变焦点。选中后移出候选区，撤回按原顺序补回，分栏切换清空预选，保留滚动位置。右上角统计候选数及背包容量。锁定、已培养等同组实例显示为暗色，只有 `imprintSources` 中的实例可以消耗。分组来自 `HomeHeroArt.Hero.imprintFamily`，由编辑器从战斗目录的稳定名称键生成，与服务端 `InventoryStore.ImprintFamily` 保持一致。缺少分组的旧索引仅补同模板的受保护实例。

英雄模式取培养页的 `TrainingShade`（`Hud/Grow`），材料模式取技能页的 `SkillGradient`（`SkillPanelGradient`），沿用预制体的混合材质。材料栏独立滚动。名册视口只裁剪图像，空白区域的触控范围小于显示范围，避开中间的撤回按钮。刻印卡片换用黄色底图 `imprintPlate` 和带明暗变化的 `imprintTag`，保留通用卡片的焦点放大、遮挡层级与吸附。空槽使用 `imprintSocket`，石板入槽后先点亮再收束。等级数字沿用培养页的字体和材质，星级紧随实测的英雄名宽度排列。退出时恢复星空背景和左侧遮罩的原色。升级动画使用培养法阵的开场段接待机，石板独立点亮圆环，不触发升星五角星。

选择或撤回同组英雄时，按所选实例的返还字段汇总各等级精灵之花，预览区显示图标与数量，确认前可核对消耗与返还。使用石板时隐藏英雄返还区。确认成功后，材料位置亮起光球并飞向角色，法阵亮起，随后显示角色闪白和结果对照。扣费、升档和返还由服务端处理，动画只展示结果。关闭窗口时终止演出并释放资源。

12 月 28 日录屏的效果弹板参考时点为 5 秒、31 秒及 48.5 秒，解锁确认参考 44.5 秒。英雄入槽和撤回分别使用 `SlotIn` 和 `SlotOut`。以录屏 124.10 秒附近的确认声为起点，约 0.31 秒后播放升光提示，约 2.4 秒后进入结果页并播放完成声。升光提示取自该录屏 124.405 至 126.499 秒，单声道 44.1 kHz，首尾短淡入淡出。回归用例位于 `HeroInventoryOnlineTests.MemoryPage.cs`，覆盖首次解锁、取消、免费切换、旧名册更新及升级页锁标记。

签到日历把送货员台词交给语音分组，把领取效果交给界面分组。两者均由日历本次打开的作用域管理。

重铸列表的选中格使用金框、压暗层和小勾。完成后复用两份 `SingleSlotEquipment` 只读弹板，对比模式省去装备简介，保留实际套装数、锁定状态与强化次数。原件来自扣款前的快照，新件取自服务端回执。锻打结束或跳过锻打时，保持遮罩可点，标题、分隔线、箭头和两张卡在 0.2 秒内同步淡入，随后点亮右侧背光。关闭时停止更新透明度，表现逻辑不提交交易。

满强化的 85 级装备在背包、单件和管理页共用重铸入口。`ReforgeBinder` 只读服务端报价，筛选部位和预览主副属性。确认后等待背包回执，再播放锻造效果和结果。锁定及佩戴状态保持不变。

大厅头像框按金圈可见内径校准，生成侧修改 ArenaUiBuilder.Layout。英雄信息的动态立绘在固定高度下横向铺满面板，按实际画布比例投影，保留面部和技能区原有位置。

英雄、装备、神器与养成界面的普通异步读取取消底部等待提示，沿用操作互斥、页面取消和真实失败反馈。

## 神器图册

[神器图册](Configs/ArtifactArtCatalog.asset) 沿用地址 `home/artifact-art`，按 [ArtifactCatalog.json](Configs/ArtifactCatalog.json) 的模板顺序绑定三组精灵。横向缩略图在 `Thumbnails`，竖版详情卡在 `Full`，战斗图标在 `Combat`。背包、详情和召唤共用 [ArtifactArtCatalog.Find](Scripts/ArtifactArtCatalog.cs)，以原始模板编号查找。加载时核对每个精灵的来源键与模板编号一致。

添加模板后先生成配表，再按[神器素材导入说明](../../../../Tools/Arena/README.md#神器图册)同步图片和背景文案。单独运行 Unity 的 `AstralOath.Editor.ArtifactArtAuthor.Generate` 即可刷新图册，无需重建召唤预制。

## 背包英雄选择与召唤券

展示资源 [SummonPresentation](Scripts/SummonPresentation.cs) 的 groupConfirm 引用通用绿色确认按钮，供组合池改选和提交使用。背包自选的二次确认仍使用 SourceConfirmation。

背包分类直接切换。普通英雄、神器、月光自选统一使用召唤选择页，服务端名单包含尚未持有的候选。选择页通过 SummonPresentation 绑定项目内的通用技能预制、选中框和刻印。组合召唤另用配对空槽、限定标记、背景及按英雄显示的远征推荐图标，整批头像按面板生命周期持有。普通召唤券与自选奖励使用通用召唤揭晓，发放以服务端回执为准。梅露铃数量和领取光效分别由数量材质与领取材质控制，预制重建路径同步保留调整。

飞翔的灵药与觉醒的灵药通过 `OpenPotionChoice` 打开英雄自选箱的通用面板。前者只列出未达到目标星级的持有英雄，后者只允许选择满 60 级、六星且尚未完成六次觉醒的英雄。同模板的多名英雄按实例分别展示。背包记录使用前的成长状态，确认后以英雄实例编号提交一个道具，按成长回执更新余额并播放升星或觉醒结果。临时失败重试沿用请求编号。英雄养成页已有目标时仍可直接用药。

## 背包切页和套装标识

背包神器页显示缓存时开始进场，异步回包只刷新清单，避免已稳定的列表再次移到左侧。英雄首次加载和材料、道具读取完成时会核对本次切页序号，切回同一标签也不能恢复旧动画。关闭窗口由页面作用域撤销动画。英雄详情左下角三行套装徽章统一按行距的 93% 排版，已激活和空槽共用间距。

## 召唤结果卡资源

[SummonPresentation](Scripts/SummonPresentation.cs) 同时持有结果卡使用的 `Orb02` 光斑、`SummonZodiacStar1` 星芒和 `SourceAdditive` 材质。生成器直接引用已有资源，不依赖角色模型实例。仅需更新光效引用时执行 `AstralOath.Editor.SummonPresentationBuilder.BindResultLights`。显示和释放逻辑见[召唤结果](../Summon/README.md#召唤结果)。

## 月光召唤的待机资源

[SummonPresentation](Scripts/SummonPresentation.cs) 从独立的 `moon_guides` 组按左右顺序提供两位引导员的图集与待机动作，并暴露召唤共用的透明合成着色器。资源由[召唤窗口](../Summon/README.md#月光召唤)持有，切换卡池不触发开书动画。

## 换装界面与通用装备详情

从英雄页直接进入「管理装备」，点击「套装」应显示可滚动的双列选单。它复用英雄筛选中的套装菜单，独立保存装备页条件。Unity 复制节点时会丢失上层布局驱动的尺寸，原本只剩一层能拦截点击的透明遮罩。首次打开时先让 `RosterPanelLayout` 计算布局，复制菜单及标题到滚动视口的矩形，滚动内容继续使用自身布局。选套装后只列出当前部位的匹配项，与主副属性取交集。顶部 All 只清除套装条件，点外部只关菜单。

管理页由 `LoadoutPanel` 在绑定时校准底图、光晕、选中装备列和七列候选区。透明度按各自图层的用途设置，避免对同一颜色重复做线性转换。进入管理页时沿用英雄页的账户栏，关闭时归还。夹攻率按常驻基础值及完整夹攻套装显示。

### 一键配戴、推荐与全部解除

- 英雄页「一键配戴」和管理页「推荐装备」共用 [GearAdvisor](Scripts/GearAdvisor.cs)。前者一次提交变更部位，后者保留手选部位并更新预览，确认后才提交。自动选择仅考虑当前穿戴和空闲装备。手动指定其他英雄的装备仍走原转移确认。没有提升时禁用推荐和一键配戴。
- 以英雄成长面板和神器固定加成为比较基准。按职业权衡输出、生存、速度与抗性，技能有减益时提高命中权重。按套装和六个部位组合候选，再逐部位复核其余五件带来的暴击、暴伤上限和拆套代价。用共享面板规则复算整套收益，同分优先保留原装备。免疫、穿透等只生效一次的效果不重复计分。战斗触发类套装的权重是本项目推荐估值，不参与战斗计算。
- 「全部解除」只解除当前英雄的普通装备，保留神器和锁定状态。两个快捷操作均等待服务端回执再刷新，期间禁用重复点击。版本冲突时重新读取库存，不自动覆盖另一台设备的变更。上线前需让[装备接口](../../../../Server/Host/Inventory/README.md)支持 `unequipAll`。

`EquipmentInfoStyle` 为同一窗口的换装、背包与穿戴详情共享文字阴影，退出时恢复原材质。交互式皮革弹板使用装备品质自身的底纹，保留只读商品和掉落预览的字号与主属性图标。核对颜色时使用带图形设备的 Unity 运行测试，`GearSetViewTests` 和 `SlotCompareTests` 在 2464 × 1200 读取实际画面色值。

背包与装备强化使用的 2 至 5 级材料底框由 Common 的 ItemCard 图集持有。界面作者使用 `ArenaUiBuilder.InventoryFramePath` 选图，原有背包 1 级底框和各项精灵 GUID 保持不变。

## 养成页面与穿戴确认

觉醒星空的渲染面延伸到账号栏后方，星座节点和点击区仍在标题栏下方。英雄锁定与收藏、代表英雄共用白底黑图的选中样式。锁定时使用带锁孔的黑色闭锁，未锁定时只显示灰色开锁。切换英雄或重新打开背包时，按当前实例状态刷新底板和图标。

装备强化的五个材料格由 `EnhanceMatLayout` 以表盘为中心布局。1920 × 1080 画布的格宽为 81，中心距为 93，超宽屏按高度限制总宽。背包和英雄的强化入口共用此布局。

跨英雄转移神器和单件装备时，使用背包内嵌的 `SourceConfirmation`。装备在首次需要时创建独立实例，保留原佩戴者、将卸下的装备和属性差值。神器和装备出售共用确认弹板和收益格，装备按金币、饰品粉末、装备粉末分组。管理页继续使用带战斗力对比的分支。预览和取消均不提交请求。

`HeroActionUiTests`、`EquipmentEnhancementPresentationTests`、`WornEquipmentTransferUsesTheCommonConfirmation` 与 `WornArtifactTransferUsesTheCommonConfirmation` 可离线检查这些行为。单部位转移冲突和重试另有联机用例。

## 背包整理和神器星级

在装备背包中点击「管理」和齿轮，在品质、强化等级右侧填写装备最低等级、最高等级和分数上限。每项可填 0 至 999 的整数，留空表示该项不限。收起条件面板，点击「自动选择」取所有条件的交集，含两端等级与分数上限。分数与装备详情使用同一个计算器。最低等级高于最高等级时会提示修正，自动选择不会选中任何装备。「清空数值」只清空三个输入框，保留品质和强化档。

普通装备格和整理中的装备格均可按住查看，松开、拖动或离开页面时收起。整理仅选择当前部位筛选内有报价、未保护且未穿戴的实例。自动选择默认勾选未强化的一般和高级装备，玩家可继续手动增减。重置清空勾选，取消确认保留勾选。单件沿用 `sell`，多件以一份版本快照和一个请求号提交 `sellBatch`。成功才回到浏览状态并显示收益提示，详见[交易约束](../../../../Server/Host/Inventory/README.md)。

双列神器背包用 `ArtifactCardLayout` 排列徽章和等级，`CenteredRarityStars` 以徽章为中心、按实际星数重排。窄屏同步缩放名称和等级，三列、强化材料和换装卡片沿用各自的间距。详见[背包对照](../../../../Docs/Delivery/EquipmentBag.md)。

## 通用装备预览

未持有装备的预览以菱形细线分隔评分和套装，描述区支持三行。保留已持有装备的锁、穿戴与强化区域。怪物卡的模型取景仅在副本敌人详情按待机网格适配。更多菜单的好友入口使用独立按下图，由 `Tools/Home/ImportFriendPress.py` 维护该单项资源。

`SingleSlotEquipmentBinder.ShowPreview` 在独立的只读装备信息实例中复用背包图册、主副属性、装备评分和套装说明。无实例编号的未持有模板按完整高度展示主属性图标，不显示穿戴进度、上锁或强化按钮。已入包物品保留套装件数和原有布局。

`Res/Attendance/RookieRewardArt.asset` 同时为成长背包和邮件补充物品图标。每日任务的 `token_friendpoint`、`token_hero1`、`token_clan`、`sp_daily_achieve_1` 由 `ArenaUiBuilder.UpdateDailyMailRewards` 注册，保留既有图标、品质底图和声音。物品名称、分类和数量仍取服务端返回值。

## 立绘切换、神器强化和普通装备锁

英雄列表按筛选后的实际顺序选择滑入方向。新立绘就绪后再交叉淡入，切换约 0.25 秒，快速连点只接收最后一次。背包、穿戴弹板与对比页共用锁定预览。点击后立即显示目标状态，同一件等待确认时不能重复点，其他装备可以继续浏览和排队锁定。按上一次已确认的库存版本串行提交，等待期间拦截出售等写入。明确拒绝时撤回预览，版本冲突或结果未知时回读确认，不自动重发。新版仅合并单件回执，旧服仍可返回完整快照。普通装备的锁定接口见[库存](../../../../Server/Host/Inventory/README.md)。

神器面板统一等级字距、锁定图标、售卖禁用色和按钮对齐。强化的放入、移除、开始和完成音效复用现有强化资源。材料槽先发亮并向中央汇聚，确认成功后再播放中心闪光和外圈余辉。演出不发奖。关闭页面释放光效，恢复角标。

## 2026-12-20 背包、技能与帮助

神器详情背景与面板同边界，列表和详情等级复用数字资源。文字按钮按实际可见宽度居中。背包和英雄星空底层使用 ReferenceBackdrop。角色技能说明显示专注力或斗志的获得及消耗，有条件变化时区分基础值和施放时点。

帮助保留源目录，显示前由 HelpCatalog.ForCurrentFeatures 过滤尚未开放的页及快捷入口。后续功能开放时在该筛选中恢复。

## 传送按钮文字

英雄传送的自动选择和确认按钮由 `AlignTransferCaptions` 统一校准。整页生成和 `InstallTransferShade` 使用相同的文字边距。按钮热区和点击动作由原组件维护。

英雄页收起名单时，`RosterPageLayout` 依据 `unit_detail.csb` 的 `RIGHT` 组定位右下角两个入口。以 720 高为基准，装备回退和传送的完整九宫格分别为 63×59、205×59，包含透明边；两个图标按源图一半尺寸绘制。参照 12 月 19 日第二段录屏 01:33 的右下区域。统一生成入口 `AuthorRosterPage` 也执行此布局。装备回退仍为暗色展示，未新增操作。

传送名单首次打开时定位首行。手动选入、从左侧槽位移除、自动选择及成功提交后只刷新剩余候选，`FocusedRosterScroll.LayoutCards` 将原偏移限制在有效范围，避免重置到第一行。返回英雄页继续恢复进入前的英雄。可在 PlayMode 运行 `HeroActionUiTests` 的 `RosterPortraitSlidesByVisibleOrderAndReleasesThePreviousFrame` 和 `TransferPreviewProtectsMarkedHeroesAndCancelsWithoutPosting`，设置 `ASTRAL_RECORD_CAPTURE_DIR` 保存页脚和传送前后实拍。

## 好友菜单可用状态

主页抽屉把好友图标、文案和锁标分别绑定到 `friendsIcon`、`friendsCaption`、`friendsLock`。打开时根据 `OpenFriends` 的可用状态同步更新，保留骑士团等未开放项的遮罩。目录关闭后回到主页。使用 `HomeNavigationLifetimeTests` 检查反复打开菜单后的显示与事件次数。

## 技能与传送的画面检查

技能说明使用同一段可缩排的文本展示正文与灵魂燃烧说明。分隔线和灵魂图标跟随排版结果定位。通过 `HeroSkillEnhancementStyleTests` 检查换行、图标和长技能溢出。

传送页由 `ArenaUiBuilder.Transfer.cs` 生成。齿轮边距、筛选项、排除月光英雄的复选框与下方按钮同步应用于整页生成和增量更新。自动筛选条件由传送业务管理。`HeroActionUiTests` 检查选择变化、受保护英雄和返回列表后的状态。

## 英雄页、签到和好友入口

英雄养成的背景、技能消耗区和传送层由 HeroGrowth、Transfer 对应的生成器维护。立绘通过 `HeroRosterPortrait` 管理位置与异步加载，切换或关闭时释放。新手签到按服务端返回的登录天数、领取标志与所需等级定位提示。连续奖励独立调整底色。

`HomeMoreMenuBinder` 的好友入口由导航层接入。好友页的账号管理按钮通过 `GameSettingsBinder` 打开账号页，其余设置入口保持默认页。

## 详情和养成的亮度

英雄资料、单槽装备和佩戴的神器用渐变暗层，召唤结果的神器比较用均匀暗层。仅把外侧关闭区域交给 `SourceOverlay` 校正，内容和按钮保留原色。见[逐项实测](../../../../Docs/Delivery/Opacity.md)。技能强化等级只在角标展示，灵魂消耗按数量显示。传送用独立确认遮罩，常态管理图标与选中标记分开设色。

## 英雄管理与传送

英雄页从同一份实例数据绘制代表英雄、收藏、上锁和强化总数。收藏后重排列表，代表英雄更新后刷新个人资料，锁定成功才播放锁音。技能养成用独立等级角标，最后一级保留消耗材料图标，累计需求显示零。标题变化后重新计算帮助按钮位置。

传送重新请求可选状态和逐个收益，支持手选、自动选择、排除光暗和取消。确认时提交当次选择的实例 ID，成功后用通用奖励面板展示服务器收据。在队伍中、已上锁、收藏、代表或穿戴物品的实例受保护。见[服务端规则](../../../../Server/Host/Inventory/README.md)。

## 萌新签到与自选箱

`HeroInformation.FitDismissArea` 按可见卡片边界收回投影的触摸区域。点下方或侧边留白只关英雄详情，正文继续拦截点按。选人页长按技能时直接显示[通用技能说明](../Summon/README.md#组合召唤与通用自选)，松手不打开下一层。

`RookieCalendar` 在 `home/rookie-calendar` 独立展示 14 天日历。奖励、持有数、等级门槛和已寄状态来自服务端。[签到配表](../../../../Config/Attendance/README.md)说明奖励配置。`RookieCalendarSession` 在掉线后先重读当天状态。仅新增寄送时由 `RookieCalendarBinder` 播放最后一个新格的盖章、音效和邮件提示。长按格子显示通用物品说明，松开收起。

`RookieRewardArt` 对应 `home/rookie-rewards`，补充背包和邮件使用的图标。自选箱归入道具，按不同物品 ID 堆叠。打开选择列表前用 `HeroInventoryApi.FetchChoicesAsync` 获取服务端允许的候选。确认时用 `RedeemChoiceAsync` 提交模板和操作 ID，结果不确定时沿用同一组合重试。三类自选箱共用[选择页](../Summon/README.md#月光自选箱)，可查看对应的通用详情。确认操作复用背包的 `transferPrompt` 和内嵌的 `SourceConfirmation`。服务器确认后刷新英雄与道具缓存。

## 装备强化与重铸的网络等待

投料与第一锤在确认后立即播放。慢回复时强化保持在 1.60 秒的蓄力段，重铸最多推进到 1.05 秒。回执通过后才进入完成段，动画只更新表现。拒绝时恢复材料和操作，连接异常保留原请求号。回归见[强化](../../Tests/PlayMode/EquipmentEnhancementPresentationTests.cs)及[重铸](../../Tests/PlayMode/ReforgeTests.cs)。

## 英雄升级、升星与技能强化

确认后立即播放企鹅、升星、技能或灵药的前段光效。刻印在提交时点亮材料，回执未到时停在 0.53 秒的悬停位置。神器强化先让材料飞向法阵，最迟在 1.10 秒聚光峰值等待。服务器确认后才展示结果、播放成功声效和刷新等级。失败时还原原材料显示，重试沿用原有请求编号规则。回归覆盖 [升级等待](../../Tests/PlayMode/HeroInventoryOnlineTests.Growth.cs)、[刻印悬停](../../Tests/PlayMode/HeroInventoryOnlineTests.MemoryPage.cs)和[神器强化失败恢复](../../Tests/PlayMode/HeroInventoryOnlineTests.ArtifactMaterials.cs)。

觉醒星图沿用 `zodiac2` 的十二份布局。`ReGroConstellati6DB8.chart` 将源锚点换算到 Unity 连线的底边中心，保留线段方向和长度。双子座左侧头部连线的源锚点在顶部，其他连线在底部。更新 `Constellations.json` 后执行 `AstralOath.Editor.ArenaUiBuilder.SyncHomeConstellations`，仅将星图写入 `HomeHeroArt.asset`。测试 `AwakeningConstellationsConnectBothEndsToStars` 从这份实际使用的资源核查每个端点和每颗星。

`HeroInventoryBinder.Growth` 在英雄数据和内容就绪后显示页面。升级达到星级上限时，第一次点升星只打开花托预览，预览页确认后才提交。升星成功时刷新英雄概览，再在概览上方显示结果。切换技能费用表时固定技能栏，仅滑动右侧内容。

`HeroInventoryBinder.LevelVoice` 在进入升级页时准备当前英雄的日语语音，实际等级提高后通过语音通道播放。切换角色或关闭页面时取消尚未完成的加载。`HeroInventoryBinder.PenguinLight` 管理自动填充的槽位光效，`HeroPromotionStarPlayback` 负责升星特效。

## 强化显示

装备名称、主副属性、增量和分数使用单行显示。按富文本排版后的实际字宽计算，超出可用列宽时仅横向压缩，保持文字高度和列边缘不变，短文本恢复原宽。

`EquipmentEnhancementBinder` 登记阶段仅预览材料、费用和等级。成功回包后刷新余额，依次消隐已消耗材料，最后揭示属性、评分和公共成功提示。`ArtifactInventoryBinder.Enhancement` 分开展示已有经验与待加经验，按实例同步等级、锁、突破和技能预览，成功后播放材料闪光与转盘效果。页面关闭会取消表现等待，结算和发放只认服务端结果。详见[装备对照](../../../../Docs/Delivery/EquipForge.md)与[神器对照](../../../../Docs/Delivery/ArtifactForge.md)。

结算装备详情与背包、穿戴候选共用 SingleSlotEquipmentBinder.PaintInformation。只读模式按实际属性行数排列评分与套装说明，按压结束时关闭。英雄技能页从 HomeHeroArt 读取强化与消耗说明，使用 ArenaUiBuilder.SyncHomeHeroes 刷新。

各页右上角的四格按钮共用 `HomeMoreMenu`。抽屉从右侧滑出，按钮切换为蓝色关闭图标。邮箱和好友页保留原来的窗口，关闭抽屉后继续在原页操作。大厅右侧导航与抽屉同步移动，关闭时先释放点击，退回原位后移除临时画布和射线检测组件。其他页面使用抽屉内的独立导航。背包与大厅短暂交叠时用 `KeepStage` 保留立绘和宽屏适配。背包列表按页签入场，滚动和刷新不重播。英雄页进入背包时沿用顶栏，先淡入背包底图。

从大厅右上菜单的齿轮进入设置。界面按需加载 `home/settings`，音量和点击特效按本机保存。Windows 独立端可用 F11 切换全屏。语言和账号页展示当前值。设置页的暗部校正只挂在根背景上，选项底板由 `SettingsBuilder.Row` 调整，文字、图标和滑条独立显示。

“设置 → 显示 → 目标帧率”在 Windows 和 Android 均提供 60 帧与 120 帧。选择立即生效并保存到本机，重开界面或重新启动游戏时还原选项。首次启动和无效配置默认 60 帧。实际帧率受设备性能和屏幕刷新率限制，参见 [Unity 2022.3 帧率说明](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Application-targetFrameRate.html)。

设置预制由 `AstralOath.Editor.ArenaUiBuilder.GenerateGameSettings` 生成。PlayMode 的 `GameSettingsTests` 验证默认值、重建启动组件后的读档、两档切换、设置页重开和隐藏 Windows 全屏控件时的帧率选项。测试不测量设备实际出帧。

装备名称和说明通过装备图册的文案 ID 读取，支持按部位、品质和独立模板配置。见[装备文案配置](../../../../Docs/Delivery/GearCards.md)。

逐风赛季的六件荣耀斗士装备按[商店模板](../../../../Config/Shop/Arena.json)在 [GearCards.gearart](Res/Textures/Inventory/Equipment/GearCards.gearart) 中单独登记。只有模板、88 级、传说品质、速度套装和部位全部匹配时，背包、穿戴、英雄详情与强化界面才会采用对应的 Arena026 图标和 `home.gear.item.eah31*` 文案。穿戴和强化不改变选图，其他 88 级装备不会共用这六件的默认图。

装备背包选框使用卡片布局预留的外沿，侧栏隐藏佩戴信息文字。锁定、已穿戴或缺少有效报价时不允许出售。点击垃圾桶会打开通用确认弹板，显示所选装备、金币及对应种类的强化粉末。取消不提交，确认后按服务端回执更新容量和列表。

装备背包默认按装备分数排序。点击排序可切换等级降序、等级升序，再回到分数排序。「管理」直接切换多选出售，扫帚仍打开已有的只读预览。背包侧栏与单件弹窗在 `EquipmentInfoStyle` 中共用标题、属性、评分和套装行的排版。

整理时勾选和取消只刷新选中状态与详情。收到出售回执或库存更新后，装备网格保留原滚动位置。剩余行数不足时停在新的末页。重新打开背包、切换部位或在普通浏览时切换排序会从首行显示。详情在写入套装名与件数前开启该行的富文本解析，避免首次布局前露出格式标签。`EquipmentUiFollowupPresentationTests.BagSaleKeepsScrollAndClampsShorterInventory` 用 80 件装备验证勾选、取消、库存同步、批量出售、套装文字及末页缩短。

装备管理点击套装按钮可直接选择套装，点全部清除筛选。英雄列表支持多选，匹配任一已激活的套装即可。套装件数读取 `EquipmentSets.Pieces`，当前与换装后的属性预览均由共享计算器生成。

背包、穿戴、对比和强化界面共用 `HomeHeroArt.gearCards`。装备本体按实例解析，品质边框和套装标记分别绑定。已接入图册时，缺图的装备保留边框与标记，隐藏本体图。

英雄侧栏按实例复用卡片。拖动时所有卡片跟随同一滚动偏移，换层仅裁剪前景与邻卡重叠的部分，焦点上方最多显示两行。头像预读限于虚拟列表的缓冲行，回收时先核对实例再显示异步返回的图片。神器锁直接切换，成功后播放一次锁声。出售使用通用确认窗，提交前显示金币和知识粉末。

切换转职形态时可保留编队。直接成功和回包丢失后查证成功都会通知养成缓存失效，按实例刷新英雄与编队。队伍出现重复模板时仅移出同队另一名冲突成员。注销或卸载场景后，归还头像的回调不会再读已销毁的主页。

在英雄页选择左侧第一项总览，支持转职的实例会在“前往成长庇护”下方显示操作按钮。首次确认使用服务端返回的本次价格与余额，已解锁后直接切换。接入 `HeroInventoryBinder` 时传入养成 API 和 `SpecialtyTransition`。切换后按实例 ID 保持选中，名称或技能筛选挡住新形态时才清理相应条件。共用按钮与弹层由 `ArenaUiBuilder.AddHeroFormControls` 增量生成，接口见[背包与养成](../../../../Server/Host/Inventory/README.md)。

修改技能卡关联效果后重新生成 `HomeHeroArt`，分别对照三觉前后图标，尤其是先缩短强化再附加弱化的技能。英雄详情的技能关联图标复用战斗状态清单与 `UnitPresentation` 引用。同步新状态时，先刷新战斗状态，再重建英雄美术索引。

核对被动技能卡时，同时检查隐藏追加动作附加的弱化效果，尤其是有独立命中概率的效果。

检查筛选标签时同时覆盖固定概率施加、按条件触发的护盾及被动回避。对既有英雄增加效果标签后，检查 `HomeHeroArt` 和 `ArenaDraftArt` 两份索引中的同一英雄，避免背包与备战筛选结果不一致。角色的普通形态和转职形态使用各自的 ID 查找刻印、成长与筛选数据。

`GameHome` 在页面交接的空帧使用纯黑底图和清屏色。页面内容、主页主题与角色图保持各自的颜色。

`SingleSlotEquipmentBinder.ShowPreview` 在已加载的 `HeroInventory → gearBrowser → singleSlot` 独立副本里显示未穿戴装备。与已穿戴详情共用 `Details.PaintPopup`，按实际品质、部位、主副属性、评分与套装渲染，仅隐藏操作按钮和点击关闭提示。副本生成装备在背包与结算均按套装和部位命名，训练装备及锻造装备沿用各自的名称。

英雄资料中的技能长按把实际可见技能图标的 `RectTransform` 交给通用介绍面板，弹板按该图标中心定位并受画布边界约束；不再用外层按钮的装饰区域作为介绍锚点。技能卡内容、释放及后续长按继续复用通用生命周期。

## 资源副本入口与预览舞台

HomeWindowBinder／HomeMoreMenuBinder 的 OpenDungeons 委托由组合层提供，首页战斗按钮与抽屉共用该入口。HomeNavDisplay 对尚未重生的旧预制实例移除该项锁和灰字；生成器仍按 MainAvailable 生成，原预制 GUID 保持。

HeroRosterPortrait 的实时舞台归 RawImage 所在的已加载 UI 场景，不能随当前 active 的旧战场卸载。多人物预览由调用方分配隔离的位置并按作用域回收，继续复用同一骨骼与离屏显示设施。


追加英雄前先从 `Tools/HeroGrowth/ImportHeroImprints.py` 同步刻印，再按当前战斗目录生成Home轻量名册与满树资料。页面继续通过CharacterUiArt按ID取得所显示用途，不在HomeHeroArt重新引用全体图片或模型。[目录生成与所有权](../../../../Docs/Development/CharacterAssetImport.md#角色索引与收集配置)

英雄页的侧栏在焦点上方最多显示两张卡。滚动只更新位置、层级和淡出状态，仍在列表中的同一英雄实例继续使用原卡及头像。展开四列或从背包查看穿戴者时沿用相同规则。替换英雄数据或更改筛选后调用 `ShowCards()` 完整刷新。

HomeHeroArt 仅提供文字、成长与共用装饰元数据。窗口注入 CharacterUiArt，HeroArtImages 为可见行取得图片，HeroRosterPortrait 为当前立绘取得骨骼；换项、滚出和关闭先清显示再释放。索引、导入及强更边界见[角色美术维护](../../../../Docs/Development/HeroArt.md)。

## 养成数字与提示暗底

企鹅升等、花升星预览与成功页的等级、上限和增量复用 `HeroLevelDigits`；白色旧值使用现有白色数字，`Lv.` 使用原前缀图，避免缺字回退。预览战力与属性按原 CSB 各自的描边设置显示，成功页新值保留原来的无描边样式。企鹅材料和提示背后复用 `SourceShadows/Grow` 原图，放在人物之后、交互之前。`GrowthNumberAuthor.Generate` 只投影数字样式和新节点，保留旧矩形、节点身份与其他序列化字段；完整页面作者同步这些设置。

## 英雄目录与转职属性

`HomeHeroArt` 按英雄模板 ID 提供图像、成长和觉醒资料；`specialties` 保存战斗目录生成的满转职树 profile，使用 `GetSpecialty(hero.templateId)` 交给 `OwnedHeroStats.BaseStats` 和养成面板计算。普通英雄缺省不叠加 profile，装备与神器继续在基础面板之后计算。目录更新调用 Editor 的 `ArenaUiBuilder.SyncHomeHeroes`，仅保存既有 art 的英雄数据与 `specialties`，不重生成页面。[源表与计算口径](../../../../Docs/Development/BattleGrowth.md#独立转职形态的满树属性)

独立转职形态使用独立英雄 ID，开发期按满技能树形态发放；此配置不提供转职任务或技能树界面。背包仍以账号英雄实例为身份，模板 ID 仅用于查目录，发放沿用服务端幂等规则。

2026-12-07 `SummonParticles` 沿用现有原粒子解释器，开放给 Foundation 的账号升级窗口复用。各窗口仍以自己的作用域持有实例、时钟和释放路径；不复制粒子播放器。萝菲 UP 的既有实时 S3 图形回归可通过 `ASTRAL_SUMMON_CAPTURE_DIR` 导出连续表现帧，画面来自技能图与骨骼运行结果。

2026-12-06 英雄详情的养成概览和装备页共用 `HeroInventory` 的动态立绘。固定正方形 RenderTexture 会在页面内截断优芬妮的斧刃、武器握柄及头发。立绘输出现在铺满详情舞台，相机和纹理同步匹配视口宽高比，沿用 720 设计像素的纵向尺度、底部站位、顶栏和脚部渐隐。实际加点/升等子页已有独立宽幅立绘舞台；药水选择仍按其原始取景。4:3、16:9、约 2.05:1 和约 2.39:1 的图形回归检查原点、比例及优芬妮宽版投影边界。[用户反馈对应的原版实录抽帧](../../../../.artifacts/HeroPortraitFix/OriginalSurvey.jpg)

对照取自用户 2026-11-17 实录 00:22–00:26 的养成概览和 00:36 的夏日夏绿蒂。前者为永劫漂流者鲁特比；录像原客户端版本和可见倍速未确认。本机用同一优芬妮 c1016 立绘和相同放大状态，对照实际预制的修前、修后 RenderTexture。16:9 时旧 720×720 的页面承载矩形换成 1280×720，修后武器尖端和右侧头发均在视口内。[同状态修前／修后](../../../../.artifacts/HeroPortraitFix/Compare.png)

2026-12-06 帮助弹板采用白字和暗字独立材质。白字面部扩张为 0，描边宽度为 0.14。滚动、图片异步加载和窗口关闭走原帮助生命周期。英雄资料的稀有度行按姓名实际宽度布局，来源标签沿用现有视图绑定。

主页动作、顶栏、英雄背包和强化小 Sprite 按功能分图集。神器和装备强化共享经核对的同源贴图。三处排序触发条和共用右上图元使用嵌套预制，并保留各开页绑定与按压素材。

主页展开快捷菜单时把原导航随菜单向左移动，主页维持同一组按钮和绑定。退出或取消按原层级、原位置归还导航。其他页面打开快捷菜单时使用菜单内自己的导航。参考 2026-12-05 07-19-11 录像约 01:16–01:18，播放速度未确认。

英雄背包等级通过同一个 24 号 `GameText` 显示数字和满级字形 M，满级仍依据当前星级规则。道具图生成入口按图标键取得已注册资源，优先从 Common 的 ItemIcon 选取。

## 2026-12-05 强化复用数量条

EquipmentEnhancement嵌套同一Common QuantitySelect（购买与强化保持相同预制GUID），原count/slider/最少/最多/加减别名指向同一组实际成员。上限仍由材料持有、剩余经验及强化规则决定，拖动不提交交易；确认/取消、材料余额、原音效触发和服务端事务归原Binder。EnhanceQuantity窄作者与完整生成hook同步，保持其它层级与资源身份。共享实例和真实整数输入回归及截图见[本轮验收](../../../../Docs/Delivery/CommerceSpectate.md)，未打包。


## 英雄与材料页布局锚点续修

2026-12-04 已采用英雄31、响应按钮和文字的顺序增量，保留既有槽位、属性行及其它节点身份。固定内容改用标准点锚；原生Grid/VLG、头像高度适配、画作拖动/缩放和页面布局继续各自持有尺寸。原104帧2296矩形最大角点差0.00049像素、几何无差，另756节点缓存和实际Reset/Pan/Zoom/resize通过。旧104帧仍保留11处淡出过程active取样差异，追加等待同一关闭请求的两个Transition任务完成后，四比例20帧原/后严格通过；没有将瞬时可见性失败改写为通过。内部核验与采用链分别保存在`.artifacts/hero-own-anchor/RegressionV2`、`.artifacts/hero-own-anchor/Settled`及`.artifacts/anchor-review/Caption17Core4V4`，本轮不另写报告。

## PlayerAvatar 内件采用边界

2026-12-03 Run02 已由 Root 严格采用共享 PlayerAvatar 内件及 Home 两处声明样式：HomeWindow 外框使用固定163.17设计尺寸，HeroInventory 的 Growth detail portrait 使用99.44和0.048内缩；其余外层槽位、网格及页面业务不在本次迁移内。HomeWindow SHA为 `302cabc68575b668bc16985cfdaa90f7f456c7eb6a10372e722566b75649c093`，HeroInventory为 `2cb472000679e83a4b03a01a4d6fdd14f3239f78a7fb42925ec857b999ec410e`，保留原meta/GUID；12资产仅声明四份变化、Main VerifyAdopted严格通过，完整四SHA见[采用回执](../../../../.artifacts/player-avatar-anchor-review/Run02/Adoption.json)。

实际Edit5/5、Play3/3、0 skip，30对诊断图已全看，110 owner双轴实际尺寸/父尺寸/缩放差0；四组样式120个原像素ROI差0。全图27对RGB相同，其余最大均差0.00011471994063105847、最大通道差4/255；隐藏重绑、清空、裁切、重置和点击穿透断言通过。正式PostPlayer为16158有效/6654保存/5795非标准，较6079减少284、0新增非标准、unresolved0；Artwork增加70有效节点，旧身份保护不等于全集不变。63外层槽位、完整Home实页焦点/按压/滚动及原版同状态、Native、音效/新包仍待验；保存源中的蓝底实例没有被当作真实页面头像显示通过。[全部前后证据与限制](../../../../.artifacts/player-avatar-anchor-review/Run02/CandidateReview.html)。

## 两药头像锚点采用边界

两种灵药继续复用同一HeroAvatar。该公共头像的固定内件实际Edit15/15、Play5/5与28对图通过，包含动态药品尺寸及裁切夹具；药品外tile、网格、选中框及其87%外槽本批未改。不能把同内容控件夹具称作完整两药页面还原，原片星环2.5–3px残差和完整原版元信息仍保留待验。

## 英雄展开网格与共享卡设计尺寸

展开名册使用同一361×112共享设计卡，不再把卡根拉成每列宽×120。项目按原片64.509秒可见牌面拟合四列设计总宽1800、列距450、行距142.5、卡统一缩放1.34；可用content宽不足1800时整组乘min(1,width/1800)，超宽保留设计大小。上述网格参数为项目拟合值，非已取得的原运行时字段。卡根以中心顶部标准点锚固定设计尺寸，底部content范围包含最后一张卡超出行距的透明边/阴影尾部；尺寸变化重排共享池。收回后继续由既有FocusedRosterScroll管理焦点卡叠放与滚动。

Root先实际跑AnchorRosterGrid失败，再通过核心合同，旧展开四比例整图/矩形从镜像默认目录逐字节复制到`.artifacts/anchor-review/GridRender/Before`并记录来源SHA。2464×1200实际屏幕quad按源alpha≥128框投影，牌面约440.1×106改为481.7×131.9、列距497.7、行距157.6；这是透明边投影，非截图像素分割。追加合同单独取得影尾不足的真实RED后修复：构造时缓存源Shadow向下偏移，content包含末行底影，滚动池保留前一行；定向Grid已实际GREEN，参考content高433.103改为439.772，首屏四比例PNG保持与核心绿一致。Main卡预制已与镜像一致。

原片手工边界、版本/倍速缺口与容差见GridReference/Measurements.md。夹具只调用真实ShowCards；参考2464组合模型与view一致，窄1280夹具composition高度简化，因此只证明同模型几何，不能证明实际窄屏纵向位置/viewport。属性槽使用小矩形测试输入，非真实英雄圆属性图。同状态实页、绝对网格位置、真实数据/美术、交互与Player仍待Root统一验收，未声称原版整页最终相符。完整记录见`.artifacts/anchor-review/report.html`。

## 神器强化经验材料准入（2026-12-03）

本轮用户截图已选材料显示 `exp 36,000/300 +15` 后仍能继续加入普通经验材料。验收以用户明确需求为准：按配表累计已选经验，达到当前 `15+3*limitBreaks` 上限后，不能继续加入仅提供 XP 的强化石或异名神器；同名副本和符合模板资格的瓶子仍可先提高突破上限，再继续填有意义的经验。最后一个不可拆分材料可以跨过上限，之后不再接纳普通 XP；没有擅自加入“溢出不超过某百分比”的新规则。经验、材料值和费用继续读现有 ArtifactCatalog，最终截到本配方突破后的经验上限，按原始材料 XP 收费，溢出不额外返还。

选择顺序是准入的一部分：已满经验时必须先投入可用突破材料，后投普通 XP，不能由后面的瓶子追认前面的无意义 XP。移除前面的突破材料而使剩余配方失效时，不能提交；未决请求仍保留原 requestId 和材料序列，不能破坏服务端幂等重试。用户原截图、原片强化时间段的已知边界和实际红绿见 `.artifacts/artifact-cap-review/Report.md`。原录屏只证明既有强化页面和选材流程，未清楚覆盖满经验拒绝边界，不将本轮项目策略写成原作事实。

服务端已在专用随机隔离 MySQL 实际先红（6项2过4败）后绿（6/6），相邻神器回归14/14、0跳过；新 `ArtifactCapTests` 覆盖失败无库存/货币/回执/账本/审计写入及合法突破/幂等。客户端同名独立 PlayMode 类通过真实 HeroInventoryBinder 与实际卡/移除/提交回调验收5项；首轮5失败中已自行确认3个业务RED，另两项为gain格式和既有+30入口已禁用的夹具错误，已分别修正、不改产品迎合断言。有效RED后已实施候选/点击/提交三处准入和移除突破后的配方校验，未知结果请求保留原样重试；最终 GREEN 由协调者运行。Editor/页面/Native/包与发布状态分开记录，不以 SQL 或源码存在称界面已修复。

装备页新增 `EquipmentReview` 普通View/Binder只读整理预览，按新录像201.6秒的 `inventory_autosel_list_select.csb` 原框、原图与三列详情生成，嵌套同一 ChoicePopup、EquipmentItemCard、EquipmentStatRow 和公共按钮。源框1040×670，原 `renew_popup_bg_alpha` cap为 `(54,54,258,470)`；局部Sprite引用原纹理，不改公共图的meta/GUID。数据直接取装备页当次实际可见顺序的前三件，包含真实主副属性、项目装备评分及当前套装计数；没有装备时显示空态。标题保留原文，额外说明当前为实际排序预览，原推荐模型input encoding未闭合，不能称推荐算法已实现。锁定、解除、出售、萃取、保留、刷新及省略确认全部禁用，只有关闭/外侧dismiss可用；没有新增经济API或本地改库存。页面窗口协调者持有opening scope，返回、页面隐藏和远端库存更新关闭旧预览。

本窗仅补一枚原始萃取图，`Tools/Arena/ImportReviewArt.py --check` 核源字节，保持已有meta且不读取或导入整个外部目录。生成器入口为 `GenerateEquipmentReview`，通过 `GenerateEquipmentInventory` 生成时一并嵌套页面。六项真实PlayMode首轮全红（缺实际预制），修后统一生成、重跑和2464×1200截图待协调者验收；`EmptyFixture` / `MemoryThree` 明确是只读内存UI夹具，三件样例不能当作实际7868零装备账号。源参考、取舍、文件SHA与阶段证据在 `.artifacts/entry-filter-review/EquipmentReview/`；新母包/分发状态仍以[本轮交付](../../../../Docs/Delivery/EntryUiReview.md)为准。

梅露玲签到原音由Art的4个领取cue、4个日语问候及音量/voiceLocale配置，新的领取结果才播放cue，重复打开仅问候；不在音效或动画回调里改变奖励。语音按VoiceLocale独立于中文UI语言选取，当前原bank导入ja，未支持语言不偷用别的语种。播放复用Common `ScopedUiAudio`/OneShots，关闭或父token取消后淡退并释放clip lease。原事件级领取探针曾静音，本轮改用原named FSB样本734核对后提四段，不导入静音结果；GUID/bankSHA/trim范围和实际失败/成功回执见 [签到音源工具](../../../../Tools/Attendance/README.md)。字段峰值与生命周期测试、最后实机试听/包身份由协调者集中回归，不能以音频源波形替代最终听验。

主英雄筛选与模拟战、竞技场编队嵌套同一HeroRosterFilter（GUID `35a816b11720e7641839f3379fefda41`），主页搜索小板独立保留。排序使用玩家持有实例的星级、等级、名称、获得次序和实际装备/神器后的能力；隐藏满级按当前星级上限，套装按已穿装备的生效套装多选。无DTO的亲密度、刻印、锁定和相同组合选项保留原位置但禁用，不能假筛选。缩小画面联动既有密集列表；子窗与监听随独立Scope关闭释放。原录像、9项首轮实测（3过6失败）、20套原图导入及待生成/截图界限见[筛选方案与回归](../../../../Docs/Plans/RosterFilter.md)。

2026-12-02 原版帮助目录使用 `HelpCatalog.json` 保留五张原表的42组、92菜单、373分类、562页及原中文key；一份 `HelpPanel` 由普通View/Binder和共用弹板淡变管理，正文/分类/分组三处独立滚动，前后页按原数据禁用。505张必要原图各自按当前页scope懒加载，不在一个SO静态引用全部图片；缺图、孤儿及缺失旧活动标题如实列在配置issues。右组目录滚动提示复用UGUI Scrollbar与原引擎内嵌圆头/直身像素，Binder在本窗口scope中按unscaled时间短显淡退，关闭解绑，不新增Common/AOT接口；两UI用例已真实红，修后绿灯与实拍待协调者执行。导入器11/11及--check实际通过，来源和版本边界见[滚动提示依据](../../../../Docs/Delivery/HelpScrollbar.md)。导入入口、原片时间段与其它验收见[原版帮助来源与验证](../../../../Docs/Delivery/HelpSource.md)。新增窗口不代表目录里描述的全部玩法已实现。

2026-12-03 帮助精确复核确认源 `daum.ttf` 与项目 `EpicSeven.ttf` 完整字节相同；标题/右组以Regular白描边增重，类别/菜单/页标题以Regular暗描边显示，不能用统一Bold代替。此前21.32/19.5/20.54来自框高拟合，实际源有效字号为20.5/18/18.96；另核出额外竖线、伸展选框、行内偏移、翻页内元素及中列/正文提示遗漏。原片、字体身份、具体字段与缺口见[本次只读审查](../../../../.artifacts/entry-filter-review/HelpPanelFix/Audit.md)。先取得Edit10项4过6败及Play禁用色真实失败后，生成器/Binder已实施对应修订；局部HelpWhiteInk/HelpDarkInk由GenerateHelp创建，保留原Regular字面并分别表达外描边，不改全局字体材质。标题居中、按钮/页码贴底、选框/图文使用原设计单位；stretch仅用于铺满槽位、视口/正文布局与滚条随自身视口高度适配。正文18号、30%行距、A6B4C2灰蓝为原片测量候选，不是CSB原字段。修后生成、绿灯、逐字fontAsset/glyphIndex与同英雄页实拍仍待协调者执行；TTF字符覆盖不能替代实际逐字字体回执。企鹅原图片字节一致，但所给录像没有同版圣域企鹅页，不把源图当作该页实机验收。

2026-12-03 再次实图复核发现，上述候选虽然通过结构和字号测试，标题及右侧组名仍明显比原片肥糊；同源字库和 Regular 标记不能证明画面已相符。现有白/暗 HelpInk 的等值 FaceDilate 扩张仍属候选，CSB 白色 1px 字段不证明运行时最终描边或 TMP 数值映射。新增 HelpInkProbe 仅在受控的真实 HelpPanel/Binder 两页中克隆每个文字材质，渲染当前值与三组零 FaceDilate 的 A/B/C/D 对照，不改产品、全局字体、布局、正文行距或译文；原片透主页背景与深色清屏夹具、战斗内容与战斗副本的版本差异分开记录。该段是首轮候选状态；后续真实A–F逐词对照及控制已完成，root确认选择F。先取得FinalFRed/EditMode实际10项9过1败（白描边期望.14、实际.16）后，HelpInk白分支已改为OutlineWidth=.14、FaceDilate=0，暗分支保留既有公式及字面补偿，Regular、主glyph、字号、行距、位置与全局字体不变。该值是原132.817秒实图的SDF拟合，不能称源1px的确定换算；标题高度与右组宽仍有1–3归一像素残差，原背景透主页和译文版本边界保留。生成、合同GREEN、仅authored双页FinalF新图与批准F的RGB0区域核验仍待协调者执行；未称产品实拍/Native已通过。依据、独立输出与过滤器见 .artifacts/entry-filter-review/HelpPanelFix/InkProbe/Review.md。

本轮命名与共用UI同步：节点规范名与源资源/服务端身份分离，绑定key和稳定地址保持；相关资源读取改用公共source key，Editor物理路径经NameMap边界。人物亮度、共享徽章、通用提示、实际红绿回执及未完成的文件迁移/Player验收见[实施记录](../../../../Docs/Plans/UiNameRepair.md)。当前已分发仍为R59，不能用历史Player结果验收新源。

装备页管理、自动配戴、全部解除三个圆按钮复用同一 `RoundActionButton`，继承与养成四按钮一致的白字、近黑描边及无阴影 `RoundCaption` 材质；页面只覆盖原图标、文案和当前95×97布局，保留 `gearManage` 及原业务监听。人物脚部渐暗按 `hero_detail_base.csb` 的原 `_grow_s`、204/255透明度和1800×188.71源尺寸绘制，放在detail人物前、两个页签的操作按钮后，避免旧rosterShading被人物覆盖。源CSB、用户差异图和8项直接预制回归见[本轮依据](../../../../.artifacts/hero-ui-followup/EquipmentActionSource.md)；已取得真实红灯，修后统一生成、绿灯和最终包截图由[R60交付记录](../../../../Docs/Delivery/R60UiFollowup.md)维护，不把生成器修改当作画面或Player已通过。

## 2026-12-01 英雄页、菜单返回与 Editor 启动

本轮源码与参考范围见[实施记录](../../../../Docs/Plans/HeroUiEntryFollowup.md)，动态验证回执、截图和版本身份见 [R60 交付记录](../../../../Docs/Delivery/R60UiFollowup.md)。新母包待构建，本节不代表 Player 已验证或已分发；下文 R59 证据仍只对应其历史版本。

从主页进入英雄界面默认选中第二项装备页。英雄与装备两页签复用同一个名字、属性/职业/星座、等级/上限、经验和刻印信息头，不再各绘制一套不同的等级区。点击刻印只打开浮层并保持当前页签；面板内的点击由面板表面拦截，外侧关闭区才收起浮层。两种药、英雄总览和资料页的技能继续复用 `HeroSkillButton`，按源图透明边分别覆盖可见图标与边框，放大可见图形、收紧间距；长按说明经 `InspectionPanel` 对齐触发技能中心，边缘保留安全区避让。

2026-12-06 英雄资料沿用通用金棕色机制卡展示「额外回合」及原始简中说明。隔离 Unity 的 `BuildHomeHeroArt` 因镜像缺 `sk_c2006_1.png` 中止，改由同一 `BattleInspectionContent` 生成窄增量。以英雄 ID、技能槽和现存技能名验证 390 个公开槽，采用恰好 40 条机制卡，保留同一资源 GUID 及其它保存字段。文案来自 `Config/BattleText/OriginalZhs.json`。增量校验回执为 `.artifacts/SkillExtraTurn/HeroAssetGreen.log`。

12 月 2 日技能强化页背景按 `unit_skill_renewal.csb` 的 `_gradient` 黑色渐变、`_grow_s_white_2` 九宫格底图和 `line_crevice02` 边线生成，不再使用纯黑矩形。九宫格保留源 capInsets `(36,6,33,8)`，转换为边距 `(36,6,141,6)`；两图原色/透明度分别为黑色 `76/255` 和 `(8,14,23)`、`153/255`。共享左缘渐暗和 `top_bar.csb` 的顶栏 `seasonpass_bg_deco` 仅在养成实例添加；先创建这些背景层，再创建法阵与人物，人物 mesh 不调暗，脚部 `FootShade` 保留原前景 `204/255`。新增原图由 `Tools/Arena/ImportHeroGrowthArt.py --backdrops-only` 导入，`--check` 校验字节和九宫格边距。三项源层级/几何测试已先红，后续生成、图像和 Player 验证由本轮交付记录分别给出，不能把导入通过当成最终画面通过。

快捷菜单临时停用主页右侧导航组时，竞技场、召唤、商店及同组说明入口以现有 `GameButton.BindBack` 将监听归属于主页作用域。关闭菜单恢复该组后仍可导航；真正离开主页时统一解绑。不能仅检查按钮的 interactable，因为旧逻辑停用组时已经丢失业务监听、重新启用只恢复了点击音。

所有等级与相邻数值改为单个 GameText：背包 `bagLevel`、宽卡 `rosterLevel/power/speed`、主页 `profileRank`、总览 `overviewLevel/value` 和资料 `currentLevel`；MAX 仍为静态标记。仅共享小徽标保留 `01`，其余等级保持 `1`，宽卡 CP 保持 `1103`。原有 Dinmed 选人/队伍战力、物品数量、HP 和伤害沿用各自正确字体。强化角标复用 NotificationBadge 的整串 label，不再依赖逐字图片。两份位图字体最终使用 `AstralOath/UI/SourceBitmapNumber` 包装原 UI pass，并补 TMP 回退/quad padding 元数据；纯 UI/Default 仅作像素对照，数字材质、裁切量化边界与 AOT 说明见 [Common](../../Common/README.md#2026-12-01-英雄界面与单文本数字修订)。

`EditorPlayStartup` 仅在普通交互式 Editor Play 临时使用 GameHome 启动场景和本机现行试玩服务 `http://127.0.0.1:7852`，清理 `ASTRAL_TEST_SKIP_ENTRY` / `ASTRAL_TEST_REQUIRE_ACCOUNT_ENTRY`，保留正常开发登录语义。原启动场景与 `ASTRAL_FOUNDATION_URL` 等进程变量保存在 SessionState，跨 Domain Reload 保留；停止 Play 后只恢复仍由适配器持有的值，避免覆盖后来写入者。批处理显式测试设置保持不动。7852 是当前本机服务事实，不是全平台默认地址，场景历史 7728 值与 Player AOT 启动分支不因该 Editor 适配被替换。Editor 使用本地资源检查，零下载如实显示，不加载远端 C# 或伪造下载量；普通 Play、登录和资源页的实际验收单列在交付记录。

R59 末次逐帧复核修正刻印灰幕的灰色与覆盖度，白色图标/黑底实拍为 60/16，原片为 60/14；中央底图实拍 18、原片 22，残差明确留在报告；采用节点样式覆盖，保持公共弹板的淡变与按压保护。花的内盘扩大和外圈收缩共用源 `intro`，按声音相对视频相位校准延后一个 30 Hz 源帧；两条骨骼及原始轨道不改，外圈加色亮度单独校准，峰值尺寸不放大。验收另记录两圈骨骼尺度、+366ms 半径 263 的弧光及全部帧，旧错相位在该断言实际失败后修复。

## 顶栏与背包材料

12 月 1 日 04:01 的 Unity 图形和行为回归共 48 项通过。三名一级角色的英雄页实际显示战斗力 1103、1292、1321。背包长按提示、两种筛选和两种灵药结果在弹板完整显示后采集。上述为编辑器实测。末次修订另跑完整 48/48 和共享刻印样式 2/2；同一 R59 签名包的 Windows 企鹅、花、两药真实提交及普通入口满显截图已通过流程回归，[本轮四版本报告](../../../../Docs/Delivery/N20261201R59UiReview.html) 分列已知视觉残差和未试听项。 [回归回执](../../../../.artifacts/r59-potion-review/release-ui-regression.xml) · [主页三版实拍](../../../../.artifacts/r59-potion-review/page-proof/overview.jpg)

持有英雄页的宽卡沿用竞技场编队的 `HeroRosterCard.DisplayPower` 绘制实际战斗力。数值与灵药选人复用 `OwnedHeroPower`，使用本次持有英雄的等级、星级、觉醒、所穿装备和神器。宽卡中每颗星按该角色的实际觉醒阶数着色。背包里的装备角色卡仍显示等级或 MAX。原片 01:54 选中的莉莉贝在卡上显示 11,413，R58 与早期 R59 夹具三张卡只绘制等级 1。[01:54 原始视口](../../../../.artifacts/r59-potion-review/full-source-114.png)

12 月 1 日复核了 11 月 30 日录像中飞翔灵药的 00:46、觉醒灵药的 01:10 及花升星结果的 02:45.5。以 2464×1200 有效画幅计，两种药的技能中心相距约 128 像素。R58 图标比原片矮约 14 像素，同字「2」的战斗力亮色笔画像素少约四分之一。选人页与英雄信息页现在嵌套同一个 `HeroSkillButton`，分别设置实例位置；有灵魂燃烧的技能会显示角标，长按显示该技能的说明。战斗力数值沿用编队所用 `DinmedNumbers`，按原 `unit_max_level_upgrad.csb` 的 `txt_stat` 固定右缘，数字与左侧图标一起排版。[选人修前对照](../../../../.artifacts/r59-potion-review/skills-power-before.jpg)

两份原结果布局 `dlg_promote_levelup`、`dlg_promote_reward_stat` 的窗口框均为 1280×491 九宫格。原片上下主纹各约 6 像素，亮度峰值约 71；R58 整体拉伸后为 9 像素，上边峰值约 150。共享结果板按原九宫规格显示，只对边纹补偿线性混合。中文标题和等级说明使用本地化字体的白描边；属性名、旧值及增量使用深色细描边，橙色新属性值沿用常规字面。企鹅、花与两种药的结果复用这块面板。[结果板原片与 R58](../../../../.artifacts/r59-potion-review/result-baseline.jpg)

最后复拍的药品选人标题在原片/项目的同宽画面中分别为 211×41 与 210×39 像素，起点约差 1 像素。背包详情说明采用原片灰色 RGB185,191,193，数量采用绿色 RGB119,177,63；颜色覆盖仅放在该详情实例。共享费用预制检查 5 项、完整图形流程 8 项通过，标题与颜色末修分别重跑受影响入口。[最终背包回执](../../../../.artifacts/r57-visual/bag-color-final-r57.xml)

R57 的背包材料格与右侧详情共用八列装备格和物品质量底图。三档企鹅按服务端配置排序，图标嵌套圆形 `PlayerAvatar`（GUID `71327706d39b11d429430a2fbaec4aba`），数量使用卡底的常规字重。物品页嵌套 `ItemTooltip`（GUID `79e2dfcb8d249b64986d726e1ecc7dce`），长按格子可查看该物品，释放后回到已选物品。复核用的两个实际库存箱子共用此入口。整理和出售按录像呈现入口，本轮录像没有打开它们的后续操作。[成长材料](../../../../.artifacts/r57-visual/after/bag-materials.png) · [箱子长按](../../../../.artifacts/r57-visual/after/bag-box-tooltip.png)

飞翔与觉醒药选人复用英雄立绘和 `HeroRosterFilter`（GUID `35a816b11720e7641839f3379fefda41`）。立绘按容器实际比例取景，右缘使用单侧渐隐。飞翔药默认按星级分组，觉醒药默认按属性分组；长按某个技能时，浮窗跟随该技能的位置。取消后返回原药详情，实例养成状态与物品数量保持一致；确认后以服务端结果刷新。原片 00:46、00:50、00:51、01:02.7、01:08、01:10、01:11.5 和 01:13 对应两种药的选人、技能、筛选和取消。[飞翔选人](../../../../.artifacts/r57-visual/after/bag-potion-ascend.png) · [觉醒筛选](../../../../.artifacts/r57-visual/after/bag-filter-awaken.png) · [取消觉醒药](../../../../.artifacts/r57-visual/after/bag-potion-awaken-cancel.png)

英雄资料长按卡琳「拔刀：一闪」按已传入的实例觉醒阶数解析说明。0–2 阶只显示暴击破防，3 阶起同时显示暴击获得额外回合和对应的机制卡。基础文案沿用未觉醒原始语言键，适配在资料 Binder 完成。 [原始文案](../../../../Config/BattleText/OriginalZhs.json)

制作材料使用服务端 `subcategory=craft` 分栏；详情优先读取物品配置的 `typeLabel`。录像 00:26 展示的「亚图斯阿纳克外壳」直接使用原图 `item/ma_que006.png`，SHA-256 收录在 `Res/Textures/Inventory/Growth/SourceManifest.json`。该道具的数量、名称和两段用途说明来自服务端库存。[原片物品名称与说明](../../../../.artifacts/r57-visual/bag-compare/craft-name.jpg)

[R56 逐项截图复核](../../../../Docs/Delivery/N20261130HGroAArB3F6.html)可分别查看背包、灵药选人、英雄养成与逐页顶栏。材料按 00:23 选中成长材料的原帧核对，长按技能按 00:50 的展开状态核对。

主页、背包、英雄和养成页，以及竞技场目录、编队和模拟战目录都嵌套 `AccountHeader.prefab`。页面决定资源种类与按钮状态，资源数来自服务端钱包。神器页增加知识粉末，技能页增加魔罗戈拉。主页名牌使用启用 `OUTLINE_ON` 的 TMP 移动端材质，在亮色角色背景上也显示黑色字缘。依据为 11 月 30 日录像的 00:00、00:06、00:18、01:38、01:57、02:54、03:09、03:48 与 03:54。[逐页对照](../../../../.artifacts/hero-growth-review/after/header-compare.jpg)

背包的材料和消耗品读取服务端库存。材料分栏沿用 `BagFilterTab.prefab`，物品格沿用装备格预制，右侧展示选中物品的说明、持有数和可用操作。飞翔灵药筛选未满六星的英雄，觉醒灵药筛选满 60 级、六星且未满六觉的英雄。选人后显示该实例的立绘、职业、星级和技能，确认后由服务端写入并刷新库存。00:24、00:39、00:46 和 01:10 的原片与受控运行截图在同一验收目录。[材料](../../../../.artifacts/hero-growth-review/after/bag-materials-compare.jpg) · [消耗品](../../../../.artifacts/hero-growth-review/after/bag-tools-compare.jpg) · [飞翔灵药](../../../../.artifacts/hero-growth-review/after/bag-potion-ascend-compare.jpg) · [觉醒灵药](../../../../.artifacts/hero-growth-review/after/bag-potion-awaken-compare.jpg)

两种灵药的选人窗口和竞技场共用 `HeroRosterFilter.prefab` 与 `RosterFilterControls`。录像 00:51 的飞翔灵药按实例当前的 5、4、3、2 星、属性、职业和技能效果筛选。觉醒灵药沿用录像 01:11.5 的筛选布局，只列出满 60 级、六星且未满六觉的英雄，采用较窄的属性与职业筛选面板，可按属性、获得顺序、职业、名称和战斗力排序。长按当前英雄的技能图标会打开通用技能说明，放开即收回。[飞翔灵药筛选](../../../../.artifacts/hero-growth-review/after/bag-filter-ascend-compare.jpg) · [觉醒灵药筛选](../../../../.artifacts/hero-growth-review/after/bag-filter-awaken-compare.jpg) · [觉醒灵药技能](../../../../.artifacts/hero-growth-review/after/bag-skill-awaken-compare.jpg)

服务端确认消耗后，两种灵药按用户指定复用花升星的光效、声音和结果页。飞翔灵药显示实际星数变化，觉醒灵药显示觉醒阶数变化。关闭结果后返回消耗品，当前药品还有库存时保留选中。原录屏分别在 01:02 和 01:12.5 退出选人，两种药的成功演出以 02:42–02:45.5 的花升星为参考。[飞翔灵药结果](../../../../.artifacts/hero-growth-review/after/bag-ascend-result-compare.jpg) · [觉醒灵药结果](../../../../.artifacts/hero-growth-review/after/bag-awaken-result-compare.jpg)

## 持有英雄的养成

升星预览用 `HeroGrowthSelection.BloomOffer` 计算能凑出的整朵数。优先消耗同级花，差额按每五朵低一级抵一朵的比例向下查找，余数留在背包。材料栏显示预计剩余量和括号内的扣除量，点击参与抵扣的花仍保留当前升星目标。提交时发送相同的材料明细。若服务端发现消耗组合已变化，刷新库存后由玩家重新确认。灵药仍可单独选择。

低级花补足规则见[角色升级引导](https://game.xiaomi.com/viewpoint/1304053038_1684233796229_100)，相邻档比例见[精灵之花合成攻略](https://www.gc.com.cn/game/202306141748.htm)。混用时先消耗较高档是本项目的扣款顺序。

从英雄列表左栏第一个页签查看当前英雄的等级、经验、三项技能与养成入口。装备页和英雄页共用中部刻印查看按钮。开放型与自身两列读取当前英雄的 `HomeHeroArt.Imprint`，显示各品级对应数值；长按技能图标使用通用技能说明预制。11 月 30 日参考录像中，01:43 展示刻印说明，01:54 展示英雄页。画面角色为莉莉贝，项目验收账号以拉斯为例。[刻印原帧](../../../../.artifacts/hero-growth-review/reference/103.jpg) · [英雄页原帧](../../../../.artifacts/hero-growth-review/reference/114.jpg)

三种企鹅支持逐个放入、移除、清空和按持有量补满。经验条与跨级预览使用服务器的逐级经验表。当前星级达到等级上限后进入升星页，显示该星级所需的花、数量、库存和金币，也可选择飞翔的灵药。属性比较同时计入实际装备、神器、已觉醒节点和等级。操作成功后，升等和升星结果展示立绘、前后等级或星级，以及战斗力、攻击、防御、生命四项数值和差额。录像 02:04–02:08 展示企鹅槽依次亮起，02:13.8–02:14.2 可见结果条淡入，02:42.8 为升星确认。[选材连续帧](../../../../.artifacts/hero-growth-review/reference/penguin-selection-frames.jpg) · [升等弹板过渡](../../../../.artifacts/hero-growth-review/reference/level-success-frames.jpg) · [升等结果原帧](../../../../.artifacts/hero-growth-review/reference/136.jpg)

育成与技能页复用 `hero_enchant_circle.cfx` 的 Spine 入场、循环与叠加粒子。法阵加色层只累计 RGB，以免离屏立绘出现方形底。打开育成页使用原音 `ui/unit_upgrade/enter`，普通企鹅升级和花升星使用 `ui/hero_grow_02_levelup`。与原录音轨对齐的三个提交点为 02:14.437、02:24.634、02:42.767。

R57 按原片 01:43 的装备页压暗刻印底板，按 02:07.5 的选材画面在立绘前显示经验条和橙色预计升级徽章。左栏分行显示英雄战斗力、属性及刻印。背包材料格按迁移 035 的排序由高至低，升等与升星页右栏沿用原片由低至高的选择顺序。升等页的金色箭头按英雄列表当前顺序切换持有实例，切换成功后清空待投企鹅。信息栏按本项目经验上限与花费规则显示说明。升星中央显示投入量与所需量，材料栏显示投入后的库存和扣量。例如三星满级英雄消耗 12 朵下级花时，中央为 `12/12`，原有 120 朵的材料栏为 `108 (-12)`。02:43.25 的白环使用 Home 包内独立加色材质，在法阵世界中心上方扫白、下方收暗；unit_up.csb 引用的 170×161 金托从选择材料起常驻。02:55 的觉醒星空沿用七组星点发射器，右栏「使用」可在持有觉醒灵药且英雄已六星时一次完成六觉；下层逐阶觉醒按钮保持禁用。成长庇护入口也保持禁用。技能逐阶费用的末条横线位于最后一行下方。[企鹅选材对照](../../../../.artifacts/r57-visual/growth-proof/growth-penguins.jpg) · [花升星对照](../../../../.artifacts/r57-visual/growth-proof/growth-bloom-flash.jpg) · [觉醒对照](../../../../.artifacts/r57-visual/growth-proof/growth-awakening.jpg) · [03:16.5 技能费用对照](../../../../.artifacts/r57-visual/growth-proof/growth-skill-costs.jpg)

01:43 的刻印窗沿用装备页作为底层，关闭后恢复打开它的页签。释放刻印和自身刻印分列展示，锁定的图标与文字按原片压暗。每一行复用装备属性图标，搭配原版等级徽记和角色目录的实际加成。

花升星和两种灵药在确认阶段复用 `PromotionOffering.prefab`。原版 `unit_up.csb` 的花位含 273×275 放射底光、170×161 金框、两条镜像横饰和八颗按各自角度排列的青色晶石。CSB 占位图标为 97.5×97.5 单位；02:38 实际花图在 1200 像素画高中为 173×173，替换时按 104×104 原始布局单位显示。说明文字下方为原素材的半透明黑影。前景 CFX 与图标以同一个花心坐标取景，火花发射器和五层骨骼按同一时钟起播。

花升星的金色五角花托来自 `uieff_char_promotion_star.cfx`。两条镜像金线、中心亮星、光束、波纹与火花随同一个花位显示。服务端确认扣花与金币后，花托金光与英雄身后的原版法阵同步播放。成功音效起点为 02:42.767，原片随后同时显示向外扩张的雕花盘和向内收拢的圆点外轨，约 0.49 秒后二者相接。此处重播法阵原生 intro。circle1 上的 magic_circle2 是雕花盘，circle2 上的 magic_circle1 是带点外轨，按两条原缩放轨同步展开与收拢。相接后保持亮盘直至结果呈现。右上亮纹和下弧渐暗作用于雕花盘与外轨图层；外围扫描、光晕和粒子仍用各自在原图集的颜色。02:43.25 的原片有效画面缩至 1232×600 后，上弧外沿拟合半径为 236.7 像素，R57 同状态为 277.4 像素。成功扫描时仅对法阵做局部缩放、偏移及亮度渐变，关闭后恢复日常循环；人物、金托与界面保持各自锚点。飞翔与觉醒灵药复用花升星的花托和演出。成功音响起后 1.27 秒开始显示结果板，专用淡入为 0.43 秒；两种灵药的花托随结果入场同步退出。企鹅升级等其它结果沿用各自原有时长。先前全材质提亮会抹掉雕花细节；只使用原色时，下盘的实拍亮度又明显高于录像。本轮将局部校色限制在雕纹与圆点轨道，比较同一成功音起点后的实帧。[原片、整体提亮、原色与局部校色](../../../../.artifacts/r58-visual/growth-proof/native-promotion-light-ab.jpg)。星级上限的预览和结果使用服务端配置。

结果标题横光取景自原布局 `dlg_promote_levelup.csb` 和 `dlg_promote_reward_stat.csb` 的 `CENTER/content/n_eff` 节点。在 600 像素高的有效画面中，该节点自上数为 193 像素，原片 02:44.08–02:44.33 的横光也经过第 192–193 行。按画面和颜色轨匹配的原始效果为 `uieff_msgbox_title.cfx`，含青白横光、柔光与三组启用的蓝色星屑。两份原布局只记录空效果节点，未保存指定 CFX 的调用。结果页复用签到和技能成功时的 Canvas 四边形播放器，光效独立于正文淡入，关闭结果或释放窗口时收回。原片成功声后约 1.23 秒开始压暗旧页面。按有效画幅 1232×600 取右上常驻图标与动作前的亮度比，+1.31、+1.35、+1.43 秒的原片数值为 0.72、0.63、0.42，R58 实拍为 0.73、0.63、0.43。原片横光主线位于第 193 行，实拍位于第 192 行，颜色稍偏蓝，粒子分布也有差异。11 月 30 日签包前的最终八项图形验收通过。[横光与星点对照](../../../../.artifacts/r58-visual/growth-proof/growth-result-beam.jpg) · [旧页面遮暗的固定测点](../../../../.artifacts/r58-visual/growth-proof/result-backdrop-luma.jpg) · [结果进入的原片与实拍](../../../../.artifacts/r58-visual/growth-proof/native-result-transition.jpg) · [图形验收回执](../../../../.artifacts/r58-visual/backdrop-light-final-r58.xml) · [花升星原片连续帧](../../../../.artifacts/hero-growth-review/reference/bloom-success-sequence.jpg) · [R56 法阵对照](../../../../.artifacts/hero-growth-review/after/bloom-ring/promotion-ring-comparison.jpg)

觉醒页从原资源 `zodiac2/wnd_*.csb` 读取十二星座各自的六个大节点、六颗路径星与连线坐标。节点图标取当前英雄的元素与技能，改变量取服务器下发的逐阶数据。觉醒灵药一次完成合资格六星英雄的六阶觉醒。用户已确认两种灵药的成功演出沿用花升星，背包和养成页共用花托金光、原声和结果板，分别显示该英雄实际增加的星数或觉醒阶数。技能强化的分阶明细列出每一阶的效果、魔罗戈拉和金币。收到加点成功回包后，所选图标播放源文件 `ui_skill_enchant_eff.cfx` 的青蓝闪光和两组粒子（延时 0、170 毫秒）。技能加点经服务端确认后播放一次项目通用确认音（ui/ok，UiAccept）；按下、拒绝及等待重试期间保持静音。两种灵药演出复用育成星空底，肖像相机按窗口宽高比满屏。网络超时后的原地重试沿用同一操作号，服务端明确拒绝时重读英雄与库存。[觉醒节点原帧](../../../../.artifacts/hero-growth-review/reference/175.jpg) · [技能分阶费用原帧](../../../../.artifacts/hero-growth-review/reference/196.5.jpg) · [与项目界面逐页比对](../../../../.artifacts/hero-growth-review/after/hero-growth-comparison.jpg)

原素材登记在 `Res/Textures/Inventory/Growth/SourceManifest.json`，运行 `.tools/character-assets/Scripts/python.exe Tools/Arena/ImportHeroGrowthArt.py --check` 可核对 PNG；用 Unity 生成器 `ArenaUiBuilder.GenerateGrowthEntryPages` 生成嵌套界面和英雄原画配置。真实本地服务操作用例为 `HeroInventoryOnlineTests.GrowthPagesOpenForTheSameOwnedHeroAndPersistPenguinAndSkillCosts`，截图在隔离账号上采集。原录像来源为用户提供的 2026-11-30 文件，发布日期与播放器倍速未提供。

梅露铃签到按 11 月 29 日录像 00:05–00:20 制作。页面复用原 `calendar.csb` 所指的纸张 `z_merurin_bg`、送货员 `npc1004` 的待机骨骼与通用蓝色按钮。28 个格子是同一 `MerurinAttendanceDay` 的实例，按服务端返回的日期展示盖章、奖励数量及品质底色。按住奖励图标约 0.10 秒显示通用物品说明，松手或移出收起。轻触不打开说明。原录像的账号进度为 2/28，项目展示各自账号进度。[签到日历、确认与复看参考帧](../../../../.artifacts/arena-entry-fix/reference/attendance-ui.jpg)

签到日历和领取事务都从服务端 MySQL 的 `merurin_attendance_reward_config` 和 `merurin_attendance_item_config` 读取。客户端的 MerurinAttendanceArt 只登记已发包的图片，用回执里的图标键选择，缺图时显示补给箱占位。奖励次数和数量仍以服务器回执为准。[配置说明](../../../../Config/Attendance/README.md)

首次领取成功时，在当日奖励格播放原片 00:06.6–00:08 的金色光框和星粒，盖章在原动效第 11 帧显现。同一服务日从活动页复看只显示已有的勾。通用物品说明保留原底图和圆角，在浅色日历上的实例增加遮底。数量改用 TMP 字形距离场的深色描边。签到页打开与关闭由窗口宿主管理。[原版连续帧](../../../../.artifacts/attendance-visual/burst.jpg) · [长按提示原帧](../../../../.artifacts/attendance-visual/holds.jpg) · [动效来源与重导](../../../../Tools/Attendance/README.md)

背包的英雄职业、装备部位各有七个筛选按钮。两排、缺少装备服务时显示的七格，以及神器的八格均嵌套 `BagFilterTab.prefab`。每格在 720 设计高度下为 75 × 58，图标框 33 × 33。英雄和装备从同一位置开始排列，实际切换至骑士职业和头盔部位后，两排七个按钮的边界在 0.05 设计单位内重合。神器页保留原有窄屏整体避让排序按钮的逻辑。[原版两排筛选](../../../../.artifacts/attendance-visual/bag-tabs-ref.jpg) · [玩家点击路径的两种宽度](../../../../.artifacts/r55-verification/bag/toolbar-comparison.png) · [嵌套预制检查](../../../../.artifacts/r55-verification/edit-final.xml)

11 月 29 日使用当日登录日历的 28 天展示夹具，核验领取、长按、松手及同日复看。签到原录像的第 2 格在 00:07.03 产生白心金光，同一画面坐标的原片色值为 RGB(255,255,251)，本轮为 RGB(255,255,255)。在 2464×1200 的同一帧关闭与开启实际 CanvasRenderer，领取格中心区域 140×140 的 19,600 个像素全部增加了 25 级以上的颜色亮度。当天复看不重播。录屏中查看的是强化石，项目截图选用誓约书签。[原片、修改前与修改后](../../../../.artifacts/r55-verification/attendance-comparison.jpg) · [最终取证与用例回执](../../../../.artifacts/r55-verification/play-final-render.xml)

11 月 29 日的受控 PlayMode 通过实际主页按钮、日历预制与送货员待机骨骼核验第 2 天状态、28 格奖励、关闭、同日复看与书签详情。原录像 00:14 的画面按可见的 2464×1200 区域对齐。纸张、送货员上半身取景、日期条、奖励格与确认位置可并列核对。原片有触碰光圈，项目用当前账号的主页作为底层场景。[签到效果和物品详情](../../../../.artifacts/arena-entry-fix/attendance-comparison.jpg) · [PlayMode 回执](../../../../.artifacts/arena-entry-fix/play-final.xml)

11/28主页原素材导航、玩家摘要、未完成灰入口已通过联合Editor中的`HomeNavigationPrefabTests`2项；该组53/53，Play14/14中涵盖独立弹窗父子生命周期。Foundation回调打开资料、召唤、现有模拟竞技场和背包；资料昵称回执即时更新左上卡，无权威Rank/经验不写参考账号数值。更多顶部背包与主入口保持可用，所有未来格子/音乐灰态可点并开公共提示。F11快捷键保留，原版没有的可见大型F11调试板默认隐藏。Native与签名交付另验，自动断言不等于原版视觉通过。[本轮记录](../../../../Docs/Development/HoProfiChReferen9C52.md)

11/28主页资料/公共频道接入进行中：`HomeWindowBinder`保留原构造，新增`ConfigureNavigation(profile,summon,unavailable)`，前两者为`Func<CancellationToken,Task>`，未完提示为`Func<string,CancellationToken,Task>`。`ApplyPlayerHeader(displayName,avatar,frame=null,rank=null,experience=null)`仅接受组合层已加载权威值：昵称/头像立即刷新，空框回原基本金环，未知Rank显示「—」，无经验数据隐藏填充与百分比，不造参考账号Rank4/29.3%。Home不引用PlayerProfile程序集。区分左上账号详情与英雄详情，左上账号块是独立可点区域。

主右侧恢复Episode/支线/战斗/竞技场/召唤/商店六个原布局入口，竞技场接现有模拟战、召唤接现有召唤，其他项置暗但保持可点。展开菜单的三列四行图标、四个底部入口与既有音乐控件也成为真实GameButton；英雄/竞技场/召唤和顶栏背包保留可用，其余以稳定key `home.feature.<id>`回调统一未完提示。键与中文标题集中`HomeFeatureLabels`，不改Arena本地化配置。`HomeMoreMenuBinder.ConfigureNavigation(arena,unavailable,bag=null)`补齐回调；旧构造保留。未完入口本身Silent，由公共提示播放一次反馈，避免叠加两次点击声。原录像灰暗表示该账号未解锁，本项目灰暗表示功能尚未完成；不复制原作Rank/剧情门槛冒充项目进度。

原参考没有大型黑底「全屏(F11)」调试控制，因此主界面默认隐藏该可见按钮；既有displayMode/displayModeLabel绑定仍保留，DesktopDisplayMode自身的F11键盘功能不改，不新增AOT组件。不会用调试板遮挡顶栏币栏，余额由原权威wallet/Mail组合层继续绑定，不绘制录屏固定余额。

所有`DrawHomeTopIcon(chat)`嵌套同一`ChannelChat/Res/Prefab/ChatEntry.prefab`，契约`button`；登录组合层统一扫描绑定，不向Home引入ChannelChat引用。MailEntry继续原嵌套。生成入口`ArenaUiBuilder.BuildHomeNavigationAssets()`只保存HomeWindow/HomeMoreMenu，需先有ChatEntry；主生成器也复用同一方法组。基础头像环与增益符号由`Tools/Profile/ImporHomHeadAsse91FE.py`仅取两张原图，源/输出哈希在`Res/Textures/Header/HeaderSource.json`，没有默认高阶竞技场奖励框或增益次数。

参考已实际查看11/28录屏00:00.5主页和01:10完整抽屉，解析只读`lobby_ui_renew.csb` / `quick_menu_renew.csb` / `top_bar.csb`，源JSON与图录在`.artifacts/home-profile-chat-review/source`及`index.html`。01:07实际是宠物门槛横板，不能把该帧当作抽屉完整状态。当前项目既有音乐条保留置暗入口，新录像01:10未显示该条；它不是本轮原样式完全一致的证据。主背景/角色/装饰仍是当前项目已授权皮肤，不将不同皮肤画面当同源像素比较。未完入口和资料卡在窄窗、1080/4K、热更包中的实际表现尚待统一生成与原生验收；源码不当已分发。

`HomeNavigationPrefabTests`两项覆盖六入口、未知数据、ChatEntry真实嵌套和未完按钮可点。生成器改前实际持久化YAML契约RED（非Unity执行）在`.artifacts/home-profile-chat-review/client-tests/home-static-red.json`，原Home缺10键、More缺25键，进程退出1并保留旧预制哈希。协调者随后实际Unity RED位于`client-tests/panels-editor.xml`：整组17项15过2失败，且两失败仅Home缺feature.episode、More缺feature.guide；不可把该组称全绿。生成后的GREEN、回调行为及视听请以协调者后续实际回执为准。

11/28邮件角标修订后，主页、更多菜单及装备入口的顶栏继续嵌套同一个MailEntry预制，随生成器重建保存；布局与业务无新增分支。角标原字体/切片与本轮实际验证见[邮件UI复核](../../../../Docs/Delivery/MailUiFollowup.md)。

内容43再次保存上述嵌套入口，包含原静态数字图集的初始化特殊字形；TMP描边程序由Foundation显式SVC收集。Home本身没有新增运行时逻辑，实际包效果按43单独复核。

邮件领取后的外部快照校准使用 `HeroInventoryBinder.RefreshExternalAsync`，原页面及 Binder 保持存活；英雄、装备、神器重新读取权威库存，不调用 `OpenAsync` 或重建页面。已有页签、搜索、筛选、排序、实例选择及合法滚动位置保留，原实例不再存在时由原列表逻辑选择可用项。已失效的装备确认报价取消并提示冲突，候选选择仍保留，下一次提交使用新版本。取消沿用调用方与当前页面的联合作用域，旧页面读回不能更新新开页面。

本项受控实测：`MailExternalStateTests` 三项 3 红→3 绿、无跳过，分别覆盖英雄、装备及神器在新增一件库存后的状态；证据 `.artifacts/mail-system-review/tests/external-state-valid-position-red.xml` 与 `external-state-green.xml`。首轮英雄输入超出网格滚动上限，已改用合法 40 单位重验；不将 UGUI 正常夹界记录为产品缺陷。此处为 Editor 数据/状态验收，不替代服务端、原生包或音效验收。

已打开的普通装备强化页同样由当前 Binder 原地刷新：新增材料和金币保留合法已选数量，材料被外部减少时只收缩超出余额的选量。装备目标自身发生变化时丢弃旧报价并提示冲突；已发出而尚无确定回执的强化请求继续保留原 requestId、expectedVersion 与完整配方，外部读回不能重写重试。`MailExternalStateEnhancementTests` 实际 1 红（余额未刷新）/1 保护通过→2 绿；最终与上述三个状态用例联合 5/5、0 跳过，Unity 退出 0，证据 `.artifacts/mail-system-review/tests/external-enhancement-red.xml` 与 `external-five-green.xml`。此处新增材料与金币使用受控快照，真实邮件服务领取和原生结果另由最终集成验收确认。

2026-11-26装备复核：英雄白色最终面板右侧显示当前六件装备、套装及神器形成的橙色总增加，替换/卸装/切换角色均从当前快照重算；零值隐藏。神器读失败或模板未知时攻/血总增加隐藏，白色攻/血仍保留既有装备-only回退，不能视为完整已确认值。管理候选卡固定480×864、已穿详情固定585×900设计单位；整页安全适配统一等比，不分别拉伸卡片。通用规则已同步。

管理换装提交前横板改为项目CP的前/后值与增减，保留转移、替换及套装说明；神器星级/等级必须来自已加载实例，未知显示「—」。计算与原版绝对值的区别见[CP规则](../../../../Docs/Development/CombatPower.md)。普通强化副属性与分数相对页面打开时累计显示增加，已知强化次数标橙色(N)，旧未知不猜；原曲线横扫1.0333秒后及窗口关闭均清理。普通/神器强化入口复用Common样式，自动登记恢复原素材实黑板与金棕选中。

当前源码25项Edit、11项联合图形/真实强化及另5项管理实服回归通过；原生和签名交付状态见[本轮验收](../../../../Docs/Delivery/EquipmentFollowup.md)，不以Editor结论代替已分发。

普通强化已随本机Windows0.1.26/R36交付，1920×1080与3840×2160原生真实选材、仅经验、+3/+15及返回通过；完整原特效与实际听感仍有限制。[包、原版/前后对照及缺口](../../../../Docs/Delivery/EquipmentEnhancement.md)

普通装备新增源素材强化页 `EquipmentEnhancement` / `EquipmentEnhancementBinder`，由装备协调器从背包、已穿详情和单槽以独立Scope打开。预览、数量/自动登记、权威回执、仅经验、橙/红角标与返回分开处理，未决请求跨窗口保留，关闭取消网络并渐出声音。[规则、来源、实际检查及精度边界](../../../../Docs/Development/EquipmentEnhancement.md)。魔控灰色入口、白绿和旧GM曲线不当作已实现强化。编辑入口为同名生成器与 `Tools/Arena/ImporEquiEnhancAC032.py`。

11 月 24–25 日按授权原素材重新复核普通装备、管理页、神器与英雄阴影。普通已穿详情恢复品质纹理和原框完整收口；管理使用原蓝色面板、七列目录、六槽、筛选框和横幅确认；神器移除覆盖源梯度的实色层并恢复原卡框、卷草、进度槽和竖饰。共享横卡字号和长文滚动分别核验。英雄阴影沿用源图、源节点范围及引擎旋转转换，搜索恢复黑金框和白输入，蓝底筛选恢复新版原图。[来源、图录与未完成边界](../../../../Docs/Development/UiMaterialReference.md)

源材质中的淡白条与黑阴影不能直接沿用 Cocos 的 alpha 到 Unity Linear：管理页在表现层换算 tint/coverage；英雄阴影的用途副本将源节点透明度合入 alpha 后按黑色透射率转换，源 RGB 与共享原图保持。记录位于 Inventory 的 `material-restoration-source.json`、Equipment/Management 与 ArtifactRestore 各自的来源清单。

装备管理补齐主、副属性选择，套装与属性组合筛选使用实际库存。左右面板持续显示当前与候选数值，候选选择只更新本地预览，确认时按库存版本提交原有装备事务。取消保持库存版本不变，提交后留在管理页。英雄搜索和筛选使用独立弹层，已穿普通装备和神器详情单独控制文字区、操作区和宽窄屏留白。[复核依据和验收](../../../../Docs/Delivery/EquipBattleRevieD89B.md)

主页复用召唤首屏资源。伊赛丽亚技能播放器现由 Summon 管理，入口地址继续使用 `summon/iseria-skill`。[召唤模块](../Summon/README.md)

大厅背景、常用入口和部分背包图标在 Windows 上按 PNG 的原尺寸和颜色导入。小尺寸源图的可用细节仍由原图决定。[签名包像素对照](../../../../Docs/Delivery/ClientImageQuality.md)

英雄头像、已穿神器及神器清单以图框底部水平中点为星排中心。物品复用时按实际可见星数重新布局，清除上一个物品的星数和偏移。[星排实机对照](../../../../Docs/Delivery/CenteredStars.md)

大厅动态壁纸的纹理尺寸跟随实际屏幕像素，缩放窗口时保留角色取景。[大厅清晰度对照](../../../../Docs/Delivery/LobbyClarity.md)

快捷菜单、打开背包、英雄入场和页面返回使用录屏对应的声音。普通装备按六个槽位发声，神器、解除与锁独立取样，配戴音由服务端成功回包触发。[操作时间与原音依据](../../../../Docs/Delivery/InventoryAudio.md)

英雄列表与竞技场选人目录通过同一滚动组件播放跨卡声。[英雄页录屏与原声匹配](../../../../Docs/Development/RosterScrollAudio.md)

英雄详情六个普通装备槽、背包英雄行和管理页的当前／预览均嵌套同一个 EquipmentItemCard。绑定读取服务端快照里的品质、物品等级、强化等级、套装和主属性。英雄行保留卡底主属性，方形装备位收起这一行。卸下会清除物品数据，恢复原槽位符号。

神器背包以两列显示 ArtifactInventoryCard；英雄配戴页复用横卡并排成单列。横卡分别显示六边形徽章、横幅、星数、所属职业、技能等级、突破进度及有值时的强化红标和佩戴者。背包容量与配戴页都读取同一份神器快照；点击容量显示 400 格上限提示。英雄已穿详情和全页配戴按不同入口管理返回。录屏时间点、项目用值与待对照页面见[界面参考](../../../../Docs/Development/EquipmentUiReference.md#已穿装备与神器入口复核)。

单槽「配戴」和已穿装备详情使用 `Res/Materials/EquipmentDetailText.mat` 控制小字号笔画边缘。物品名、品质和装备分数采用常规字重，主属性及操作按钮加粗，套装行只强调套装名。同页装备卡的金色等级沿用卡片自己的材质。[原帧与客户端文字对照](../../../../Docs/Development/EquipmentUiReference.md#配戴页文字与物品等级的清晰度)

背包和管理的单件详情、英雄单槽的左右比较及已穿详情都显示装备描述和金色装备分数。描述由物品模板决定，分数由共享规则按当前主副属性计算。切换候选时只更新对应物品，不额外请求库存。[单槽录屏与复拍](../../../../Docs/Development/EquipmentUiReference.md)

英雄页与竞技场的角色列表在卡片底板上共用一份投影设置。阴影沿上层卡片底缘落到下一张卡片，字号、点击区域和行距由预制及滚动组件管理。[重叠区渲染对照](../../../../Docs/Delivery/BattleAndSummonR23.md)

神器背包默认按级别展示双列横卡。同星级维持服务端快照中的获取顺序，强化等级不会改变同星级内的默认次序。开启「缩小画面」后改为三列。双列横卡的等级分色、星列与选中框在复用时随显示模式恢复。不限职业的神器不显示职业标记。右侧以选中神器的竖卡铺底，显示神器技能、背景、攻击、生命和突破进度。未配戴时保留灰色的「解除配戴」和「更换」。未接入回收站左侧的闪电盾功能。筛选器的「查看成长加成神器」在当前仅有战斗类神器的配置下会得到空结果。

可直接出售一件神器，或进入「整理」逐件勾选。自动选择仅处理当前筛选结果，按星级和强化区间同时匹配，默认选取未强化的 1 至 2 星。锁定和配戴中的实例不能出售，重置清空勾选。确认框展示件数、金币和知识粉末，长按奖励可查看详情。售价取共享神器配置，录像中的数额仅作界面参考。单件沿用实例出售接口，整理使用 `POST /api/inventory/artifacts/sell`，一次提交不超过 400 个实例编号。取消预览不提交，确认后以服务端返回的库存和余额为准。

旧背包预制可用 `ArenaUiBuilder.UpdateArtifactSaleTools` 增量补齐工具条、奖励与详情底图。已有工具条的预制也可运行该方法更新自动选择菜单。圆角金边、黑底和外部阴影共用 `BoxBlackGold` 九宫格，点击区域只覆盖菜单本体。竖线两端镜像使用 `Bar4` 的三角端饰，端饰不拦截点击。回归用例在 `HeroInventoryOnlineTests.ArtifactMaterials.cs` 中，使用本地模拟快照覆盖单件预览、批量选择、奖励长按和撤销。早期效果图见[界面复核](../../../../Docs/Delivery/HomeAndArenaUi.md)。

复核 `2026-12-19 15-20-40.mp4` 的 01:43 至 02:21 时，可设置 `ASTRAL_INVENTORY_CAPTURE_DIR`，运行 `HeroInventoryOnlineTests.ArtifactBagReferenceSequenceKeepsGradeTiesInInventoryOrder`。用例按绿林图腾、参天斧、恶魔烙印、两件迷惑之蛋的顺序构造本地快照。输出 `artifact-ref-秒数.png`，尺寸为 2348×1320。105、109 秒看选中详情，116、119 秒看单件出售与粉末长按，125 秒看级别筛选，129、133 秒看自动选择和规则，141 秒看批量确认。容量计数和售价按项目数据核对。录屏的首次获得标记、账号余额及点击光效不作为数值依据。

主页启动场景的本机游戏服务默认为 `http://localhost:7728`。需要切换测试服时，在启动进程前设置 `ASTRAL_FOUNDATION_URL`。

`Scenes/GameHome.unity` 是游戏首场景。开发入口为 Unity 的 **Tools → 游戏主页 → 打开启动场景**。启动入口先登录并选服，校验并加载内容后，还需点击活动标题页进入主页；详见[游戏入口、账号与更新](../../../../Docs/Development/GameEntry.md)。主页按地址 `home/main` 显示 HomeWindow；点竞技场模拟战打开 Arena 模块。旧 FoundationDemo 场景继续用于 Echo 和启动诊断。

`HomeWindow : UIBaseView` 和 `HomeWindowBinder` 分离组件与导航。主页使用原版 `bgpack/lobby_bg3.png` 和夏日夏绿蒂 c5009 的 Spine 3.8.99 立绘，来源见 `Res/Textures/SourceManifest.json`。预制体沿安全区锚定，采用高度匹配的 CanvasScaler。退出主页会回收立绘 Camera、RenderTexture 和 Spine 实例。

2026-12-06 用户截图所示的鱼形武器尖端在 `C5009` 的 `fish_03` 原块内完整。对当前 `normal/idle` 按 60 Hz 采样，网格 X 范围为 −5.044 至 5.799，旧 1:1 立绘相机只覆盖 ±3.10，左侧 277 个采样时点越过旧范围。主页打开时由现有 `AspectRatioFitter` 把立绘横向扩到舞台可见宽度，离屏相机按同一宽高比输出。立绘中心、纵向尺度及 RenderTexture 生命周期沿用原值，超出设备纹理限制时两个轴按同一比例降采样。2026-11-17 原版 00:00–00:06 为同一夏日夏绿蒂，但未出现截图中鱼形武器相位，无法逐帧对照原版裁切。[原图块](../../../../.artifacts/TieriaFormation/FishAtlas.png) · [原版抽帧](../../../../.artifacts/TieriaFormation/HomeOriginal.jpg) · [骨骼采样](../../../../.artifacts/TieriaFormation/Home.log)

同一 1920×1080 构图下，待机 6.50 秒时鱼形武器全不透明。以实际 Spine 网格和图集单独投影武器，旧方形边界裁掉鱼嘴，新范围恢复 7,754 个武器像素。Unity PlayMode 已通过 1080p、4K、4:3、宽屏和返回原尺寸的投影及资源释放检查，首轮画面停在武器几乎透明的 8.65 秒。[修前投影](../../../../.artifacts/TieriaFormation/FishProjectionBefore650.png) · [修后投影](../../../../.artifacts/TieriaFormation/FishProjectionAfter650.png) · [PlayMode 结果](../../../../.artifacts/DecReview/UnityPlay/First.xml)

主页右上「更多」打开快捷浮层，点击「英雄」进入英雄详情及可展开的持有列表。右上「背包」按英雄分行展示等级、星级、六件装备与神器。普通装备和神器分页分别显示账户在当前区服的实例及容量。[账号与英雄背包](../../../../Docs/Plans/HeroInventory.md)

更多抽屉、英雄详情和背包按原始布局文件复建。英雄背包使用原版装备、神器和专属装备槽，详情显示由已有成长曲线计算的基础属性。未接入的物品页保留原版空面板。

英雄详情右栏与 RTA 共用焦点、卡片尺寸、间距和右侧裁切。选中第三名或更后的英雄时，上方保留两张前序卡的名字。三人库存滑到末项仍能看到全部三张，最近的卡绘制在前。滚轮、拖拽松手或直接点卡都能切换到对应持有实例，同一角色的多份副本可分别查看。[原版画面及复现](../../../../Docs/Development/ArenaDraft.md#角色滑条与引导光复核)

英雄详情的六个普通装备栏和神器栏是预制中的 `EquipmentSlot` 实例，按服务器回执更新物品图及强化角标。英雄、装备及神器在登录时读取，跨页和战斗返回继续复用。列表姓名沿用原布局的常规字重，等级使用原数字和 MAX 图。中央立绘依源骨骼原点与 720 高参考画布构图。[窗口、缩放和数据复核](../../../../Docs/Delivery/HerLayoANavigati174A.md)

普通装备背包提供部位筛选、装备等级排序、物品详情及佩戴者选择。英雄详情点空槽进入单槽「配戴」，点已穿槽先显示单件详情，可更换或解除配戴。单槽配戴页并排显示当前与候选装备，候选列表位于右侧。同模板英雄按实例区分。训练服的免费穿脱收到服务端回执后返回英雄页。转移其他英雄已穿物品时显示原佩戴者，库存冲突要求重新选择。同一份装备快照驱动背包、配戴和英雄面板。[装备系统方案](../../../../Docs/Plans/EquipmentSystem.md) · [各入口原版画面](../../../../Docs/Development/EquipmentUiReference.md)

固定面板及六槽点击区域由 `HeroInventory.prefab` 持有，单槽页嵌套 `SingleSlotEquipment.prefab`。装备卡与属性行使用 Common 的 `EquipmentItemCard.prefab` 和 `EquipmentStatRow.prefab`，绑定类在 Home 程序集，各页面传入实例、数值及图标。修改生成器后可单独运行 **Tools → 游戏主页 → 更新英雄背包装备界面**。训练装备的词条、等级、品质和套装以库存实例为准。两把训练武器使用各自的物品图。[背包素材与校验值](Res/Textures/Inventory/SourceManifest.json)

背包物品、箱子与道具的网格共用 `EquipmentItemCard.prefab` 的页脚。显示堆叠数量时由 `EquipmentItemCardBinder.SetQuantity` 隐藏整个属性图标节点，数字独占居中的布局行。装备有主属性图标时，同一布局将图标和数值作为一组居中。11 月 30 日录像 01:02.7 可对照飞翔灵药下方数量，00:46 可对照选人头像下方的星级。


「管理装备」按英雄保存当前窗口的六个部位选择。点击部位或右侧标签查看候选，再次点击选中装备或当前已穿装备可撤销该部位。切换部位、排序、筛选和取消确认都保留预览，清除预览和关闭管理页清空选择。原有单部位配戴、卸下和背包操作继续独立提交。单槽判断确认窗是否打开以面板交互状态为准，避免淡出时吞掉下一次操作。

战斗力、属性和已激活套装按完整预览计算。当前英雄的神器进度无法确认时战斗力显示破折号。管理页可打开当前候选的强化界面。推荐按未穿戴装备的装备分数补齐未手选的部位，已有装备只推荐分数更高的候选，不自动提交，也不保证套装搭配或战斗力最优。确认窗列出更换部位、战斗力与转移影响。多件共用一次库存版本检查和一次确认，库存冲突后重新选择。

业务程序集由 Foundation 热更清单登记。稳定启动契约和立绘桥改动需要新母包。 [操作与验收](../../../../Docs/Development/ArenaLobby.md)

主页入口显示“竞技场”，直接打开模拟战目录。舞台沿用原背景和原版贴纸资源。页面切换交给 `WindowCoordinator`，点击泛光和普通音效由启动 Canvas 负责。

Windows 独立客户端默认可缩放窗口，主页右上角按钮或 F11 切换无边框全屏。切回时恢复本次运行记住的窗口尺寸，Android 和 Unity 编辑器的主页隐藏该入口。

主页根 Canvas 集中配置普通／确认／关闭、返回／取消和禁止触发三类音色。点击细环与粒子由同一反馈池复用。页面在校验失败时可显示 Common 底栏提示。

召唤演出资源类型保存在 Windows 0.1.19 母包已登记的 Home 程序集。概率 UP 的海报、技能画面与返回立绘由 `SummonSkillLoop` 管理。伊赛丽亚立绘先展示 3.25 秒，再淡出并播放 S3。收尾时立绘盖回战场，随后恢复海报及右侧神器。

更多菜单六个主入口按 quick_menu_renew.csb 的右侧锚点、原字号 50 和独立缩放渲染。Episode 使用 0.57，其余五项使用 0.47。每个主标题有右下偏移的低透明装饰字，中文底板按 2026-11-17 22:21 录屏 00:05 的 720 高画面校正。伊赛丽亚 S3 预览的唯一敌方使用原版冰史莱姆模型。
在 1478×720 实机图和去掉左黑边的录屏帧中，六项主标题的可见白字边缘误差为水平 0–3 像素、垂直 0–1 像素。对照图位于 .artifacts/summon-revision/verified/more-links-comparison.png。

英雄背包按账号拥有的实例显示，角色图像与模型由 `HomeHeroArt` 按模板 ID 查找。战斗目录每次扩充后同步生成这份资源，包含当前目录英雄的卡图、骨骼立绘和战斗模型。十名新增英雄的中文获得台词、简介、故事及日语 CV 显示条目随资源同步；召唤可用模板以服务端卡池清单为准。[角色目录验收](../../../../Docs/Delivery/Roster3140Assets.md#主页与竞技场目录)

英雄目录更新至 50 人。第 41–50 位通过真实英雄背包及详情立绘测试，账号拥有实例、模板 ID 和对应卡图继续分别管理。[第 41–50 名角色验收](../../../../Docs/Delivery/Roster4150Assets.md)

英雄目录覆盖 60 名普通英雄。主页资源生成器从角色目录的 battleSkeletonAddress 选择基础模型；塔玛林尔同目录的偶像骨骼随变身演出载入，英雄详情默认展示普通形态。新增十人的中文台词及日语 CV 与卡面一并登记。 [第 51–60 名角色资源与验收](../../../../Docs/Delivery/Roster5160Assets.md)

## 主页右侧渐变复核（11/28）

实际对照用户新录屏00:00.500与 `editor-social-final/01-home.png`，当前主页右侧灰幕过宽、覆盖到中央人物。根因是生成器把未被本次原布局引用的 `renew_glow_quick_2.png`（129×72缩略图）放大到1000×720设计范围，并以右上角pivot(1,1)整张放进屏内。原 `lobby_ui_renew.csb` 右侧接入 `quick_menu_renew.csb`；该布局 `Layer/n_quick_menu/notch_grow2/grow2` 使用完整 `renew_glow_quick.png`（1000×720）、source中心x38.516/y360、anchor(.5,.5)、白色/opacity255。收起时应以屏右为中心参考，只露出461.484源像素；1080设计下可见692.226宽，在1920帧中从x1227.774开始，而旧错误层从x420开始洗灰人物。抽屉是同组左移377后的已有位置，保持其展开布局。

第一步更正 `ArenaUiBuilder.HomeMoreLayout.cs` 的主主页背景helper，复用完整原PNG，修前后由实际Editor截图确认中央洗灰消失；原PNG与GUID保持，抽屉原布局保持。原00:00.500与新图都能看到距右边约39px（1200高原图）/35px（1080高项目图）的竖线菱星，和源x438及收起坐标相符，右侧暗底确实用于收起主页，不能整层删除。录屏角色皮肤和项目背景不同，不把不同底色的截图RGB直接当同场景对照。

第二步针对实际复拍仍偏灰的右侧暗底，引入唯一用途副本 `Res/Textures/Inventory/More/RenGlQuCollapLin3D9A.png`，仅收起主页引用；展开抽屉仍引用未经修改的 `renew_glow_quick.png`。编辑入口 `Tools/Home/ImpHNavigatCover48AE.py` 只换算alpha，1000×720尺寸、全部RGB、原PNG/GUID及几何不变，sprite以sRGB RGB、RGBA32无压缩导入。可见范围是461.484源像素；mask精确定义为x<462、0<a<255、R≤G≤B，权重 `(1-smoothstep(76,112,B))*(1-smoothstep(30,48,B-R))`。76/30是已核实蓝灰暗底的亮度/色差上界，连续衰减到112/48以保护亮灰装饰核心和彩色内容，避免硬palette阈值制造轮廓；x462以外完全保留。暗底按灰值 `g=(R+G+B)/(3*255)`，使用与Chat同式 `aLinear=(1-sRGBtoLinear(1-a+a*g))/(1-sRGBtoLinear(g))`，再按权重和原alpha插值。该标定匹配白底参考的中性对比度，不宣称所有彩色背景的混合数学完全等价。

源(350,360)的alpha164→214，白底原sRGB合成114.153/116.725/119.941，旧Linear163.393/163.854/164.499，新Linear116.292/117.216/118.497；(430,544)的alpha226→245，原66.224/74.200/84.835、旧102.500/105.630/110.612、新70.123/75.348/83.220。装饰核心(438,544)的132/138/145/241完整保留，全部720000个RGB保持，317618个像素只增加暗底alpha，没有清除像素。实际查看白底三列、mask和alpha差图未见新的硬轮廓；源相邻RGBA变化≤2/255的边上，校正量相邻变化最大3/255。最大的55/255位于源横装饰本身的RGB35/37/42→101/102/106跳变，不把既有装饰边认作新轮廓。

第一次修改前真实Prefab静态合同8项4过4失败（sprite、原像素尺寸、中心位置、pivot），证明在 `before-contract.json`；首次几何修后Editor图 `after-1080/01-home.png` 保留为第二步修前。第二步先实际执行专用源像素回归RED2/2（164≠214、226≠245），再实现并执行 `Tools/Home/test_home_navigation_coverage.py`，覆盖两个白底数值、原图/抽屉不变、全部RGB/透明/屏外像素不变及连续边界。回执 `coverage-red.log` / `coverage-green.log`，用途导入器 `--evidence-dir .artifacts/home-social-visual-fix/coverage-purpose-01` 生成可打开的 `white-reference-comparison.png`、`coverage-mask.png`、`alpha-difference-x4.png` 和 `coverage-audit.json`。来源清单 `source-manifest.json` 的 `collapsedLobbyNavigation.coverageVariant` 记录hash、公式、mask和两点值。

第二步修改后的Unity重生成/实际复拍及Native尚待协调者执行；静态像素通过不等于Unity或Native视觉通过。重新生成后用 `verify-home-source.py --receipt .artifacts/home-social-visual-fix/after-coverage-contract.json` 检查实际预制引用、坐标及原图完整性，再查看同背景项目修前后和原版右侧。未改任何音效，本项声音不适用。

## 第 61–70 名普通角色

第 61–70 名的普通立绘、战斗模型、头像、选人图及简中语音演员/获得文案均加入详情资料。持有列表的 PlayMode 用例覆盖本批十人与前两批角色，按名字搜索、点击实际详情并检查立绘 RenderTexture。这些模板的持有实例仍由服务端快照决定。 [本批来源与验收](../../../../Docs/Delivery/Roster6170Assets.md)

### R47召唤演出追加

既有Home程序集的SummonPresentation承载原星星CFX与粒子；新增内部SummonParticles复用BattleHudParticles的源参数解释逻辑，暂不改Common/AOT或原BattleScene。普通五星英雄/神器为金星，五星光暗英雄为紫星且十连优先级更高。源文件及边界见Summon README；本轮用户免回归，未录制/观看修改后的连续过程。
11/28召唤获得小人改用原character_small末态绝对位置与模型shadow地面锚点；尺寸仅初始化一次，idle时不再按动态mesh.bounds重推脚底。仅SummonPresentation调用受影响，不改共用HeroRosterPortrait默认取景。按用户要求免回归。

## 通用英雄和神器资料

Home/Res/Prefab/HeroInformation.prefab 和 ArtifactInformation.prefab 是只读模板信息窗。通过目录地址 home/hero-information 和 home/artifact-information 加载。查看其他玩家抽到的物品时无需拥有实例，窗口也不修改查看者的库存。HeroInformationBinder 使用 HomeHeroArt（成长、属性、职业、星座、立绘和技能），技能图标可打开已有技能说明预制。ArtifactInformationBinder 使用 ArtifactArtCatalog 的模板基础属性、技能及全幅原画，提供技能与背景故事页签。当前英雄窗复用原银色双层框及 cm_preview_bg；神器窗复用原九宫格渐变框、装饰、职业徽章、等级数字和五段突破槽。英雄位置型刻印及每级数值来自 Configs/hero-catalog-imprints.json，覆盖全部 70 名实装角色。刻印查阅与技能强化说明均复用通用信息弹板。神器大图提供旋转、拖动、缩放和双击复位；输入手势与背包内神器画廊共用 ArtifactPaintingGestures。来源及当前核验状态见 Docs/Development/ChanSumAnnouncem7903.md。

神器技能说明按配置模板标明可成长的数值，并以金色显示。固定触发条件、回合数和背景故事保留正文颜色。跨品质的成长数值由共享 ArtifactTemplate 格式化。

公开英雄资料采用角色对应的燃魂标记、独立强化行及多份右侧状态条。英雄名字、属性短标、等级及上限按 11.4 秒画面区分字重与明度。OwnedHeroStats 为角色页和竞技场编队共用成长基础属性，为更换装备战力预览和竞技场共用装备及套装、神器成长和战力计算。
英雄详情右侧目录和普通竞技场编队、模拟战选人使用同一嵌套资源 `Common/Res/Prefab/HeroRosterCard.prefab`。英雄页仍显示持有英雄的等级、元素和星数，延续原有焦点预览与左右展开操作。公用层的生成入口与依赖见 [Common 模块](../../Common/README.md)。

R52 final-edit.xml 的 RosterPowerIncludesOwnedLevelGearSetAndArtifactExactlyOnce 实测通过，覆盖同角色升等、四件速度套、神器攻血与战力系数。

竞技场守方头像和编队角色详情沿用 `home/hero-information`，调用方可以传入该角色实际等级。频道播报查看未获得英雄时仍读取模板初始等级。等级上限继续按星级显示。

英雄目录搜索弹窗使用嵌套预制 `Common/Res/Prefab/HeroSearchPanel.prefab`（GUID `8c55ed311f216ca4e9a93b2285e571fa`）。英雄目录、竞技场和副本编队共用输入栏、清除、确认和遮挡点击区域，编队按录屏覆盖弹板位置与尺寸；稳定加载地址不随物理归属改变。

### 背包、图鉴与签到的弹板交互

两种灵药的下摆遮色沿用 CSB 的两层蓝色渐变。12 月 1 日 03:22 的伊赛丽亚实拍中，固定亮衣采样区的中位 RGB 是 (171,171,178)，原片是 (113,134,152)。用原贴图的透明度计算，Linear 合成预测 (171,171,177)，按 sRGB 合成预测 (116,132,155)。赛西莉亚相同采样区的原片为 (74,54,84)，两种预测分别为 (108,55,87) 和 (75,54,87)。两药共用的人物材质据此按 sRGB 计算原前景，并补偿随后两层 UGUI 的线性叠色。实时候选立绘与静态备用图分别处理预乘和普通透明通道。[两位英雄取样与混合预测](../../../../.artifacts/r59-avatar/potion-gamma-model.json)

03:43 重新打开两个实际选人窗口，取整块下摆 x=1044–1088、y=891–934。伊赛丽亚的中位 RGB 从 (166,165,172) 到 (110,127,150)，原片为 (107,126,146)。赛西莉亚从 (88,46,79) 到 (65,44,77)，原片为 (63,45,75)。人物外左下星云区域的修前与修后像素一致。原片与测试角色的待机姿势、战斗力和觉醒进度有差异。[赛西莉亚三帧对照](../../../../.artifacts/r59-avatar/potion-gamma-actual-ascend.jpg) · [伊赛丽亚三帧对照](../../../../.artifacts/r59-avatar/potion-gamma-actual-awaken.jpg) · [完整帧与测量](../../../../.artifacts/r59-avatar/potion-gamma-actual.json)

11 月 30 日录像 00:46、01:10 的飞翔与觉醒灵药共用 `unit_max_level_upgrad.csb`。其 `n_hero_detail/bg_Panel` 的底层是 `img/base_mystic.png`（681×478，白色），上层是 `img/vignetting.png`（680×472，黑色）。二者共用 680×470 左下原点并受同框裁切。`base_mystic` 原图中蓝绿色光斑、横向暗带可在两药实机帧直接辨认。R58 把训练页的 `base_unit_blue` 用到了选人窗口，候选构建已改为这两层，继续复用原有暗角精灵，保留右侧羽化。源图哈希记录在 `Res/Textures/Inventory/Growth/SourceManifest.json`。[原片、修前与两张原素材](../../../../.artifacts/r59-avatar/potion-backdrop-sources.jpg)

原布局另外在人物下方叠三层侧光，在人物上方叠七层渐变，下面两条蓝色渐变横跨立绘及战力栏。只恢复星云和九切暗角时，边缘已出现相同光斑，角色衣服下摆和底边仍过亮。12 月 1 日 02:59 的 22 项 PlayMode 通过未覆盖该处像素；保留这轮画面供复核。表现层按原节点层次、翻转、颜色和透明度复用 `_grow_small`、`_grow_white`、`_grow` 的原始精灵。侧边和下方渐变读取原 `_grow_s_white` 的透明通道，侧边的纹理左转 90° 后跟随界面宽高拉伸；行动顺序栏中同名的纹理另有透明度校正。[恢复星云后、补渐变前的实拍](../../../../.artifacts/r59-avatar/potion-sky-mystic-only.jpg)

飞翔和觉醒灵药共用选人面板，三颗技能与通用英雄信息面板均嵌套 `HeroSkillButton.prefab`。选人实例可设置技能槽尺寸和燃魂角标位置。战斗力使用原布局 `unit_max_level_upgrad` 对应的 Dinmed 数字，数字右对齐，数值变化时交叉剑图标跟随整组移动。11 月 30 日录像 00:46 和 01:10 的有效画幅为 2464×1200，前者战力为 2,912，后者为 121,072。两帧白字的右缘都在 x=767。企鹅、花及两种灵药共用成长结果条，标题采用独立的强调材质，水平边缘在 Linear 画布单独校正亮度。[两种灵药逐项测量](../../../../.artifacts/r59-potion-review/measured-revision.json) · [标题和双边框对照](../../../../.artifacts/r59-potion-review/compare-result.png)

12 月 1 日 02:59 的 R59 编辑器实拍中，同英雄飞翔灵药三个技能图标的测得边缘与原片相差 0–1 像素。战力尾数 2 的范围为 x=748–767、y=891–924，和原片一致；白色笔画覆盖 339 像素，原片 360，R58 为 272。「升级成功」白色笔画原片 4,298、R58 为 3,032、本次 4,092。结果条上下主边各有 7 行达到亮度 60，原片各 6 行；本次最高亮度为 79 和 85，原片约 71。测试账号的对应角色与原片战力不同。03:22 在服务端给伊赛丽亚实际强化后复测，觉醒药选人显示 +4/+2/+3，切至零强化的拉斯后角标立即收起，迅速切回仍显示伊赛丽亚的阶数。第一颗橙色底板相对原片向右约 3 像素、上缘高约 2 像素。测试还覆盖飞翔药的零强化赛西莉亚。两类药按当前选中实例请求成长数据，关闭或换人会取消未完成的读取，同一选中角色重复绘制复用先前的结果。[已强化夹具与 UI 回执](../../../../.artifacts/r59-potion-review/final-visual-core.xml) · [飞翔灵药](../../../../.artifacts/r59-potion-review/compare-ascend.png) · [觉醒灵药](../../../../.artifacts/r59-potion-review/compare-awaken.png) · [图形测试回执](../../../../.artifacts/r59-potion-review/reviewed-visual-core.xml)

英雄图鉴、背包用药选人和战斗技能均通过 `InspectionPanel` 展示长按提示。签到道具同样在长按时打开、松手后淡出。刻印说明在运行时保护整板的按压亮度；装备/神器确认、筛选、数量、容量、原画与菜单抽屉共用页面的 `UIPanelBase.Panels`。抽屉保留水平移动，原画保留旋转与手势。从背包打开神器原画时，原画在物品列表上方淡入。返回时父容器等原画完成淡出才收起，中途重新打开会取消之前的收起操作。整个窗口已经由外层容器渐变时，子内容只增加自身单独打开的弹层。

12 月 1 日 03:22 的升星采样在成功音后 1.352 秒测到遮罩透明度 0.513，低于按原片设定的 0.55 下限。原实现把花托重播初始化算在 1230 毫秒等待之前，并从遮罩启动那帧重新算 40 毫秒。花与两种灵药现共用成功音起点，背景按 +1.230 秒的录制曲线入场，正文按 +1.270 秒开始 0.43 秒淡入。验收在断言前保存每个时间点的实测时刻、两层透明度和实帧，以便保留偶发偏差。[本次修正前回执](../../../../.artifacts/r59-potion-review/before-cue-timeline.xml)

03:37 的升星与战斗长按两项图形测试通过。升星 +1.352 秒目标的实际取样为 +1.355 秒，遮罩 alpha 为 0.6479，结果正文为 0.0974。原片与本次实拍的右上白色图标相对初始亮度分别为 0.629 与 0.632，左上返回键为 0.635 与 0.650。+1.731 秒正文已完全显示，右上图标为 0.189，仍高于原片 +1.723 秒的 0.116。[两项验收回执](../../../../.artifacts/r59-potion-review/timeline-and-hold-regression.xml) · [同位置逐帧对照](../../../../.artifacts/r59-potion-review/cue-phase-0337/fixed-glyph-luma.jpg) · [实际采样记录](../../../../.artifacts/r59-potion-review/cue-phase-0337/09-result-times.csv)

12 月 1 日英雄概览按 11 月 30 日录像 01:54 对照了原版莉莉贝及 R58 拉斯的同幅图。使用实际英雄属性、刻印阵型与技能灵魂燃烧字段，等级数字采用原版 `hero_lv` 图片，上限与斜线按原版 `unit_detail.csb` 亮度 191/255 显示。只有服务端返回该实例的成长状态才显示上限。动作圆板和技能按钮嵌套公共预制，尚未实现的代表英雄、收藏、锁定、分享仅显示灰色图标。11 月 30 日录像版本号、播放倍速未核实。[原片](../../../../.artifacts/r59-avatar/orig-overview-whole.png) · [R58](../../../../.artifacts/r59-avatar/r58-overview-whole.png)

## 实际首次开窗音频回归

RewardNoticeLife首次实际注册表开窗先前acquired0：声音在OpenScoped前播放，AudioSource所属root尚inactive而被UiAudioPlayback正确拒绝；已将播放挪到OpenScoped之后。两个关闭入口使用BindBack保留退场时的绑定，scope释放后仍终止尾音。本轮ReplayUiFinal已取得该控件生命周期通过；字段/图形与声音触发不等于原声实际听验。

同类问题在签到真实Binder.Open重新出现：独立BeginAudio的activeSource用例虽然通过，调用者却在view.Show之前播音。新增FirstInactiveCalendarOpenPlaysGreetingAndNewClaimAddsOnlyOneCue直接用真实UIViewRegistry/生成预制/真实Binder，AttendanceOpenRed/PlayMode.xml实际首次问候预期1、实际0，之后才将BeginAudio移到Show之后。该用例输出merurin-unclaimed/merurin-claim两图，用内存calendar display fixture，不写真实服务/不自行发奖，真实clip被mute只验证问候/领取cue次数及scope释放；不得写成已完成听感验收。

修后UiCaptureRound2/PlayMode.xml中该实际首次开窗回归通过，CalendarReceipt记录问候1、新领取cue1、释放3、真实服务写入0。13:54两张新图已实际查看：未领取图可核稳定布局，领取图处于强闪光过程，不能代替特效结束后勾选状态。该联合运行整体50项40过7失败3跳过，其它失败仍由协调者分别处理，不能用本项通过替代总体结果。

14:24新增merurin-claimed-stable实拍已实际查看，领取特效结束后1/2/3日勾选及3/28可见，没有残留光块；仍是同一内存显示夹具、真实写入0、mute而非听验。成长结果背景另改为共用ResultBannerArt原PNG合成，外框491高及内裁473高/alpha242来自dlg_promote_levelup，移除旧Midnight underlay与rim黑矩形。该变化不改英雄数值、结果时序或人物mesh；见[结果横板复核](../../../../Docs/Delivery/ResultBanner.md)，待本轮三入口实图与GPU回归。

17时补实测：技能材料行的金币仍使用已失效的原文件名搜索，`SkillGoldRed`确认为空精灵。生成器改走已有`FindRewardIcon`/`SourceAssetKey`映射并在缺失时失败，最终`FinalGeneratedEdit`36/36、`FinalBannerGpu`20/20包含三技能实拍，金币/胡萝卜均可见。原公共横板分数缩放线条真实红最大74修至2；这些仅为本轮隔离Editor证据，尚未把新包或听感判为通过。

同日晚间重新打开原片与14→17真实隔离升级结果，确认普通比例等级字和水平位置仍不相符。共用结果的升级分支改为原`hero_lv_artiskill`前缀和既有`HeroLevelDigits`：前后各一个GameText，原650/746、.8倍率及箭头位置写入生成器，Binder只控制分组、数值和其它结果分支的显示。先取得LevelArtRed1/1失败，再与奖励字芯及相关合同得到FinalTextEdit21/21；最后实际图和Native必须另外核验，未以结构通过宣称原版一致。原源字段与证据见[结果横板复核](../../../../Docs/Delivery/ResultBanner.md)。
Home英雄筛选toolbar现通过`rosterPowerIcon`将实际图像传入既有Common可选参数，能力值排序显示原CP图标；其它排序恢复正常标题对齐且隐藏CP。原图与半透明主行字依据、实际红测与待验边界见[筛选方案](../../../../Docs/Plans/RosterFilter.md)，不用独立测试变体替代真实Home嵌套实例。此次仅热更Binder与预制生成，不改稳定AOT接口。

宽屏装备右列按原片完整装备页和用户伊赛丽亚截图复核，修复右侧饰品/神器按右边缘漂移、与底栏中心关系不一致的问题。右四个现有EquipmentSlot实例进入内置HorizontalLayoutGroup的零宽列标记，固定槽本体使用中心底锚和原设计尺寸；宽屏按实际左槽/底栏中点约束，窄屏保留556.5 UI单位的原名册避让。左列、底栏三按钮与查看按钮的位置/间距本轮保持；这些现有比例锚点仍须后续迁移，不作豁免。新合同RED15项12过3败后，窄GenerateHeroGearLayout迁移四个原实例，实际GREEN15/15与图形1/1通过。修后八帧均已逐张查看；1920和1280四帧与修前原尺寸整图RGB差0，四宽七个保留控件独立ROI差0，几何误差≤0.00021UI像素（历史整底带含移动靴子徽章尾边，最大RGB差4）。采纳前另审保存导致的4个stripped别名重存，确认对应源组件GUID/fileID、instance及所有引用一致，未替换原具体组件；未扩改NamePrefabs。原片量化、完整差异、XML和逐帧图见[装备列对照](../../../../.artifacts/hero-gear-anchor-review/Report.html)。1280×1080的原底圆板/caption仍重叠，不能写成整页窄屏视觉通过；完整人物页、Player与交付包待验，本轮未打包分发。

缩略图引用闭包调查确认Main SingleSlot与HEAD相同，镜像曾重生成同语义内容却改了201个对象身份，不能整份采用。Hero的11条旧target在Main现源不存在，其中SingleSlot7条、Enhancement4条；有效RED16中5个完整源路径/既有ID正控制通过、11引用合同失败。PrefabRefRepair.GenerateThumbnailRefs只修两处宿主实例内11个target数字，锁定源GUID/路径/既有ID、原property/value/区域及完整SHA，拒绝部分猜修，保原具体对象/绑定/meta，不全保存或重建页。协调者已在隔离镜像实际生成3eae4424…→06f9cbc0…，独立原字节审计确认仅11数字span变化，Edit16/16与Play2/2通过；严格单文件采用脚本只读预检后，协调者已实际采用06f9候选到Main，Adoption/Receipt.json状态为AdoptedExactTargetOnly，主meta及两源不变；Main环境Edit16仍待联合后续Stat合同复跑。

修前真实V3捕获1/1通过；修后六张整图、九张crop也已逐张实际查看，与BeforeMainV3相同内容/状态/宽度的原尺寸RGB全部差0，square/card/icon的锚点、位置、大小、pivot、比例及屏幕角点最大差0，9个图像开关探针差值2032–7925像素。三宽三种缩略图可见、零请求；使用内存真实模板与实际View/Binder，额外小头像来自BattleScene/Hud/Faces，不载HomeHeroArt或战斗场景。早点击的候选已接受但兄弟Popup仍alpha1遮住候选，等待真实淡出后探针通过，纠正的是夹具时机，非产品RED；旧失败、原图和阈值保留。第二次独立Unity调用已实际确认host/两源的asset+meta及Applied1四文件共10项SHA/mtime均不变、新输出目录未建立；日志命中已正确快照的提前返回分支，未出现这三个相关预制的import事件，不扩大成整个Unity启动零import。Enhancement4项由引用/源路径合同覆盖，本组图库不代替其视觉验收，也不称整页原版/Native/音频通过，本轮未打包。逐图与精确证据见[缩略图引用对照](../../../../.artifacts/stat-row-anchor-review/ThumbnailRefs/Repair/Report.html)，生成/采用边界见[引用修复方案](../../../../.artifacts/stat-row-anchor-review/ThumbnailRefs/Repair/Readme.md)。BeforeStat的Play300测量/15PNG已另拍，Edit11基线输出待协调者补齐；不得挪用旧版截图。

### 装备属性行迁移已采用

2026-12-03：Refs11采用后的06f9基线已另存BeforeStat三宽Rows与15PNG，属性行后续验证与采用已完成。Root实际审看三宽后，仅采用EquipmentStatRow与HeroInventory两个实际变文件；Hero当前本批SHA为b97ef590208d131d6f2ce0ffc32d22e3da6154945f2ef728d7ddaaeee44924c9，SingleSlotEquipment/EquipmentReview字节未变，0份meta复制，Main独立审计0未知/0别名改号。原根、绑定、图标、字体与样式保留；新增布局内件分别记录，不将所有身份集合称为未变。

Default保69/1/30动态列，Current保421.344固定参考的1%重叠，Preview标题继续隐藏，MainIcon保10/60/30。Green2曾因内部HLayout暴露flexibleHeight=1导致40位置/宽长高，新增两项真实RED后由根LayoutElement.flexibleHeight=0隔离父余高，并恢复原styleHash0。Green3实际Edit29/29、Play1/1、0跳过，300实测最大误差0.000122（原容差0.003）；15对实际看图，12帧RGB差0，其余97像素最大差3。普通业务页焦点/滚动、原版整页、Native与包仍单列，未打包分发。完整故障/修后、三宽15对图、源码位置及采用记录见[属性行独立对照](../../../../.artifacts/stat-row-anchor-review/Report.html)。

2026-12-03 装备卡标准锚点迁移已实际覆盖全部47作者位置/5比例235项（含管理、Review、英雄已穿与动态材料网格），卡与父/字形6330四角最大差0.00031px；两型号与字号保留。窄生成只合并12内角色布局和2个明确配置，其他缓存原文隔离，异常恢复5预制及meta。实际Edit3/Play4通过后采用Common/SingleSlot/Enhancement/Review/HeroInventory五预制，GUID/meta未变。本轮仅内部几何核对、无新验证报告。

2026-12-03：BagFilterTab 三内件改用隔离的原生横纵布局，保留两种真实宽度及裸源满铺行为；四比例140组最大几何差0.00016（容差0.003），72次无预热选中切换通过，原按钮、绑定、图像、根与父尺寸、GUID/meta均保留，实际只采用共享预制，HeroInventory字节未改。

装备管理固定组已采用：126 个非标准自有 UID 转为标准 center/edge 布局，20 个原合法 fill 保持；真实管理 584 条观察通过，Root 联合成长组对 229 UID 严格核验仅四组 Vector 字段变化、其余字节及身份相同，最大角点差 0.00029 像素小于原 0.003。HeroInventory 已同 GUID 采用，0 份 meta 复制；该组不代表管理页全部交互或分发验收。

成长固定小板103节点已实际采用：四比例412项最大角点欧氏差0.00018173（原容差0.003），仅四组矩形Vector字段变化，原身份、样式与嵌套边界保留；动态材料名称、经验填充条、自动缩放战力文本及旧空holder等18项另列，角色演出、技能动态行与星图未纳入本批。

强化静态 24 源节点已同 GUID 采用：两真实入口四比例及 Slider 三态的 192 条节点/24 组滑块记录通过，标准横向伸展与零宽竖装饰原 X 保留；Root 核验仅 24 Rect 的四组 Vector 字段变化，整个 Hero 与 meta 原文不变，联合屏幕角点最大差 0.000260 像素小于 0.003。材料响应布局等其余 95 源定义继续待验。

强化材料 48 源节点已同 GUID 采用：共享根新增一个语义 LayoutGroup，四材料行与五选中格按实际宽度布局；64 帧/3072 条真实 Binder 状态以及旧 Native24 回归通过，Root 独立 13408 个矩形最大角点差 0.000506952 像素小于 0.003。原 48 Rect 仅四组 Vector 变化，根仅增一组件引用及一个布局文档，Hero/meta 保持；Editor 临时设计框已保留 Prefab contents 原场景归属，成功和异常两条卸载回归通过。

强化页剩余 47 自有源节点已严格采用：沿用同一布局 owner 扩展 details47，不新增组件/节点；原 47 Rect 仅四组 Vector 变化，旧 owner 字段及 meta 保持。真实 Edit5/Play5 与 XP、符文、RawSweep、菜单状态回归通过，Root 独立 24974 个矩形最大角点差 0.000611121 像素小于 0.003；纯资源引用目录与动态动画原点分别验证。此事实仅覆盖声明的 119 自有非标准定义，嵌套消费者仍由全局扫描验收。


2026-12-03 神器强化76个原节点使用单一ArtifactUpLayout，标题栏、左右组、符文、经验与材料槽按实际父尺寸布局；Binder只委托Tray几何，原消耗/上限/列表与滚动业务未改。实际Edit合同通过及Play1/1，28帧2128项、真实卡25身份与使用者角标一并核对；独立117416点最大差0.001484参考单位。无滚动范围时normalized0/1浮点分支只记录观察，存在范围仍按1e-5核验，位置阈值仍0.003。严格仅76Rect四字段、pageGO单引用与1布局组件，其他原文/meta不变。


2026-12-03 锚点续验：装备整理固定1560×1005面板36个源节点直接居中，实际Edit2/2，144条及后代1628角点组最大差0.000164，来源和复用处合计减少72条；英雄页117及共享星级正常3/5实际Play3/3，3416+456角点组最大差0.000696/0.000240，偏移肖像中心误差0.000062。首次footer绑定类型错误被生成失败拦截，V2逐80个真实绑定核对后通过；严格采用117Rect、4GO引用和4布局组件，保神器76等旧文档/meta。英雄说明页32个原节点及动态标签/星轨同步：真实Binder短/长名、3/6金/彩星四比例512条通过，最大差0.000158，像素摆放归View且无新增组件；素材/层级/GUID不变。源与运行时均标准锚点。当前累计6502/9130，剩2628，未全量完成、未打包。本轮遵用户要求仅内部节点验证，不新增报告。


2026-12-03 神器说明固定570×860面板内37个原节点改为中心锚点，生成器同步。实际原/修后四比例148条及后代角点通过，联合竞技场Edit4/4；仅37个Rect四字段，画廊旋转等其它10个响应节点未改且仍在待办。位置独立核对与原文/GUID/meta保护通过，本轮不新增验证报告。

2026-12-04：神器卡25个固定内件由ArtifactCardLayout统一按真实父容器布局，装备详情固定弹窗11内件中心化，两个生成入口同步。实际四比例前后节点核验及严格GUID/非布局字段检查通过；这里只验几何，不代表新包分发或全页面音画验收。内部回执位于 `.artifacts/anchor-review/CardSlotGreen`，不新增本轮验证报告。

## 国际服缺失名单首批十人

英雄展示目录新增十人，并从固定原表生成刻印。养成配置通过041迁移追加150项强化费用和60阶觉醒，032原种子固定为初始70人。实际入库与源依据见[接入记录](../../../../Docs/Delivery/HeroReleaseBatch1.md)。

2026-12-04：共享技能/按钮/角标108处采用语义布局，Stage与RosterPageLayout共存、隐藏角标不激活但保持几何；技能强化95处由View按真实费用列及行高更新。已通过实际四比例原始/修改后节点回归与原始字段校验，正式剩余2213。未作全流程或新包分发声明。

2026-12-04：共用成长结果44与神器画廊10已采用标准锚点；View使用实际父尺寸，保留横条伸展、零高光效与旋转布局。四比例、四结果状态和画廊三次旋转的实际节点差小于0.001，GUID/非布局字段保持。神器详情与刻印新批仍独立验证，不记作通过；未打包。

2026-12-03：神器穿戴详情39及刻印说明58已实际四比例核验采用，固定内件中心化、响应宽度按实际父容器布局；刻印14半宽行与原滚动内容高度保留。生成器以完整Prefab宿主构建临时参考，退出后恢复原Scene。节点/父矩形和图片draw quad差小于0.001，元数据及非布局字段保持，未打包。

2026-12-03：两药共用选人39自有节点已采用标准锚点，原名字字宽偏移、三列网格及共享技能控制保留；实际四比例四状态912条节点最大角点差0.000306、16组动态数据无差。Editor生成与View同语义，不新增组件或节点，原资源和Meta不变；未打包。

2026-12-03：HeroSearchPanel由共用SearchPanelLayout管理11具名角色，Home沿用默认、Formation只选profile；不改原View/Binder、Map或字体。四比例三个实际入口528条最大角点差0.000500，原null图片状态未变、typed-null仅修夹具；联合7/7通过，未打包。

2026-12-03：PromotionOffering15内件在原根复用OfferingLayout与520×275原图参考，三个实际入口四比例最大角点差0.000049，原native ARF/旋转/图片/Light/Map保持。只增加通用布局组件，不新增节点；两个消费根位置仍由页面owner管理。未作光效/声音或新包分发验收声明。

2026-12-03：ArtifactDetail48已采用语义布局，根沿用LayoutBrowser，原滚动/CSF/底部按钮组所有权不变；真实四比例28状态1344条与边界最大角点差0.000394，Play2/2及严格raw范围通过。绑定/资源/Meta保持，未打包。

2026-12-03：养成页63个自有UI角色已标准化，材料/Grade/星图锁图标按实际父尺寸布局，原render边界与星图点坐标/旋转/scale保持。四比例八状态2304条最大角点差0.000290，与已有养成部分联合10/10通过；原隐藏缓存及Offering子内件保持。未打包。

2026-12-03：神器替换47和神器筛选42已实际四比例/两自然入口通过，世界角点最大差分别0.000688/0.000270。原Card25/Skill/Meta、ARF/scroll/native徽标所有权保持；唯一AuthoredHeight徽标按实际父高/45核缩放，其它状态精确，world阈值不变。严格89范围外raw及meta保持，未打包。

2026-12-03：Worn装备筛选64个自有节点已标准化，固定owner与原排序方向、外Caption/Attack行为保留。四比例六状态2400条最大角点差0.000320，联合6/6通过；原失败及完整BeforeV2均保全，严格raw/meta通过，未打包。

2026-12-03：主页6与展开菜单9个固定父内件改中心锚点，不新增运行时组件；原贴边父节点与377/720抽屉位移保持。四比例及三段抽屉平移180条记录，360个节点/父矩形最大角点差0.000250，Edit2/2；严格仅15原Rect四向量，Meta/其它内容原文保持。此项不含人物/贴纸外层4项，也非动画或声音验收。

2026-12-03：主页人物与三贴纸4根标准中心锚点，原人物HeightControlsWidth和云朵负Xscale保留；与固定导航15联合Edit4/4，456矩形最大角点差0.000250，未加载人物渲染验收。管理28标准中心采用后，816条目标/边界与实际星条154.5×37.5保持，3328矩形最大差0.000100；经14联合验证和精确文件稳定门禁采用。

2026-12-03：SingleSlotEquipment源53在两个上下文展开106，49页角色与4行内件分开，真实factory根仍归150高native VLayout。原源隐藏Card旧缓存单列保留，通过其既有回调的受控初始化基线及64首次factory行证明，不以旧未初始化缓存放宽可见内容；实际1+4通过，独立37472矩形最大角点差0.000412，2792个实际父关联均匀比例校验，53四向量+两原GO组件引用+两新owner外raw/meta保持。

2026-12-03：背包模板32内件仅保存中心锚点/实际偏移，原1680×217.5行和CenteredRarityStars、所有嵌套Slot/Avatar保持。真实四比例五状态5480条，22040矩形最大角点差0.000134，3/3；14个严格绑定/原GUID/fileID/原生driver证实的隐藏外角标280零尺寸记录完整保留并有6类拒绝负例，未将未知零尺寸忽略。纯32四向量采用，未打包。

2026-12-04：EquipmentReview39消费placement在Source与Hero展开78已严格采用；真实1+2通过，40416矩形最大角点差0.000176，432实际父关联、24首次可见帧及168初始隐藏缓存观察全部严格比较（waived0）。原natural/失败证据保留，38既有嵌套实例文档及312轴外raw/meta不变；未验渲染或声音。

2026-12-03 锚点续改：背包分类栏26、装备对比39消费布局（含嵌套共78）、确认弹板43已实际多比例复测并严格采用；最大角点差分别0.000080、0.000176和0.000254像素。隐藏头像保留原始缓存并补验真实首次显示，原生Grid/Slot/Avatar所有权和旧GUID不变。背包页44实际2/2通过，严格采用待完成；本轮仅内部节点核对，不另制报告。

2026-12-03 背包页44在StableFill后重验2/2并严格采用de6；3476条/6972矩形最大角点差0.000273像素，7350旧文档身份/顺序与其它原文、meta不变，原00669缓存拒绝。签到36以真实silentOpen/ARF/28格及独立Day原型复测2/2采用6f23，4384条/8800矩形最大0.000346像素、字体/scale/Day源不变，音频0；没有新领奖或人物像素验收声明。

2026-12-03：头像消费框10处已实际核对并采用：竞技场目录/模拟战、神器佩戴者、成长选择企鹅及背包企鹅共4资产，88帧360条/14168矩形最大角点差0.00015像素，尺寸与缩放精确。Directory 首次隐藏模板补原生初始化回调；保留12个原隐藏缓存，原GUID和其余原文不变。仅节点验收，不另写报告；未打包。

2026-12-04：装备槽78项候选保持英雄7、管理12、背包8与共有源实际归属，28份共有组件、27profile/index覆盖由完整创建入口同步。原Bag模板随页宽变化与1680×217.5活行分测，管理正方ARF和原角标/AHL生命周期继续由原组件管理；View只在既有适配通路补布局，业务与资源不变。原4104条实际基线通过，候选After待Root，未打包。

2026-12-03：装备槽78、属性行24、固定按钮23已联合实测并采用最终5资产；Slot→Stat→Fixed每个中间源字节严格衔接，未将未单独测过的中间Hero冒称实测。最终Edit3/3、Play8/8；Slot4104行/52帧/36原生显示转移及10拒绝负例通过，最大角点差0.000346像素，45原生高度比和scale精确；修正左helm/armor原450位置及首行隐藏槽初始化，采用原parent边缘差维护184.950012精度。Stat21原PI展开24位置；Fixed15原PI展开23，Potion2由真实布局回调维护；Common508/4064与Flow44状态同步核对。新增组件、376个缺失轴等仅在声明原文闭包内，meta/GUID/原节点身份保持。只节点验收，未打包。

## 第二批十人英雄目录接入

HomeHeroArt与刻印目录扩为90人，旧80英雄块和其他UI字段保持。新增十人的成长、觉醒、技能、图标及原生模型引用由正式生成器建立；既有英雄实例归属和同名多实例由数据库维护。本批只按HeroReleaseBatch2字段清单采用，不整体覆盖并行主页/背包UI；私有验证不是主工程已发布证明。


2026-12-04 英雄页的隐藏 `HeroRosterCard` 模板由原父节点上的 `RosterTemplateLayout` 维护暂存尺寸，真实卡片继续使用原 `FocusedRosterScroll` 布局；与其它入口合计的默认根闭包实际 2/2 通过，70/260/36 项节点比较最大差 0.000244 px。基线已在合法 Hero31/Core4 修改后的完整 Main 重采：旧版本零父资源预览与当前固定设计缓存存在 949 px 祖先差异，旧失败保留，没有回退正确的实时布局，也没有豁免任何保存字段或角点；证据见 `.artifacts/control-root-anchor/FinalDependency/AncestorChain.json` 与 `ActualAuditCurrent.json`。


## 2026-12-04 第三批十人接入（Rules20）

背包养成查询只公开三技能；内部c3012.s4/c3015.s4不显示独立强化/费用，正式接口和拒绝路径已有真实数据库回归。默认1000英雄容量、同名多实例及原初始英雄政策均不变。 采用、提交和发布状态及完整证据见[第三批记录](../../../../Docs/Delivery/HeroReleaseBatch3.md)。本批源码接入与现用试玩分开记录；未打包或切服。


## 2026-12-04 第四批十人接入（Rules22）

HomeHeroArt及成长、刻印目录扩为110人，旧英雄和布局字段保持。背包同名多实例、默认1000容量和初始三人政策不变；同批召唤白名单增加十人，现有概率分组保持。 完整分项验证与未执行边界见[第四批记录](../../../../Docs/Delivery/HeroReleaseBatch4.md)。本批未打包或切换现用服务。

## 2026-12-05 第五批十名英雄（源码接入）

HomeHeroArt 只新增第五批十人的美术资源块，保留旧110人及现有界面、成长、刻印字段与 GUID。

本次为源码接入，未发布 Player。分项证据与边界见[第五批记录](../../../../Docs/Delivery/HeroReleaseBatch5.md)。

## 2026-12-05 第六批十名英雄（Rules25）

补入十名英雄的背包成长、刻印、主页面英雄资源及召唤模板；同模板允许多实例，沿用原概率分组和初始英雄。 [完整验收与边界](../../../../Docs/Delivery/HeroReleaseBatch6.md)。

## 图集与独立纹理

背包通用小图与神器缩略图分别在 `Textures/Inventory/General`、`Textures/Artifacts/Thumbnails`。各 V2 图集只收所属叶目录；原完整神器图继续使用 `Artifacts/Full`，原独立背景和特效保留在 `Inventory/Standalone` 对应分类。资源移动不重建 `.meta` 或切片，SourceKeys 名称与 NameMap 原始路径不随物理分组改变。新增 UI Sprite 放入所属图集目录；整图、骨骼纹理和手动采样页应按原用途单独导入。


## ASCII 来源身份

来源清单使用 [SourceOrigins.json](../../../../Config/SourceOrigins.json) 登记的 ASCII 来源 ID 表达外部原始目录，仅 Editor／离线作者在恢复、重导入和审计时结合显式参数或 `ASTRAL_SOURCE_ROOT` 解析物理根。该来源字段不是运行时加载地址；资源的稳定地址、原生内部标识及 GUID 保持原有含义。请通过所属作者更新来源记录，不把本机完整目录或中文原目录重新写入清单。


## 英雄资源维护

HomeHeroArt 按英雄模板 ID 合并头像、卡图与模型引用，背包仍按实例 ID 区分同名角色。转职与联动形态可以用于开发发放，但资源存在不表示已加入普通召唤池；入池仍由召唤白名单独立控制。

### 配队声音

GameHome 的 GameUiFeedback 绑定共享的上阵、换队和副本开战声音。用编辑器 ArenaUiBuilder.InstallFormationSounds 更新对应条目，保留音源和其他控件的引用。

## 组合召唤与入门关资源

SummonPresentation 保存自选组合池舞台、兑换与选人所需的共享资源引用。更改后通过 SummonPresentationBuilder 同步资产并检查现有地址。
