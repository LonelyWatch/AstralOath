# FoundationDemo

## 副本掉落与神器库存

神器强化石长按从当前账号的神器库存读取持有量。战斗完成与扫荡成功后均先刷新库存缓存，详情不使用奖励数量代替余额。菜单可用类型与关卡列表均以服务端回包为准。

## 业务入口衔接

启动导航负责将邮件中的定制装备展示数据传递给物品信息与领取反馈界面，装备实际入账依赖服务端领取回执。跨窗口的聊天通知按当前安全区和窗口尺寸更新布局，分屏时继续使用当前画布的坐标系。

副本和竞技场备战共用名册快照，将每名英雄实例的刻印档位图与保护锁交给配队页面。模拟战仅在本人冻结名单有刻印或已锁定实例时读取英雄资源索引。公共组件不依赖英雄业务模块。

副本奖励中，长按重铸或强化材料通过 `EquipmentInventoryApi.FetchAsync` 读取余额。装备快照使用专用的 2 MiB 响应上限，避免 2,000 格背包超过通用读取的 512 KiB 限制。关闭页面时取消尚未完成的请求。

## 回放神器提示

回放开启前从当前会话的 `pages.Artifacts` 获取神器图鉴，与副本和竞技场塔使用同一战斗徽记查询。在首帧解析前将查询传入场景，使开局和行动中的触发都能显示图标。录制数据只提供神器标识，回放的版本检查、归档归属和退出顺序保持不变。

## 备战与跨页面导航

英雄页、背包和副本结算背包经 `StartupNavigation.OpenInventoryPage` 装配通用奖励图标。潜能开发碎片的图标键为 `ma_devotion1`，英雄页也要在首次绘制前绑定图标库。

副本与普通竞技场共用英雄成长接口。配队点击自身刻印时，若尚未解锁，先按实例核对档位和潜能开发碎片数量。确认后提交 `imprintUnlock`，之后切换使用 `imprintSwitch`。回执不明时重新读取名册，核对目标实例、英雄模板、解锁状态和所选模式，避免自动重发消耗请求。

副本备战订阅当前登录会话中的钱包变化，更新体力、出战和扫荡条件，关页解绑。名册按英雄实例计算自身刻印，开放型效果在队伍站位确定后结算。副本效果页和实例资料展示当前档位。

带有快捷菜单的页面共用右侧抽屉。顶栏和好友入口各持有一个通用 NotificationBadge，订阅登录会话收到的好友申请。处理完全部申请后同步隐藏，聊天未读数独立维护。

升级弹板通过 `ScopedUiAudio` 播放界面提示音，播放过程中跟随主音量和界面音量，弹板关闭时按作用域淡出。

普通竞技场段位领取成功后，`StartupNavigation.TowerShop` 把天空石图和回执数量交给通用顶部单件奖励。对局与副本的配队预览都使用当前页面的资源服务。Foundation 的 `FormationEffects` 组按角色收集待机挂件，增量同步入口为 `AstralOath.Editor.BattleRosterCollect.SyncFormation`。

开发 GM 的资源卡先按服务端图标编号读取登录期共享的奖励图集，未命中再找背包和邮件原图。星辉熔晶可按中文名或 `reforge_crystal` 搜索，数量框设置目标余额。

`FeatureNotice` 使用横幅布局的 76% 标题宽度。将多行按钮文案用作标题时合并换行并在单行内自动适配，正文和独立升级面板保留各自的布局。

副本结算展示星辉熔晶时使用通用物品名称、图标和说明。资源数量始终以服务端实际发奖为准。

## 旗帜和行动力

`StartupNavigation.BindTowerFlags` 订阅本次登录的 `MailSession`，转发新版本的钱包数据，以及服务端时钟推进后同一版本内自然恢复的旗帜。快捷购买回执与后台钱包读取都经过同一合并逻辑，过期回执不会覆盖后续消费。订阅随竞技场列表关闭释放。

`HeaderItemBinder` 给账号、邮件和商店的相关顶栏绑定 `HeaderRecovery`。按补充周期从左往右绘制数字上方的细金线，满额隐藏。长按复用 ItemTooltip 的持有量样式与小秒表，松手后清除。恢复行由 `ArenaUiBuilder.RefreshTooltipClock` 增量维护，文案源为 `Config/Shop/Labels.json`。

竞技场和战报按页面复用目录中已有的通用 GameToast 模板。模拟战限制提示随页面关闭释放，不创建居中功能缺失弹板。

异地登录通知使用独立于大厅和战斗的全屏层，复用居中 FeatureNotice。确认后将本次 LoginReturn 交给启动层。关闭战斗期间抑制原页面返回和副本放弃请求。

[邮箱入口](Scripts/StartupNavigation.Mail.cs) 将已加载的背包、签到、英雄、装备和神器资源接入邮件展示。按当前信件和领取回执预取所需英雄头像，复用页面资源作用域。

副本、固定防守竞技场和模拟战开战时将当前频道会话的 `OpenChannelAsync` 传给战斗窗口。聊天遮罩使用战斗上方的独立层，关闭后释放输入与视图。退出战斗须等待服务端放弃回执或已经产生的终局结果。

## 背包灵药选择

大厅和副本背包都在打开前绑定 `ShowPotionChoiceAsync`。大厅复用预备的召唤窗口，副本在当前背包浮层内创建随选择页一起释放的窗口。英雄详情按当前持有实例读取成长信息。成长验收通过实例编号点击头像，再依次验证选中框、立绘、使用确认、成长结果和背包余额。

## 顶部奖励来源

领取金光传承石时传入 goldTransmitStones，单件购买传入 ShopGrant.Resource。两个入口都把实发数量与稳定物品标识交给 SingleItemRewardBinder，物品格按标识匹配品质，余额与发奖继续由现有服务端回执决定。

## 备战和领取入口

副本备战接入顶栏帮助，副本和竞技场从我方位置查看英雄时传递实例 ID。召唤与商店共用顶部 SingleItemReward，按实发数显示并随来源页释放。装备回执同步首读缓存，金币与账号摘要不一致时刷新公共钱包。

## 从背包进入召唤演出

[StartupNavigation.Attendance.cs](Scripts/StartupNavigation.Attendance.cs) 与 [StartupNavigation.cs](Scripts/StartupNavigation.cs) 连接选择、发放回执及通用召唤展示。演出复用已发放的数据，跳过或返回不再扣除、不产生卡池记录。背包页签切换不重播页面入场。

## 背包自选与首队预读

启动导航将背包的英雄、神器和五星月光自选请求与通用确认弹板交给召唤窗口。当前持有情况分别取自英雄和神器列表。服务器兑换成功后刷新背包缓存，播放通用获得演出。退出时恢复原窗口层级，普通召唤的未决请求保持不变。

副本备战提前获取队伍与英雄数据，首队预读和实际绘制共享请求。首屏模型租约可直接交给当前队伍，减少重复读取。战斗场景与音频预热延后，避免和首屏抢资源。

## 页面首次显示

大厅进背包继续复用大厅舞台过渡。英雄、竞技场、商店等其他入口进背包时，切换页面、绑定数据和首帧布局均在黑幕下完成。英雄和召唤首次进入时等待当前角色立绘，最长三秒，页面关闭即停止等待。页头绑定在打开前后各收集一次组件，邮件、聊天和账号栏共用本阶段的组件列表。

商店直接到账的奖励将资源键传给通用领奖窗，领取图和长按信息由同一个品级底框显示。材料 2 至 5 级底框随 Common 的 ItemCard 图集收集。

好友入口通过 `ScreenFadeTransition` 在黑幕下完成预制实例化、首次读取和第一帧布局。重复点击复用打开保护，离开或失败时释放临时作用域。好友、邮件共用首帧等待逻辑。

## 竞技场结算回执

竞技场页面通过 `ReadFeature` 请求段位奖励，领取后沿用整页的钱包刷新。客户端只展示服务端返回的积分与已领状态。若重试旧对战时服务器明确拒绝演出版本，`TowerChallengeRequest` 清理该次失效的本地请求号，保留编队供重新挑战。网络超时继续保留原请求号。

从竞技场返回时，`StartupNavigation.TowerShop.cs` 随页面资源并行读取本场征服点回执，传给 `ArenaTowerBinder` 一次性展示。旧战斗没有回执或读取超时，仍可正常进入竞技场。连胜奖励由服务端结算，页面不会根据钱包前后差额推算。竞技场商店与其他入口共用同一套单件购买和到账提示，装备到账后失效本地装备缓存。

`StartupNavigation.ShopGearPreview` 把服务器的预览字段转换为背包物品结构并调用通用装备信息弹板。每次打开目录只创建一个只读实例，放在滚动遮罩外。切换部位时复用，滚动和长按结束会隐藏，关闭目录释放。

## 顶栏物品长按

`HeaderItemBinder` 绑定通用账号栏、商店、召唤、邮件及装备和神器强化页。长按图标或余额显示通用物品信息，实时读取数量并去掉上限，松手关闭。短按保留原跳转，长按消费点击。页面释放时解绑，过期异步结果不会再次打开弹板。邮件窗口内的顶栏只绑定 `MailEntryBinder.BindCounter`，避免再次打开邮件。

召唤页的 `mysticBalance` 格会随卡池切换复用。通用弹板完成加载后，读取召唤 Binder 提供的 `SharedHeaderItemId`，按实际物品区分史诗书签或神秘奖牌，同步更新 `RewardItemText` 说明、`ItemFrames` 品质底图和当下余额。即使史诗书签剩余 0 张、抽卡报价显示誓约书签，长按绿色图标仍显示史诗书签。PlayMode 的 `SummonReadingTests.SharedSummonTokenShowsCurrentItemOnHold` 连续检查两种资源往返切换，使用 `ASTRAL_SUMMON_CAPTURE_DIR` 保存弹板实拍。

### 模拟战与商店的界面接线

启动导航为房间和目录提供共用的角色美术加载入口。商城直接到账的组合奖励交给通用领奖，附上按物品标识取得的说明，单件的持有量由对应钱包或库存提供。

## 2026-12-20 统一领奖与战报入口

扫荡、邮件和传送由导航层接入通用奖励弹板，长按查看明细与关闭外层分离。战报统计按本次记录加载头像与战斗结果资源，关闭时释放。新增数量进度和赛季装备小图由现有图集收集。

## 2026-12-19 购买提示与到账回执

`StartupNavigation.ShopBundle` 从服务端回执区分邮件配送和直接发放。长按邮件礼盒时复用通用物品提示，奖品清单来自本次回执。松手隐藏，关闭弹板解除绑定。到账与传送通过本次窗口的资源租约共享标题特效。体力上限使用背景横板和 Dinmed 数字。

## 2026-12-19 商店回执和升级通知

`StartupNavigation.TowerShop` 绑定神器图鉴、按住预览、召唤券候选概率和商品回执。单件奖励在弹窗的独立生命周期内重新取图。直接入包的组合按回执数量展示，含 `deliveryId` 的升级礼包显示邮件提示，刷新邮箱并可按住查看整包。真正领取在邮件接口完成。召唤券使用成功后刷新库存并查看对应图鉴。

`FeatureNotice` 的账号升级变体展示体力上限变化。旧值、箭头和新值与普通提示共享横幅，关闭后恢复默认布局。

## 主页生成后的资源归属

重建主页公共地址后执行 `DungeonCollect.Synchronize()`，让副本与配队资源保留专用收集组。仅当路径、GUID 与主页地址规则均相符时，才移除主页组里重复的条目。用 `UiAtlasBundleTests.DungeonAndFormationCollectorsHaveOneOwner` 检查专用组归属，并从主页场景实测加载。

## 好友与传送

`Scripts/StartupNavigation.Friends.cs` 绑定资料、邮件、聊天、顶部账户栏和账号设置入口。好友会话属于本次登录，窗口持有自己的资源与事件作用域。服务端需先启用 070 迁移。传送完成后由 `StartupNavigation.Transfer.cs` 请求通用奖励弹板的单排样式，奖励来自服务器收据。

副本胜利的表现预读见 `Scripts/StartupNavigation.DungeonBattle.cs`。按战斗 ID 读取已完成收据，当前战斗确实升级且资源及时就绪时在 CLEAR 前展示升级，否则沿用结算后的提示。未提前显示的体力上限变化仍在结算后提示。离开战斗释放预览作用域。

普通挑战、重新挑战及下一关均使用服务端的装备背包容量判断。旧场景已卸载时，容量不足会重新进入目标关卡的备战页，再由 `DungeonReadyBinder` 显示同一提示框。结果和扫荡奖励按回执中的装备实例逐件显示。

## 英雄操作与战斗资料

`StartupNavigation` 将代表英雄刷新接到个人资料，将传送结果接到通用奖励面板。副本敌人详情使用共用英雄信息面板，截取一次角色姿势后停止更新。只有存在免疫数据才启用免疫列表，按住单条状态查看说明。副本与竞技场装配相同的强化、收藏和代表字段。

普通页面遮幕淡出、淡回分别为 0.25、0.17 秒，快速切换为 0.14、0.16 秒。召唤的神器资料启用满级对照，其他图鉴入口保留原有查看方式。

## 大厅签到

`StartupNavigation.Attendance` 进入大厅即请求新手签到，首次还会检查梅露铃日历。两张日历同日触发时等前一张关闭后再展示后一张，登录登记不用等待玩家点确认。手动点活动可查看未结束的日历，回到大厅时检查等级补发。收到发信回执后刷新邮件提醒。签到资源由当前导航生命周期持有，缺少补充图标时邮箱和背包仍可打开。

英雄背包打开时由 `StartupNavigation` 将当前会话的资源服务交给 `HeroInventoryBinder.LevelVoiceAssets`。英雄升级语音使用 `ui/audio/levelja{英雄ID}`，跟随页面作用域释放。

竞技场塔出战时移交编队阶段准备的场景，取消或离开时释放未接管的资源。回放必须匹配当前表现编号，匹配后直接借用当前 Foundation 的资源与场景。只有显式工作区启动且没有归档服务时，才在编辑器中校验冻结配置并播放服务器快照。

普通全屏返回大厅调用 `ReturnHome`。已经持有黑幕的启动流程和背包交叠返回直接用 `ShowHome`，避免重复等待。`FeatureNotice` 的遮罩、横幅展开、文字渐入独立计时。参数和对照方法见[页面过渡](../../../../Docs/Delivery/UiMotion.md)。

启动导航将设置注册为独立浮层。齿轮首次点击时等待资源加载，确认菜单仍有效再替换浮层。返回会清理事件和滑条监听。

副本与竞技场的编队筛选共用 `ConfigureFormationSets`，使用当前登录加载的装备图册。GM 锻造的套装选项取自服务端 `forgeRules.sets`，界面不另行限定可选范围。

副本结算和扫荡按回执中的装备实例显示卡图，长按详情沿用同一实例。GM 列表仅持有模板 ID，调用 `GearCardArt.TemplateIcon` 取图。

副本目录在绑定账号栏时关闭右侧五个快捷入口的交互与射线，沿用通用禁用亮度。帮助、返回、钱包和准备页保持原有行为。

`StartupNavigation.ShowSummonPageAsync` 将召唤结果卡接到与频道播报共用的 `OpenCatalogInformationAsync`。弹窗使用 [Home](../Home/README.md) 的 `HeroInformation` 或 `ArtifactInformation`，关闭弹窗保留原结果页，离开该页时同步释放弹窗。

主页预读的召唤信息受服务端下一次卡池开关和免费次数重置时刻约束。跨过任一时刻再打开召唤时重新请求，以免展示已失效的活动或价格。

英雄页复用导航层的 `ScreenFadeTransition.RunAsync`。在 `StartupNavigation.OpenInventory` 创建英雄 Binder 时注入 `SpecialtyTransition`，以页面生命周期取消。服务端确认切换后才淡出，在全黑时替换选中实例的展示并等待立绘，随后淡入。

技能图从角色目录转为共享时，重新核对旧地址和 `HudSkills` 的收集范围，确认同一 GUID 只打进一组。英雄索引生成会更新 Foundation 的 `HeroUi` 和 `UiAtlasDependencies`。英雄加入已有的头像分组时也需刷新依赖。将增量结果与全量重建的地址集对照，检查图集的打包对象和 GUID。

角色共用已入包的技能图时，对照 `HeroUi` 清单检查引用，防止按角色重复收集。

按 `(角色数字 ID - 1) / 32` 向下取整定位需要重查的缩略图分组。移动到公共控件目录的贴图跟随所属图集。用 `HeroUiYooLoadTests` 核对从当前资源包按用途加载和释放。

难度与配队互切时，`ScreenFadeTransition.RunCoveredAsync` 立即盖黑，预制、图集目录和文案并行加载，完成首帧布局后撤幕。换页释放旧按钮的令牌不能中止新页。普通淡入淡出继续使用 `RunAsync`，同一个切换流程只持有一次黑幕。

结算装备按实例 ID 从回执读取 `EquipmentInventoryItem` 并复用首页已预载的单件装备预制，无须再次请求背包或加载独立地址。材料仍用 `ItemTooltip`。`ShowDungeonHold` 让这两类长按实例穿透射线，原奖励格继续接收松手、移出和取消，关页释放弹板。扫荡时按住装备查看、松手收起。短按后点击空白处关闭详情，再次点击才关闭结算。用同一登录缓存创建预览时，[通用装备预览](../Home/README.md)负责恢复副本内层的显示与交互。

启动副本先用本次请求的取消令牌创建入场遮层，邀请和部分渐暗同时进行，失败或取消时释放。开发验收保留从模拟按压到揭幕的计时，独立标记开战和自动战斗的点击阶段，分发时间必须早于或等于揭幕时间，另记开战请求耗时，便于分开检查输入、网络与场景工作。

备战敌情的`monster/ui`、动态详情的`monster/art`及通用`common/item-tooltip`必须登记为Foundation公开地址，序列化collector由副本作者同步、主构建必需地址验证共同维护。轻量UI投影不含骨骼／音频依赖；原完整怪物索引留给按需详情和战斗。索引缺失直接失败，不替换为空敌人或联网错误。R72漏包及后续发行验证分别见[修复记录](../../../../Docs/Delivery/DungeonReadyFix.md)。

## 战斗记录入口

`StartupNavigation.Records` 将已加载的选人资源与角色图像服务传给战斗记录页。页面复用选人卡和头像，关闭时由页面作用域释放。战报页复用竞技场目录内的通用 GameToast 预制。列表和详情页点击回放时均核对当前表现编号，不一致时只显示“回放已过期”。

战斗记录记住打开它的页面。普通竞技场打开的记录返回竞技场塔，不请求模拟战房间。模拟战目录打开的记录返回模拟战，服务端确认仍有房间时直接恢复房间。查看哪一类战报都不会改变入口，退出回放重新绑定记录页时也保留原入口。

进入或恢复模拟战前先通过 `GET /api/arena/rooms/current` 复核资格。服务端拒绝或无法确认时返回普通竞技场，原页面已经关闭时取消导航。回归用例见 `HomeStartupPreparationTests.BattleRecordsBackTracksEntryAcrossReplay` 与 `BattleReturnNavigationTests`。

## 资源副本组合

`StartupNavigation.SweepDungeon` 向 `POST /api/dungeons/stages/{stageId}/sweep` 提交目录版本、次数和请求 ID。同一账号和区服的登录会话按关卡保留未确认请求。切页返回后仍显示原次数和体力，玩家手动重试时发送原请求 ID 和原目录版本。服务端优先返回已有回执，未结算的请求才按原条件尝试执行。校验回执后刷新背包、装备和账号余额，使用 `RewardNotice` 显示服务端给出的材料总量及逐件装备。普通副本战败的体力返还以结算回执中的 `energyRefund` 为准。

隔离开发包的 `StartupNavigation.DungeonCheck` 通过实际 EventSystem 检查鼠标按下、松开和点击位置。关闭遮罩的中心会被弹窗挡住，此时在按钮内部寻找可命中的边缘，松开时复查同一坐标。记录队伍出图和战斗可操作时间，核验备战、首领攻略、结算三处金币长按的背包余额，并按实际回执处理升级提示。仅在回环测试环境及指定开发参数下运行，普通玩家流程不启用。

共用队伍预制和图集的原公开地址由`CommonFormation`保留，图集用`UiAtlasPackRule`固定其bundle；自动`UiAtlasDependencies`补充同包成员并跳过该已存在的唯一图集owner。`common/formation-controls`地址不变，不以删除校验或丢失地址解决重复收集。真实Foundation构建图回归覆盖完整地址、成员同包与普通预制依赖。

StartupNavigation.Dungeons／DungeonBattle 将独立 Dungeons 界面与既有账号、库存、按需角色美术、共用编队和 BattleScene 组合。`DungeonUiServices` 注入权威列表／队伍读写、改名与加队、角色／敌人详情、库存和统计回调；`FormationPresenter` 为同一 Common 编队提供模型、筛选与肖像，不在副本重建名册。所有页面由 WindowCoordinator 管理，弹窗每次使用自己的 BindingScope；旧页面取消不会终止刚创建的新页。

`StartupNavigation.DungeonEnemy` 读取 `/api/dungeons/stages/{id}` 的真实敌人身份、形态、等级和技能组合，合并重复展示条目，并以 `definitionId` 查询 MonsterArtIndex；不从元素拼出 Slime 或借英雄身份替代怪物。详情复用 HeroInformation 的既有页面和技能浮窗，角色职业／属性／星座图标来自 HomeHeroArt，正文、技能和免疫说明来自原怪物文本索引。原动态肖像、长按与资源均归该弹窗的作用域。

副本敌人详情以当前皮肤的待机网格和实际显示区域宽高确定正交相机范围，保留武器、头盔与脚下空间。该取景仅由怪物详情启用。英雄立绘及召唤页继续使用自己的构图。

开战请求保留同一组参数的请求 ID 到装载成功。奖励读取服务端只读收据。`DungeonBattleUi` 把当前关卡名、stageId 和放弃／重开委托交给 BattleScene。玩家确认后，暂停菜单锁定重复提交和取消。服务端 `POST /api/dungeons/battles/{id}/abandon` 提交成功返回 HTTP 204，客户端立即卸载场景。放弃回到原关卡备战页。重开在卸载后用登录会话请求 `GET /result`，仅对同一场已放弃且未结算胜负的记录复用原关卡和阵位重新开战。若战斗已结算、无法核实收据或行动力不足，返回备战页。放弃请求遭拒时保留当前战斗和重试入口。

动画回调不发奖励。MVP 通过冻结阵位映射库存身份，不能把 ally-N 当作库存 GUID。胜利语音由终局场景的一次性入口拥有，重新打开奖励不重播。

战后库存、综合统计与离开／大厅／再次／下一难度仍走各自原入口及作用域，旧场景卸载后才允许新开场。云记录仅在表现编号相符时使用当前资源；副本回放从 `configuration.stage` 恢复关卡身份及标题，使用只读 `DungeonBattleUi`，不绑定实时放弃／扣费操作。角色和物品以当前作用域持有，换页释放；列表只加载所需小头像，不预取全部大卡。[界面与服务回调约定](../Dungeons/README.md)

备战敌人列表只读`monster/ui`的轻量投影，原`monster/art`保留骨骼、技能图与音频，敌人详情按需持有重资源；两地址在Foundation同一明确collector登记。英雄先读库存／属性元数据，模型复用竞技场的`FormationPresenter`及同一缓存美术入口，四人铭刻／结果头像在实际使用处持有。调试耗时拆分data、art、binding、total，不把依赖文件尺寸当Native加载时间。战后“离开”直接返回该副本难度选择，放弃仍返回准备；类别与选中难度按原路由保留。


角色收集配置由各用途作者增量维护：HeroUiAuthor生成界面用途，BattleRosterBuild生成战斗索引与分包，CharacterLabAssets.SynchronizeCollectors补实验室地址。追加角色后核各组与当前目录一致，保留其他业务收集组，不能只替换整份旧collector。[维护入口](../../../../Docs/Development/CharacterAssetImport.md#角色索引与收集配置)

登录预备持有 Home／Arena 的轻量元数据与 CharacterUiArt 字符串索引，具体窗口和行持有角色美术。头像提供器在登录内复用，战斗使用的图像单独交给 BattleOnlineLaunch，直到卸载完成。维护与 AOT 母包边界见[角色美术](../../../../Docs/Development/HeroArt.md)。

## GM 装备编辑

装备部位、等级、品质、套装、主属性和副属性使用 Common 的 `OptionDropdown` 嵌套预制直接选择，不再逐项轮换。数值输入嵌套 `NumberStepper`，支持手输及左右减加，范围由当前配方计算；90 级装备固定强化等级，副属性不能重复。切换选项只更新依赖字段，保持数量和滚动位置。完整布局作者与 `GmControlAuthor.Generate` 共用这些预制，后者用于已有 GM 页的窄更新。

## 角色分包与收集配置

本模块持有 Foundation 与 CharacterLab 的 YooAsset 收集配置。角色批次先生成 `BattleScene/Configs/BattleRoster.json` 及各英雄资源，再按该索引通过 `BattleRosterCollect.Configure` 更新 `BattleRoster` 组，继续使用 `BattleRosterRule` 和 `PackSeparately`。`battle/roster/index` 是稳定索引地址；不要以旧索引替换当前收集设置或移除无关组的条目。

`BattleRosterRule.GetAssetAddress` 每次读取当前索引，不跨收集调用缓存地址；索引缺失、损坏或资产未登记时应直接失败。实验室模型、演出和音频则使用角色导入清单登记的地址，须与运行时目录一起生成。[导入与索引维护](../../../../Docs/Development/CharacterAssetImport.md#角色索引与收集配置)

竞技场塔、商店和战斗记录首次打开时共用全屏黑幕，覆盖资源加载、首读和第一个已经完成布局的新页面帧。返回与页内切换沿用各自入口。通用回退字体由 Common 持有，原 GUID 保留。

Windows 开发包回放探针从实际记录列表进入，等待该次回放的开场任务完成，直接报告加载失败。恢复播放后的计时采样在首段可见计时恢复后进行，最终核对完整权威快照、原磁带和钱包数据。验收用独立游戏服务和只读 HTTP 中继。[本机配对和回放验证](../../../../Tools/LocalPlay/README.md#本机联机版本配对)

普通竞技场塔返回后，以当前战斗 ID 读取服务端结算收据，同时刷新已登录账号 Rank 和行动力余额。确认升 Rank 时打开全屏 `RankUp`，显示新等级和实际到账的点数。点击继续后，只有本次自然上限增加时才显示上限横幅。旧服务未提供收据时，已确认的等级变化仍可显示，恢复量留空。读取有 5 秒超时。[录像帧与记账依据](../../../../Config/PlayerRank/README.md#运行配置)

全屏按 `wnd/rankup.csb` 的 1280×720 源布局播放 `new_rankup` 白菱形与蓝叶的 `intro` 和 `loop`、`new_rankup_number` 的实际等级数字以及 `new_rankup_eff.cfx` 的两组原粒子。文字使用与 `font/daum.ttf` 字节相同的既有字体，箭头和顶部黑渐变复用同字节的项目素材。RankUp 按实际显示像素渲染明暗合成，先绘制 `dim_4`，再保留骨骼的普通、加色、正片叠底顺序。Foundation 直接引用现有 Skeletons 运行时，Home 继续持有原粒子组件，Foundation 负责本次窗口的动画时钟和关闭释放。打开时播放从 `ui1.bank` 解码的 `event:/ui/rankup`，原录屏 599.561 秒确定出现同一音效。[原始资源清单](Res/RankUp/SourceManifest.json) · [音轨比对数据](../../../../.artifacts/RankPopupRef/Native/AudioMatch.json)

画面对照为 12 月 5 日原录屏 09:01.5–09:05.75 的 Rank 2 / 75，以及 09:59.5–10:01.75 的 Rank 5 / 81。10:05 为后续上限 150 → 161 页面。游戏内倍速及原客户端版本未确认。[Rank 2 连续帧](../../../../.artifacts/RankPopupRef/Native/FirstSequence.jpg) · [Rank 5 连续帧](../../../../.artifacts/RankPopupRef/Native/SecondSequence.jpg)

Unity PlayMode 验证了两例实际到账文案、徽章位于画面上半部和关闭释放。原片与实机归一化后的数字高度均为 44 像素，当前实机渐变比录像稍暗偏蓝，粒子所在帧也有差异。原音效已做波形对应核验，尚未做主观听感验收。[原片与实机画面对照](../../../../.artifacts/RankPopupRef/Native/Comparison.jpg) · [联合 PlayMode 49 项结果](../../../../.artifacts/OriginalRestore/PlayAll.xml)

## 2026-12-05 顶栏购买与登录通知的组合入口

StartupNavigation从当前登录会话注入商店报价、统一ShopIntents与资源作用域。旗帜/行动力快捷购买和商店详情复用同一控件与权威兑换；页面关闭后取消加载并解绑，未定交易意图不因视觉窗口关闭而丢失。现金入口仅提示支付未接入。

ChatNoticeHost归登录所有，页面和战斗可借用同一通知入口，独立Canvas不受底页alpha影响；退出登录销毁门户并释放全部租约。竞技场房间将公开观战session交给既有ArenaDraft和BattleScene，不再创建单独观战页。实际入口、取消/重开及资源证据见[本轮验收](../../../../Docs/Delivery/CommerceSpectate.md)；未更换当前试玩母包或服务。

公共聊天通知将贴纸 ID 一并交给 `ChatNoticeBinder`。有可见聊天入口时按该按钮图案的可见下缘定位，未提供入口时仍走登录通知层的右上角。替换消息、取消加载和登出沿用登录作用域，通知层继续透传点击。


本轮命名与共用UI同步：节点规范名与源资源/服务端身份分离，绑定key和稳定地址保持；相关资源读取改用公共source key，Editor物理路径经NameMap边界。人物亮度、共享徽章、通用提示、实际红绿回执及未完成的文件迁移/Player验收见[实施记录](../../../../Docs/Plans/UiNameRepair.md)。当前已分发仍为R59，不能用历史Player结果验收新源。

Windows 开发版的竞技场战斗验收入口在胜负揭示后打开通用统计面板，等待头像和柱形进场，依次触发综合、伤害与治疗、辅助三页的页签按钮。每一页核对唯一选中项、首项指标图标和柱数后分别截图。统计面板淡出结束后再确认返回关卡。入口限于显式 `-astral-tower-battle-check` 的本机隔离验收，窗口操作与玩家使用同一套按钮。

签到页面由 `StartupNavigation.Attendance.cs` 将服务端奖励交给 `Common.ItemTooltipBinder` 显示。它与邮件附件、背包嵌套同一物品详情预制（GUID `79e2dfcb8d249b64986d726e1ecc7dce`）；共用逻辑位于 `AstralOath.Client.UI` 热更程序集。签到的手势和领取事务仍由签到页面与服务端负责。[共用面板与实际页面](../../Common/README.md)

英雄养成的读写由启动导航注入当前账号与网络生命周期。养成写入成功后刷新英雄列表和顶栏余额，竞技场备战随实例的觉醒步数更新面板。背包和养成页共用已登录账号的库存接口。[服务端入口](../../../../Server/README.md#英雄养成)

签到与社交弹窗由窗口宿主统一处理淡入、淡出、输入和作用域释放。登录自动签到时，领取回执触发当天格子的特效。同日再次打开仅展示领取状态。签到奖励与英雄技能均按住查看，松开收起。竞技场挑战保留编队页至战场就绪，失败后可在原队伍上重试。[本轮验收](../../../../Docs/Delivery/AttendanAreFollo8641.md)

登录首次进入主页时读取梅露铃签到。若本服务日可领取，按 GET 对应的日期提交领取，再显示已盖章的日历。请求回执丢失或服务日变更时重新读状态，按新状态决定是否重试。「活动」可重复打开日历检查奖励。领取完成刷新账户余额和背包缓存；关闭或切换页面时取消其界面请求。签到视图及图集按需从签名资源包加载。

竞技场首页打开固定关卡列表，出战入口只提交手动挑战，并保留预设队中的空槽。战斗顶栏复用模拟战身份模型，显示当前资料昵称和头像、被挑战的关卡名以及该关守方首位头像。爬塔战斗结束回到关卡进度，模拟战仍可通过第二个页签进入。主页、展开菜单与竞技场共用商店窗口，返回路由记录原入口。Foundation 的导航负责取得真实认证与资源，并在页面关闭时释放绑定。[本轮接口和验收](../../../../Docs/Delivery/ArenaTowerShop.md)

发起挑战前持久保存随机请求号，按服务地址、当前账号、关卡及出战实例顺序的摘要分开。连接中断、切页、关闭客户端或场景加载中断后，再选相同队伍会恢复同一场对局。战场完成登场，或者服务端明确返回越关、实例失效等业务拒绝时结束本次请求。实际返回由 `BattleOnlineLaunch.Returning` 订阅触发，使用登录生命周期重开关卡列表并读取最新进度。

11/28追加公共频道未读与房间入口：`StartupNavigation.Social.cs`在既有登录Session注入稳定玩家ID getter，将同一Session/Binder嵌入世界竞技场左「频道」签，右「竞技场」仍归房间Binder。顶栏/More各`ChatEntry`和房间签都按各页`BindingScope`订阅同一登录未读；离页解绑，登录Owner的唯一NDJSON观察继续，登出释放。无新增服务、后台轮询或AOT边界。行为、源图和未执行项见[ChannelChat](../ChannelChat/README.md)与[Arena](../Arena/README.md)；用户本轮明确跳过回归并自行验收，先行测试未运行，不以旧R46证据覆盖本候选。

当前本机签名内容为R46/app0.1.27（产品d312f43b，R37母包），入口`.artifacts/windows-r46/Play-R46.exe`。1080/4K各Social25+召唤12及Mail14状态实际通过，单项奖励源星粒子真实启用；游客首会话串行修复后两冷启动预取警告为0。普通Limited入口实际显示登录页、服务/Feed身份及0业务重复下载通过，不称无人干预已登录。R44/45以下是候选历史，当前交付、原版/前后图、代码位置和视听缺口以[最终回执](../../../../Docs/Delivery/HomeSocialVisualFix.md)为准；没有用45桌面遮挡录像冒充Native连续奖励。

R45候选的邮件原生诊断先等待共享单项奖励的源粒子启用，再拍第10状态并记录`singleRewardParticleCount>0`，避免只拍到267ms之前的蓝条闪光。仍保留14状态、4封真实领取、资源Delta和原页恢复断言；它只在显式开发验收入口运行，不在正常业务中发测试邮件。角色卡/频道等R44候选随后与本轮视觉修正统一进入R45，实际包及验收状态见[本轮方案](../../../../Docs/Plans/HomeSocialVisualFix.md)。

11/28追加反馈后，43确认文字视觉被否定；44候选修正共享文字，并继续集成主页资料/公共频道，下述43/44仅为各自阶段事实。其后45视觉修订及46游客连接修复已完成当前实包验收，不将旧阶段图录冒作46截图。

11/28邮件UI修订只重存开发GM所在页的共享MailEntry顶栏，保留自发当前账号及原收发协议；无启动/AOT改动。最终产品源824d49ee的签名内容43已本机发布，Editor43/43、Play7/7及真实IL2CPP 1080/4K帧缓冲各14状态通过，旧41/42入口Limited实际启动43通过，原主服务/MySQL不换。人工试听等未完见[本轮复核](../../../../Docs/Delivery/MailUiFollowup.md)，不以前内容41或42行为结果替代最终图。

Foundation内容43新增显式资源地址`common/source-text-variants`，仅收集原TMP Mobile描边及两种UI裁切关键字的四组合SVC；由Yoo合入shader bundle。实际43包vertex/fragment各8程序且四个描边组合均保留，解决Editor正常而Player字细；它不是开窗业务组件，不加载新AOT接口，不变更现有业务地址或服务协议。

邮件系统首次本机交付为R37母包/app0.1.27的签名内容41，产品739ec080。IL2CPP 1080p/4K各14状态及完整摘要、GM当前账号自发、收领/历史/原页恢复通过；Limited用户`Play-R41.exe`实际启动原本体通过。后端仍已验证R38路径，41助手仅代理，不复制数据库。暖重开0业务payload；38/39/40失败分别保留。声音/原特效/参考不足等边界见[当时回执](../../../../Docs/Delivery/MailSystem.md)，下列旧版本记录不作为本次全部通过的证明。

装备开发冒烟增加本轮校验：真实穿训练头盔后左侧总生命增加80、卸下后零值隐藏；新锻造装备实际强化至+15后，GET的四条副属性必须已知且强化次数合计5。成功分别记录`ASTRAL_EQUIPMENT_BONUS_PLAYER_OK`与`ASTRAL_ENHANCEMENT_COUNTS_PLAYER_OK`。+15实际显示的三个数字Image另读取其Sprite纹理格式及26×34源尺寸，必须为RGBA32，记录`ASTRAL_ENHANCEMENT_DIGITS_PLAYER_OK`；不从源meta声明推断Player格式，也不倒推旧版本已发生BC失真。此为显式开发回环验证路径，常规登录不执行；目标Player是否已运行见[本轮回执](../../../../Docs/Delivery/EquipmentFollowup.md)。

本机Windows0.1.26/R36最小母包与签名资源已配对交付，新启动器为 `.artifacts/windows-r36/Play-R36.exe`，本体位于同目录 `client/AstralOath.exe`。原生1080p和4K强化冒烟通过；隐藏截图无效与DPI采集问题单列，启动器冷恢复本地游戏服务和内容源通过，正常登录点击未自动验收。[回执与边界](../../../../Docs/Delivery/EquipmentEnhancement.md)

新GM锻造读取版本化 `MainValues` 和按品质 `GradeRanges`，提交同一 `rulesVersion`，不再向新客户端预览线性近似。资源页同时列装备/饰品强化材料。`Tools/TestWindowsEquipment.ps1 -Enhancement` 在显式开发/回环访客下，先验旧穿脱，再实际GM发放、背包登记、仅经验、+3橙底、+15红底及返回，截图只写D盘；常规登录不创建这段验收委托。[规则与边界](../../../../Docs/Development/EquipmentEnhancement.md)

Foundation 收集设置新增二维音频地址组 `UiAudio`，由 `UiAudioCollector.Refresh` 维护 Common、Summon 与竞技场门的音频目录。声音单独保留加载句柄，尾音结束后释放，详细范围及母包要求见 [复核记录](../../../../Docs/Delivery/EquipBattleRevieD89B.md)。

Windows 召唤冒烟从主页实际进入卡池，读取实时技能的 GPU 目标与窗口尺寸并写入 `ASTRAL_SUMMON_FEATURED_LIVE`，切换常驻池后再验证愿望单与结果页。[召唤预览来源](../../../../Docs/Delivery/ClientImageQuality.md)

开发构建完成账号登录后显示 GM 悬浮入口。左列选择资源、库存、锻造、邮件、诊断，右区显示对应功能；库存内部的英雄、神器、装备子类与底栏不变。资源页设置钱包和材料的绝对余额，库存页可搜索并发放英雄、神器和训练装备，锻造页生成自定义普通装备，诊断页查看和复制运行信息。窗口地址为 `development/gm-window`。操作沿用当前账号会话，断线重试沿用请求 ID，账号退出时释放绑定。

生成器与运行时共用同一布局参数。更新已有预制时运行 `GmAnchorAuthor.RefreshLayout`，它仅同步原 139 个布局所有者的 Rect 字段，保留节点身份及 GUID。英雄条目来自当前服务端目录、名称来自当前客户端的 HomeHeroArt；必须配套更新两端，不靠放宽白名单修复旧包缺少新英雄。

### 开发 GM 邮件

邮件作为独立的第五个模块，沿用用户确认的帮助入口和深色弹窗；制作前实际查看的样式依据是主工作区 `.artifacts/gm-r34/screens/inventory.png`。此前 GM 无发信页。左列滚动选择模板，中列编辑普通/GM行为类型、发件人、纯文本标题正文、有效期与已选附件，右列按服务器目录分类/搜索附件并填数量。维护、活动、通知等为独立模板用途，不从发件人名字判断信件类型。类型、发件人、合法资源、礼包和数量/长度边界统一读取 `GET /api/mail/catalog`，不另写奖励规则。

`DevelopmentGmWindowBinder.ConfigureMail(MailSession session, DevelopmentGmMailApi api)` 在登录安装 GM 前注入；API 使用 `DevelopmentGmMailApi(Uri endpoint, Func<CancellationToken, Task<string>> bearer)`。`Install(owner)` 负责释放此 API 和登录级发送意图，不释放共享 MailSession。目录和预览读取受开窗 scope 取消；发送使用登录生命周期及20秒超时，关窗只取消界面等待，未决请求仍保留原 `previewId/requestId`。重开后可重试原请求，正在提交时锁定草稿并阻止双击重复 POST；收到成功回执后只能显式点「再发一封」才重新预览并创建新 request。明确拒绝后可修改草稿重新预览。

点击「生成真实预览」调用 `/api/development/gm/mail/preview`，只提交类型、模板、正文、附件和有效期，不带收件身份字段。服务器冻结页只读显示当前玩家/区服、一位收件人、发件人、正文、附件、实际合计奖励及预览有效时刻，用户确认后调用 `/api/development/gm/mail/send`。发送只更新共享邮箱摘要，不触发库存/钱包校准；玩家领取后的入账归 MailSession 和主导航处理。多人/白名单/黑名单/整区入口只属于服务端运营工具，不在客户端 GM。

编辑入口为 `Assets/Game/Editor/ArenaUiBuilder.DevelopmentGm{,.Mail}.cs`，调用 `ArenaUiBuilder.GenerateDevelopmentGmWindow` 输出同 GUID 的 `Res/Prefab/DevelopmentGmWindow.prefab`，地址仍是 `development/gm-window`。新预制绑定 `mailPanel/mailCompose/mailPreview`、四个滚动区域 `mailTemplates/mailResources/mailAttachments/mailFrozen` 与纯文本 `mailFrozenText`；业务 Binder 不挂预制。

纯逻辑 `GmMailIntentTests` 已通过同一测试源的 .NET10 断言适配运行，实际 RED 为「预览期间 form 未锁」断言失败(exit1)，GREEN 覆盖预览/发送锁定、双击单次提交、关窗、丢回执、同 request/preview 重试、明确再发与关窗后迟到成功仍通知共享邮箱。`GmMailApiTests` 验证类型化自发草稿不带收件字段、send只带冻结意图和稳定错误不回显正文。独立 `.6:7728` QA账号的真实目录→预览→发送→同请求重试返回同delivery/batch，发送前后全部钱包/材料resources完全相同，未领取该信；原始实服回执在 `api-green.log`。命令入口及日志统一见 `.artifacts/mail-system-review/gm-tests/{GmTests.csproj,red.log,green.log,api-green.log}`。

复审实际发现 `GameButton.Bind` 随隐藏区域 `OnDisable` 解绑，切模块返回后预览无响应。`GmMailBindingTests` 先取得有效 PlayMode RED（预览请求 expected1/actual0），改为随开窗作用域清理的 `Listen`、保留业务意图提交门闩后，图形 PlayMode 1/1通过，覆盖切模块、预览→修改→预览、发送→再发→预览→发送，并断言发送不调用钱包/库存校准。联合图形 EditMode 14/14通过，包括状态3/API2/新布局4/旧GM布局5；命令是Unity `-runTests -testPlatform PlayMode -testFilter GmMailBindingTests` 与 `-testPlatform EditMode -testFilter "GmMailIntentTests|GmMailApiTests|GmMailLayoutTests|DevelopmentGmLayoutTests"`。回执为 `gm-tests/{binding-red,binding-green,edit-green}.{log,xml}`，无许可阻塞冒充失败测试。

制作后已实际逐张查看 `gm-tests/screens/gm-compose-{1080,4k,narrow}.png`、`gm-preview-1080.png` 与 `gm-sent-1080.png`，确认 1920×1080、3840×2160和1440×1080布局、模块分类、草稿、冻结预览及成功回执清晰且无重叠；标签字符串按纯文本显示。上述图形使用受控API响应及独立GM窗口，只证明该页的布局/交互，真实发信及余额证据独立记录，不冒充原生登录整合实测。新页此前不存在；旧 GM 图片仅作已认可风格依据。原生整合、本轮邮件热更分发尚未执行。未新增专属动画/音效，按钮复用现有反馈；本页按钮听感尚未实听。

11/27首次原生候选内容38（源码`b9c12fcb`）实际激活后，维护模板预览请求在隔离`.6`返回HTTP200，但原生仍停留草稿页并显示连接失败，25秒等待冻结预览超时；未出现send，未宣称发信/分发验收通过。证据为 `.artifacts/mail-system-review/native-mail/runs/{qa1080,qa1080-diagnostic}/` 的player日志、首图及延迟桌面图。同源Mono Editor对真实`.6`的新QA账号预览回归1/1通过，直接解析mail/reward及Binder可发送状态均有效；见 `gm-tests/native-preview-live.{log,xml}`。该Mono日志另有递归`MailReward.children`的序列化深度警告，是否造成Native失败仍待诊断，不能据此直接改DTO或替换序列化器。新增`GmMailLiveTests`仅在`ASTRAL_GM_MAIL_LIVE=1`时用新账号执行这条隔离预览，不发信。诊断补丁只在Development、HTTP(S)回环和显式`-astral-mail-smoke`同时满足时记录API阶段、异常类型/调用栈及预览字段存在bits；不记录异常Message、响应内容、标题正文、身份值或凭据，普通运行不输出。门槛测试与既有纯逻辑/API回归实际通过；下一次Native候选内容39由协调者构建及执行，诊断本身不代表修复完成。

候选39已实际定位`phase=validate;decoded=True`、预览/区服/玩家基础字段存在、人数1，但`mail=False;rewards=False`（`native-mail/runs/diagnostic39/player.log`）。修复统一覆盖GM及玩家MailApi：沿现行SummonApi使用已安装/母包保留的Newtonsoft JsonConvert普通读写重载，绕过Unity原生TypeTree；保持服务器允许的八层`MailReward.children`完整树，不新增JSON库或AOT，不改模板规则。非法JSON转固定IOException，诊断门槛和未决请求语义保留。`GmMailWireTests`在旧实现实际RED2/2（Mono虽读到末层但出现2/3次TypeTree深度警告）后验证深层leaf数量137、list/read/claim/GM预览及复合回执；回执在`gm-tests/wire-depth-{red,green}.{log,xml}`。Native最终修复闭环和内容40签名分发状态由协调者随后记录；不得将该Editor验证写成已Native交付。

在 GM 的「锻造」页依次选择部位、装备等级、品质、套装和主属性，输入强化等级，页面会预览主属性数值，显示已经解锁的副属性行。每行选择属性、填写累计掷数和最终数值，百分比属性直接按百分数填写。70、85 级装备可选 +0 至 +15，90 级固定 +15。一次可生成 1 至 10 件。界面从当前开发服获取规则，检查重复属性、数值区间和可分配掷数，成功后再次进入背包可查看装备。缺少锻造规则的旧服会显示不可用。服务端的 15 项规则和接口测试已通过，Windows 开发母包中的可见性、生成、关窗返回与库存刷新需在目标版本实测。[锻造规则与验收范围](../../../../Server/README.md#开发-gm-自定义锻造)

点击「生成」后，数量、强化等级、属性行和生成按钮会锁定。若回执丢失，按钮变为「重试原请求」，沿用原请求 ID 和完整配方。收到成功回执后可编辑下一件。PlayMode 用例 `GmActionsRetryAndRefreshTheAccount` 拦住一笔两件的请求，尝试点击数量框改为八件，再模拟 HTTP 503 和重试。修复前提交期间仍能编辑，修复后第一次和第二次请求的完整内容相同，界面始终显示两件。两次结果分别在 `.artifacts/equipment-manage-followup/revision/gm-forge-freeze-red.xml` 和 `gm-forge-freeze-green.xml`。

GM 的帮助图标与文字共用一块深色按钮背景。按住拖动可以将入口放在安全区内，轻点打开。位置随本次登录会话从大厅带入战斗及带回。资源与库存共用可伸缩的左列，收起库存分类后，搜索框和列表自动向上填充。图形回归以 12 种资源覆盖长列表，验证 720p、810p、1080p 下能显示至少六个完整条目并能滚到末项。本次反馈和改动前后截图在主工作区的 `.artifacts/gm-r34/reported-list.png`、`.artifacts/gm-ui/` 和 `.artifacts/gm-r34/screens/`。

登录及大厅到英雄页共用 `ScreenFadeTransition`。加载期间保持全黑，目标准备完成后淡出遮罩；取消或失败会清理遮罩并恢复输入。普通背包入口遵循原录像直接切页。[录屏和回归](../../../../Docs/Delivery/ScreenFade.md)

普通装备原生回归也会读出背包中头盔的描述和分数，再打开单槽候选，要求两处数据一致后才继续穿脱。

原生双端房间回归在主页启动成功后驱动操作。房主确认热更已激活且已经入房，脚本才以同一安装缓存打开第二个客户端。每个进程分别检查消息和成员数，再自行退出。

普通装备的原生回归可用 `Tools/TestWindowsEquipment.ps1` 运行。`-Player` 指向隔离测试安装中的 Windows Player，`-ExpectedRelease` 指定待验签名内容版本，`-Endpoint` 指向显式开启训练装备的本机开发服。脚本以独立访客从背包筛选头盔，再点英雄空槽，选择同一件装备并配戴。回到英雄页后，再点已穿槽，从单件详情解除配戴，检查生命增加 80 后还原。

角色资源收集清单纳入萝季、席可、维德瑞和亚敏的三技能切入描述与 78 张原生帧。战斗场景的显式引用与内容包使用同一份导入结果。[录像与依赖核对](../../../../Docs/Delivery/S3VideoReview.md)

模拟战结算的确认按钮先读取当前房间成员关系，仍在房内就直接恢复原房间，房间已经关闭则返回目录。旧局的选禁 ID 会在这一登录会话内跳过，直到房主开启新局。[返回流程回归](../../../../Docs/Delivery/BattleAndSummonR23.md)

演示场景的 Echo 和游戏主页共用本机游戏服务 `http://localhost:7728`。进程环境变量 `ASTRAL_FOUNDATION_URL` 可覆盖场景中保存的地址。

正式 GameHome 先由母包完成登录、选服与更新，再调用 FoundationEntry。YooAsset 的 `entry/theme` 和活动背景由 Luban 源表及收集器登记，随签名资源发布。 [启动和更新边界](../../../../Docs/Development/GameEntry.md)

`Scripts` 定义 `FoundationEntry`、普通 C# `FoundationWindow` 与 `FoundationWindowBinder`，`Configs` 保存 Luban 演示生成物，`Res` 保存字体、窗口预制体与示例资源。场景位于 `Scenes/FoundationDemo.unity`。

YooAsset 包 `Foundation` 提供下列业务资源。构建另外生成代码清单、业务程序集和母包 AOT 补充元数据。

- `foundation/demo-config` 提供 Luban 生成的演示行。
- `foundation/demo-localization` 提供 Luban 生成的简体中文业务文案。
- `foundation/demo-resource` 提供可见的文本资源。
- `foundation/foundation-window` 提供只挂通用 BindingMap 的窗口预制体；普通 C# FoundationWindow 通过 UIViewRegistry 注册、加载并访问其组件。

GameHome 在点击「更多」或「背包」时加载对应预制体，进入英雄或背包后查询当前区服的持有实例。更多抽屉的遮罩关闭后恢复主页竞技场入口。页面退出取消加载并释放视图和资源。收集地址为 `home/more-menu`、`home/hero-inventory` 和 `home/hero-art`。

正式 GameHome 导航在进入选禁时才加载 ArenaDraft 和角色预览资源。Foundation 母包的内置场景为 GameHome。从当前 Foundation YooAsset 包预载 `battle/online-transition` 和 `battle/online-scene`；选禁完成且权威快照有效后，才在闸门遮挡下激活对局。Windows 冒烟脚本的 `-Preload` 选项演练预载及正式衔接。新增场景加载服务属于 AOT 层，0.1.9 及更早版本需安装新 Windows 母包。

窗口每次打开建立新作用域，关闭时取消请求并释放资源、事件和动画。GameHome 入口作用域持有竞技场 HTTP 客户端，退出入口时统一取消请求并释放连接。演示文案使用 key，默认为简体中文，语音选择独立。详细启动、更新和构建步骤见 `Docs/Architecture/Client.md`。

`AssBunCollecSett16F1.asset` 同时保存 CharacterLab 包的收集配置。十名角色接入后，角色实验室组由导入清单重新生成，继续使用原稳定地址和角色分包规则。见[十名角色接入](../../../../Docs/Delivery/TenHeroRoster.md)。

共享的 YooAsset 收集器配置另有 CharacterLab 包，梅赛德丝基础皮肤 S3 的 21 帧和帧时长描述已登记在该包。详情见 [立绘回归](../../../../Docs/Delivery/MercedesS3Cutin.md)。

CharacterLab 的 YooAsset 收集设置由编辑器按导入清单维护，本次增量包含 c1010 的依赖。

卡琳 c1011 已接入角色内容；三技能、音频及已知缺项见[角色扩充手册](../../../../Docs/Development/BattlRostExpansi6365.md)。

萝菲 c1019 已接入三张演出图及原版日语。新增原版 voc3 银行，战斗按阵容选择；裂伤有效生命独立于基础面板。规则、表现诊断与音频来源见[角色扩充手册](../../../../Docs/Development/BattlRostExpansi6365.md)。

实验室 YooAsset 收集配置已接入第 21–30 名角色及相关依赖，已有地址和 GUID 保持一致。 [角色批次](../../../../Docs/Delivery/Roster2130.md)

正式启动使用 Home/Scenes/GameHome.unity，FoundationDemo 场景保留作诊断。Foundation 包新增 HomeArena 收集组及两个业务程序集。 [启动与模拟战](../../../../Docs/Development/ArenaLobby.md)

正式主页、模拟战目录及房间切换使用现有 `WindowCoordinator`。启动根拥有窗口协调器、内容加载和竞技场会话生命周期。旧 Foundation 诊断窗口仍使用 `IClientWindow` 注册入口。
正式启动的 Windows Canvas 提供 `DesktopDisplayMode`，由 Home Binder 显示切换入口。Arena 房间的表情浮层与其他窗口共用启动阶段创建的 `WindowCoordinator`。

BP 复用主页 `WindowCoordinator` 统一管理选人筛选浮层，窗口退出释放筛选订阅；选人舞台本身不显示返回箭头。

Windows 双端联机验证应为独立访客会话。开发 Player 测试入口使用预生成房间，按实际房主或客席身份进入同一场战斗，验证双方座位、回合时钟和事件同步。

Windows 开发包同时传入 `-astral-startup-smoke -astral-summon-smoke` 可用回环测试服检查召唤入口。检查会等待两个卡池就绪及伊赛丽亚技能预览显现，再切到誓约池，确认技能收起并显示七人愿望单立绘。通过时写入 `ASTRAL_SUMMON_PLAYER_OK`。

Windows Development 客户端在回环测试服上可使用 `-astral-startup-smoke -astral-summon-resize-smoke`。使用专属访客十连并切换原生窗口尺寸，成功写入 ASTRAL_SUMMON_RESIZE_OK 和 ASTRAL_SUMMON_PLAYER_OK。

使用 `Tools/TeWindoAreRoEven6E70.ps1 -Player <客户端程序路径> -ExpectedRelease <版本号>` 验证已打包的房间界面。传入发行目录中 `client/AstralOath.exe` 的路径。脚本以独立测试身份启动两个 Windows 图形进程，房主从主页创建临时房，客方从目录加入。双方各发一条消息，在实际聊天列表检查各显示一次，并验证成员数和离房。成功记录在 `.artifacts/room-events-player` 下。此开关限定 Development 客户端及回环服务。

第 31–40 名批次将实验室收集清单扩大到 3722 项。第 41–50 名新增 1114 项，合计 4836 项。角色实验室构建输入校验读取相同的收集器、地址及资源目录。[第 31–40 名角色与实测记录](../../../../Docs/Delivery/Roster3140.md)

第 51–60 名新增 1,253 个收集地址，清单现含 6,089 项。塔玛林尔的两种战斗模型与对应时间轴分别登记，旧地址继续解析到原资源。 [本批角色交付](../../../../Docs/Delivery/Roster5160.md)

第 61–70 名新增 1,199 个收集地址，现有 7,288 项。原有 6,089 个目录项逐字段核对一致。 [批次记录](../../../../Docs/Delivery/Roster6170.md)

### 登录后首次进入英雄、背包与召唤

登录准入成功后，`StartupNavigation` 用全屏黑幕遮住主页并拦截输入，在同一个登录生命周期内准备更多菜单、英雄和背包共用的库存视图、召唤视图以及四份美术目录。三个视图各创建一次，页面打开时才绑定按钮、创建角色演出、RenderTexture 和条目。登录取消或首页加载失败会移除黑幕并释放已取得的句柄。

账户首次读取最多等待五秒。英雄库存、神器库存、普通装备库存和召唤状态各发一次 GET。PlayMode 从正式 FoundationEntry 打开背包、英雄、召唤共请求 12 个资源地址，其中 7 个用于首次进入这三个入口。单项读取失败在进入该入口时重试。召唤首读快照只用一次，超过 30 秒或跨免费刷新、卡池边界时重新读取。测试见 `HomeStartupPreparationTests`。

### 主页与竞技场的会话缓存

登录黑屏期间并行取得英雄、神器、普通装备和召唤首屏数据，并预解析默认持有英雄的立绘。英雄页、背包和竞技场目录在同一个 GameHome 场景中切换。持有数据、页面资源、已经解析的英雄立绘由该账号本次登录持有，进入及退出战斗场景后继续复用。关闭页面释放演员、摄像机、渲染目标和页面事件，退出登录释放会话缓存。召唤和保管箱领取取得权威回执后，按实例 ID 把实发奖励加入对应库存。服务端明确拒绝时保留原库存，提交后失联等结果不确定的情况立即发起权威校准。神器穿脱、强化、锁定和出售沿用神器库存失效机制。召唤横幅与免费重置时间保留原有时效检查。[导航与账号隔离](../../../../Docs/Delivery/HerLayoANavigati174A.md)

普通装备在当前登录持有带版本的快照。穿戴、替换和卸下成功后，权威回执直接更新缓存。重复送达的旧版本回执不能覆盖新值。窗口回到前台时，用 HEAD 和已知版本验证装备库存。304 保留快照，版本变化才补读并通知打开的装备页。写入冲突或提交结果不确定也触发装备补读，英雄和神器继续使用各自快照。

### 邮件登录协调（11/27，联调中）

`StartupNavigation.Mail.cs`在登录作用域创建MailApi/MailSession，订阅失效、确定回执与已发送但结果不明事件。初次摘要读取限5秒，订阅断线由Mail重连补读；正文和列表是独立overlay，关闭保留底下原页面。领取/不明结果使FirstReads失效并原地刷新现有Binder，不能通过重开页面丢弃页签、筛选、实例选择或滚动。此项正与Home/Summon联合回归，尚非原生分发结论。

`MailEntryBinder.cs`为缓存顶栏持有页面作用域监听，避免GameButton.Bind在更多菜单隐藏后解绑导致第二次点击失效；手动监听同样在页面销毁时移除并防重复打开。真实Unity失败1项→绿色1项回执在`.artifacts/mail-system-review/tests/header-reopen-{red,green}.xml`。图标和角标共用MailEntry嵌套预制，生成源ArenaUiBuilder.HomeMoreLayout；MailWindow由独立sorting100 Canvas持有，开发GM为150。登录退出销毁portal、取消订阅与未决请求。

同一原地刷新也用于开发GM资源写后的页面校准，GM关闭后不再重建英雄/装备/召唤页面；登录缓存先失效，真实材料和钱包重新读取，再补邮件摘要的独立资源revision。邮件发送本身不触发此发奖校准；仅领取/写入资源才改变真实数据。

原生邮件诊断额外验证第二HTTP生产者投递后的事件流自动摘要/角标更新，准备信回执不直接写可见MailSession、不用手动摘要刷新掩盖通知失效。使用`-astral-arena-battle-smoke -astral-mail-smoke`；该显式Development回环诊断创建独立测试访客，不修改正常账号，不将同进程两个HTTP实例称作两个独立Windows进程。

内容40原生已实际完成14个状态与余额断言，但末尾验收JSON仍以JsonUtility写入，跨程序集initial/final摘要漏写，外部脚本因此正确拒绝通过。仅诊断回执改用同一既有JsonConvert路径保留摘要，重新构建更高内容41，不覆盖40签名。历史失败在`.artifacts/mail-system-review/native-mail/runs/final40-qa1080/`；最终结果以41原生重跑为准。

### 主页资料和公共频道组合（11/28，R44候选）

`StartupNavigation.Social.cs`按登录拥有PlayerProfileSession/ChannelChatSession。首次读取限5秒；新账号默认频道1，有收藏时仅新登录优先进入收藏频道，打开/关闭抽屉保留当前频道。聊天观察由登录Owner启动，正文、关键词和令牌不进诊断日志。本人资料回执立即更新Home名字/头像，未知Rank/经验不伪造值。普通角色页、召唤、背包、邮件及更多菜单顶栏共用ChatEntry原素材预制，页面监听在自己的Scope解绑；缓存Mail入口只由每次Mail opening持有，避免底下页面扫描后让聊天越过Mail关闭仍残留。

资料、聊天和通用未完成提示分别使用`SocialPanel`的独立WindowCoordinator/BindingScope及Canvas层。未完成提示盖住更多菜单，点击关闭恢复原菜单；聊天头像打开共用只读资料页，关闭只回到原聊天。退出登录或父页面关闭立即取消输入/加载、销毁portal并释放资源，不用主协调器的单一overlay强行替换原窗口。Common只保存FeatureNotice素材预制，普通View/Binder留在既有热更FoundationDemo，Home通过回调访问业务模块，未新增Common/AOT类型。

正式原生诊断使用Development显式`-astral-social-smoke`且严格限制`127.0.0.6`，入口`SocialPlayerSmoke`及`SocialChatSettingsSmoke`。它创建独立QA身份，真实UI修改昵称/问候语/隐私并用独立API核对，测试主页及更多所有灰入口、两账号文字/原表情和事件流入站、头像只读资料、收藏/频道/通知/关键词/透明设置及重开。25状态截图是Player帧缓冲，另保存召唤12帧连续idle及实际七个RT尺寸、名字几何斜度、短时idle帧间隔；不把HTTP第二账号称作第二个Windows进程，不把诊断断言当视觉或人工试听通过。输出必须为D盘新目录，失败保留证据且不覆盖旧回执。

当前真实联合Editor53/53、Play14/14通过；修复前布局三项、关键词慢回执/不确定回执、TMP斜体及首次诊断编译失败均保留。主服务安全切服、签名构建和Native实包仍待协调者执行，结果入口见[本轮参考和边界](../../../../Docs/Development/HoProfiChReferen9C52.md)。

### FeatureNotice 原素材复核（R45候选，11/28）

用户否定44受控提示候选后，按同一录像61.5秒稳定帧重新查看并测量；原版版本、发布日期和可见倍速未知。`ArenaUiBuilder.FeatureNotice.cs`不再复用`msgbox.csb`的共享决策面板，改用`msgbox_renewal.csb`自己的`renew_popup_bg_2.png`（cap54/54/148/302，节点opacity229）。上横线`_bar_23`（cap30/4/14/4、opacity127）和下横线`_bar_2`（cap32/4/34/2、opacity51）分别九宫格，保留原菱形端部；旧实现把74像素图直接拉至960，且上下用了同一图，不能只因已找到原图就判还原通过。

`Tools/Arena/ImportFeatureNotice.py`只导入五张该用途图，先把节点opacity并入PNG，再将白色装饰覆盖率转换到Linear；渐变、暗影RGB和`_dim`的源色保留，运行时Image白色不重复乘节点opacity。已有`_bar_23`和关闭箭头meta GUID保持。原图/修前及源节点、像素测量保存在`.artifacts/home-social-visual-fix/notice/`。同片静态邮件白图标原版透射约0.208，旧候选约0.525，旧`Black(.76)`把sRGB透明度意图直接当Linear alpha；本候选转换该透射并恢复原`_dim`/127。额外遮罩的运行时语义仅是录像校准，不声称源CSB包含该常量。

原CSB的380初始高度与录像稳态运行尺寸不同；按实际稳定帧取390原设计单位（585项目设计单位），标题、上下线、正文和关闭区域按高度归一摆放，关闭文字采用原帧测得的蓝灰而非旧中性136灰。这些是候选参数，必须由同一背景/相机的实际捕获比较确认。离线像素/切片合同已实际3失败→3通过；专用`FeatureNoticeSourceVisualTests`旧预制3项RED由协调者实际运行，当前生成、受影响功能和画面GREEN仍待统一Unity。此次修改进入更高内容R45，不覆盖已签名44；未声称Native或声音试听通过，现用服务/数据库升级仍待审批。

### R47追加：提示淡变与UID

FeatureNotice进入0.18秒、退出0.16秒，用CanvasGroup与unscaled时钟平滑渐变；关闭动画结束再通知窗口释放。每次Open独立BindingScope，重开/父销毁取消旧动画且不让旧回调关新窗。大背景启用已有KeepBrightnessOnPress，不改变Common/AOT。时长是本项目参数，原片61.5秒仅支持稳态外观，不假称逐帧测得。用户明确免回归后未运行新的界面/连续视听验收；本轮仅生成预制与构建打包。

## 竞技场实机验收入口

R58 的 Windows 开发包可以用 `Tools/LocalPlay/TestR54NativeBattle.ps1 -ContentVersion 58 -Growth` 在 7867 隔离服跑英雄养成。该命令创建独立游客，通过开发服本人 GM 接口配置金币、企鹅、花与两种灵药，然后操作实际英雄和背包按钮。企鹅满级后用花升星，再用飞翔、觉醒灵药。每段在声音起始后的 240、366、489、777 毫秒附近拍摄正常玩家画面，记录实际取帧时间，检查前景 RenderTexture 已创建、结果可关闭、原页面恢复，以及服务器星数、觉醒和实扣。画面判断需要打开截图，旧装备验收不构成养成前置条件。

`StartupNavigation.ArenaPresentationVerification.cs` 在显式开发参数和回环测试服下，从正常的竞技场按钮、商店商品卡、频道奖励图标依次采集画面。实机结论还需检查截图内容、尺寸及当前签名版本。路由、原片与样例在[竞技场重做记录](../../../../Docs/Delivery/ArenaVisualRework.md)。

返回主页时异步刷新本人资料，离开即取消读取。竞技场 `ReadTowerRoster` 和副本 `ReadDungeonHeroes` 共用 `ReadFormationRoster`，并行读取当前账号的英雄、装备、神器快照及配置，按实例 ID 汇合穿戴信息后直接写入各自的名册。副本无需先创建竞技场名册或逐个扫描英雄配置。成长、套装、神器等级与管理装备沿用相同的战力计算。资料加载失败由编队读取流程呈现错误，避免把暂缺资料的战力显示成零。

只有没有穿装备和神器的英雄，才会在同一次读取中按模板、等级、星级和觉醒等级复用基础战力。名册按背包顺序输出，收藏、代表英雄和技能强化仍逐实例填写。装备与神器索引每 32 条、英雄每 16 条检查一次本帧耗时，达到约 2 毫秒时让出主线程，恢复后检查页面取消信号。复用范围限于此次快照，关窗或再次打开均不保留计算结果。用 `HeroEquipmentBonusTests.FormationRosterKeepsInstancesSeparateAndYieldsOnExpensiveWork` 检查大量同模板实例的战力、套装、顺序及分帧取消。

普通关卡挑战收到服务端创建的战斗后，通过 `BattleOnlineLaunch.LoadTowerAsync` 启动竞技场关卡场景。输入为服务端冻结的双方真实阵位，允许中间留空。结算及返回使用关卡回调。模拟战与角色试用继续使用各自的启动入口。

开发包通过 `-astral-tower-battle-check` 在回环测试服调用实际挑战、编队、战斗操作和结果页。专用测试账号分别覆盖胜负，队伍固定占据 1、3、4 号阵位。检查项包括领取首通资格、扣除一枚战旗、回到关卡页、点击 NPC 头像、编队筛选及搜索。测试目录使用 `ASTRAL_TOWER_BATTLE_CHECK_DIR`，测试身份仅从当前 QA 进程读取，不写入报告。

同一验收入口等待主页完成梅露铃签到，在当天首次弹出时记录 `00-login-attendance.png`，随后操作确认键和主页「活动」入口记录 `00-events-attendance.png`。分别核对 28 格盖章与服务端领取天数，同日重看前后核对累计天数和连续天数。已签到账号重复运行只产生活动复看画面。

普通竞技场的原生开发探针支持三种 `ASTRAL_TOWER_BATTLE_OUTCOME`。手动胜利 `win` 与手动失败 `loss` 都要求至少有一次实际的选敌输入。开局团灭 `opening-loss` 全程不发玩家指令，分别在敌方技能播放中和我方角色死亡演出中截图，再检查战败面板、战斗统计和返回关卡。三种情况都校验服务端阵位为 1、3、4，并分别核对存活角色和空槽的显示。阵亡英雄仍保留原始编队位置，退场后模型隐藏。共享战斗命令序号包含怪物的自动行动；玩家指令以服务端玩家指令记录单独核对。

首页更多菜单和开发 GM 弹窗由各自的 `WindowCoordinator` 与公共面板渐变控制。GM 悬浮入口独立于弹窗，更多菜单在淡入期间同时滑出。

竞技场打开英雄资料时，通过 `OpenCatalogInformationAsync` 转交选中实例或关卡的等级、星级与觉醒数。频道五星播报点击同一个资料窗，图鉴英雄使用基础星级。

2026-12-02命名迁移构建复验发现YooAsset序列化CollectPath仍为旧文件名，导致真正新母包校验拒绝。`AssBunCollecSett16F1.asset`中的7378条路径仅替换为当前物理名，7416个CollectorGUID、寻址/打包规则、分组及标签不变。`CollectorPathsTests`直接使用原生AssetDatabase核对所有配置路径及GUID，另以12份真实资产验证原有五类虚拟地址；不借路径适配器隐藏未更新的配置。原构建失败和14项中的1项真实红均保留，修后及新母包结果见本轮交付记录。

12月2日入口导航增加共用原帮助、服务端战斗记录与只读回放：按页面传帮助入口，开窗仍由WindowCoordinator和独立BindingScope管理；回放使用当前已验签 CurrentPresentation，离场取消navigationWork后释放场景与资源租约。模拟战和普通竞技场共享记录目录，ReplayCheck开发探针在FoundationEntry优先于旧arena smoke分发，但其旁路不代表普通登录/轻触流程通过。普通启动、回放与过期提示、音画和最终分发须分别留证；本轮源码/Editor/签名种子与未执行项见[入口与回放复核](../../../../Docs/Delivery/EntryUiReview.md)及[回放方案](../../../../Docs/Plans/ReplayRecords.md)。

## 首批十人资源收集

BattleRoster 收集器按轻索引、共用资源及80份角色包分别收集，共82项。新英雄跟随当前入场队伍加载，生成过程不恢复全目录场景引用。配置与实际验收见[接入记录](../../../../Docs/Delivery/HeroReleaseBatch1.md)。

2026-12-03：GM139个原内件改由GmPanelLayout按实际父容器和原VLG/Scroll布局，动态模板Caption由GmRowLayout在原节点处理。四比例15状态、9844实际矩形前后最大角点差0.000737，Play2/2及严格139四vector/2原GO组件引用/2新增doc闭包通过；原拖拽入口保持待独立迁移。没有新GO或轮询，未作音画或分发通过声明。

2026-12-03：GM拖拽入口改标准中心锚点，原根GmPanelLayout保初始右距8/父高0.67和拖后travel，原Drag指针/clamp/cancel不变。4比例64实际stage与原GM139联合回归通过，仅Entry的4vector保存改动；无新GO/组件/Meta，未打包。

## 第二批独立英雄包收集依赖

本批YooAsset收集器只追加10份BattleRoster独立英雄包条目，沿用BattleRosterRule与PackSeparately，原7506条collector保持。该设置资产物理归FoundationDemo，因此文档门禁要求本README同批更新；这只是角色分包依赖，不更改演示UI。


## 2026-12-04 第三批十人接入（Rules20）

开发入口随100人目录消费同源Rules20。公开Form/命令保持三槽，内部隐藏技能不应出现在手动指令候选；不存在通过动画回调结算战斗的新增入口。现用服务与客户端未因本批验证切换。 采用、提交和发布状态及完整证据见[第三批记录](../../../../Docs/Delivery/HeroReleaseBatch3.md)。本批源码接入与现用试玩分开记录；未打包或切服。


## 2026-12-04 第四批十人接入（Rules22）

YooAsset设置仅追加十份独立BattleRoster包和CharacterLab遗漏地址，保留旧7536条全包收集字段。仅本批37张PNG应用原标准导入设置，9052份meta中其他9015份保持；不修改演示场景或预制。 完整分项验证与未执行边界见[第四批记录](../../../../Docs/Delivery/HeroReleaseBatch4.md)。本批未打包或切换现用服务。

## 2026-12-05 第五批十名英雄（源码接入）

本批 collector 只追加253个收集块：243项 CharacterPresentation 资源与10份 BattleRoster；保留旧收集器字段、规则及 GUID。

本次为源码接入，未发布 Player。分项证据与边界见[第五批记录](../../../../Docs/Delivery/HeroReleaseBatch5.md)。

## 2026-12-05 第六批十名英雄（Rules25）

正式配置生成与访问器已验证130人目录；无关演示数据同源生成，原生演出分项验收不替代完整玩法或录像帧等价。 [完整验收与边界](../../../../Docs/Delivery/HeroReleaseBatch6.md)。


## 2026-12-05 资源62：原生验收与失败关闭

召唤功能探针按真实页面状态等待愿望单和确认框淡出，不能在Binder仍busy时连续发下一步按钮事件；所有等待沿用生命周期取消。失败启动已Dispose登录owner后，ServiceRegistry仍可能借用IAppShutdown，关闭使用缓存token判断是否还需Cancel，继续完整执行scene→scope→archive释放并保留真实卸载错误。两个新增真实界面回归先双RED后通过，连同原有关闭等待/失败重试共4/4；使用已有只读导出记录，未伪造缺失夹具。仅热更业务层变化，母包AOT、共享战斗与服务端不变。

升级全屏弹板以项目已有的深蓝渐变与成长徽记作主视觉，底部显示该场塔战实收的行动力。体力购买后用已确认回执更新商店余额，并打开和邮件共用的单项领奖条。

旧版历史下载探针只用于复核旧构建，不能作为当前版本的验收依据。旧开发构建的显式 `-astral-startup-smoke -astral-rank-probe` 入口只播放原升级资源；`-astral-startup-smoke -astral-cloud-replay-probe` 只接受本机已固定哈希的双 HTTP 历史导出，使用正式归档提供器进行空缓存历史下载、逐操作回放，以及真实 Returning／卸载后的升级上下文检查。两者均不登录、不读取账号凭据、不调用游戏 API；普通启动及非开发构建不能进入。验收输入、截图和输出目录属于 D 盘 artifact，不随 Player 或 Git 分发。空间预算复用启动注入的原生平台实现，禁止重新使用已知 IL2CPP 不支持的 `DriveInfo` 路径。通过范围和仍未复现的异常必须在交付记录中分别列出。

升级舞台在 Returning 回调中创建时，战斗场景尚未卸载。`RankUpPlayback` 将独立根舞台显式移到输出 UI 所在场景，保持世界空间投影与原动画；之后仅由升级窗口自身作用域销毁，避免战斗卸载后仍收到 Canvas 渲染回调却已丢失骨骼网格。`RankSceneTests` 覆盖普通／持久 UI 的场景归属、卸载存活、原图形绘制及关闭释放；真实 Native 组合验收结果另记交付文档。

## GM 物品图、搜索与关卡解锁

开发 GM 的资源目录使用服务端配置中的中文名称、图标身份和品质；零余额物品仍可搜索、设置余额。英雄方图复用 HomeHeroArt 的原头像，神器和装备复用现有目录图，资源图由登录作用域持有的背包素材提供。发放或设置成功后保留类别、搜索、选中项和当前滚动位置，主动切换类别或修改搜索时回到列表顶部。

资源页的“竞技场跳关”输入目标可挑战关卡，范围来自当前服务端配置。它只推进当前账号的可挑战上限，不补发奖励、不伪造通关，也不直接改变排名；较低目标不会撤销已有解锁。配套服务须先应用 `051GmTowerUnlock.sql`。作者窄刷新入口为 `AstralOath.Editor.GmIconAuthor.RefreshRows`，只配置原 GM 模板的方形卡片与原滚动区的原生网格；全量 GM 作者同步同一配置。真实测试、图片及当前验收状态由本轮交付记录给出，旧 GM 截图不代表新增图标已验收。

GM 刷新也复用 `DelayedLoadingHint` 的共享 350 ms 延迟，读取中立即阻止重复提交；快读不闪加载文字，当前窗口关闭后旧计时不再回写状态。购买获得物品提示的图标与音效由提示自身作用域持有，购买窗口关闭后按已确认的 Resource/OfferId 重取原 Artwork，显示流程不重新购买或发奖。

GM 目录使用整项方形卡片网格，原图为主体，名称与持有量分行显示。选中项由金色边框表达，卡片保持可交互，避免把选中当作不可用而压暗图文；重复点击当前卡片保留已填数量。切换其他物品或服务端刷新后，输入仍按当前物品的余额或默认发放数量初始化。源码、画面与最终分发状态以本轮交付记录为准，旧长条方案不构成整卡网格验收。


## 英雄资源维护

正式角色表与实验室文案由统一配置入口生成，再同步所属资源引用。额外动作的显示名与公开被动名使用各自稳定 key；更新生成二进制时保持输入表、访问器和读回结果一致，不手改二进制或生成结果。

## 副本开发检查

隔离开发 Player 的 `StartupNavigation.DungeonCheck` 通过根画布相机和实际事件命中完成交互。配队分开记录页面可见与四人模型就绪时间、开战费用文本、名册展开及收起截图。费用截断、按钮被遮挡或无法返回敌情均会中断该次检查。

## 副本跑动与结算衔接

StartupNavigation.Dungeons 在配队页作用域内管理预载，开战时将已准备的资源交给战斗入口，取消和离开时释放。StartupNavigation.DungeonBattle 按战斗标识交接结算。Windows 开发检查在 DungeonCheck 中分开记录进场、跑动、末击、死亡尾效、CLEAR 和奖励出现，缺失的阶段不能当作实拍。

## 配队和开战性能

隔离 Windows 副本检查以真实按钮按下至开场遮层打开计时，另计第一回合可操作时间。离开回到难度页后复进一次检查四个角色完整出现和释放，复进不发起第二场挑战。测试账号、回环服务、签名资源与指定分辨率限制不变。

## 副本准备页揭幕

`StartupNavigation.Dungeons.cs` 在创建准备页时并行请求角色索引与配队共用美术。用新页生命周期接收首队绘制结果，再交给既有黑幕揭示页面。只等待已选队员，不等待后台战场、其他队伍或全名册。失败或预览等待超过 15 秒时放行并保留返回操作。旧页取消不会提前揭幕。

## 副本选关与准备页

难度和配队往返由 OpenDungeonPage 在渐暗时并行创建未激活预制及加载页面资源。遮罩全黑后才交接 BindingScope，配队等待首批模型实际绘制后再揭开。加载取消、失败或旧页关闭时分别按准备期和页面期释放资源。快速路径渐暗 100 毫秒、渐亮 80 毫秒，完整导航为 240 和 200 毫秒。所有时长从各自开始计时，长帧逐步补齐，游戏暂停时也可完成。

准备页复用本次读取的队伍与拥有英雄映射，把已保存队伍涉及的模板交给场景预热。阵容预览和实际参战仍只提交当前选择，无额外队伍请求。
