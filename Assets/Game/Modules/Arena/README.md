# Arena

普通竞技场配队沿用[通用英雄条的刻印和锁标](../../Common/README.md#英雄条刻印档位)。模拟战基本规则在本人选人名册中显示开局冻结的刻印档位与保护锁。征召模式、预禁用网格、已选站位及观战或对方可见的公开信息不显示个人锁标。字段缺省时隐藏对应标记。

重铸界面与背包沿用通用中文标签库。装备背包整理条件的 `home.gear.sale*` 文案由 `Configs/ArenaZhHans.json` 提供，输入和筛选由 [Home 模块](../Home/README.md#背包整理和神器星级)处理。`reforge.*` 用于按钮、筛选、报价、材料详情和结果，`reforge_crystal` 的背包名称与服务端登记一致。

普通竞技场以列表返回的旗帜余额作为初始值，`ArenaTowerBinder.BindFlagChanges` 在页面存续期间接收钱包变动。在列表或备战页购买旗帜后，当前队伍的费用和出战条件同步更新，旗帜充足时补做阵容预热。空队、重复英雄和写入中等限制仍由通用配队组件判断。

竞技场和备战顶部的旗帜条沿用公共钱包 UTC 快照。旗帜未满时展示恢复进度和长按倒计时，满额隐藏进度，仅保留补充周期。恢复文案由 `Config/Shop/Labels.json` 同步到 ArenaZhHans。

模拟战要求账号达到 40 级且至少有 10 名不同的可选英雄。点击不满足资格的入口，或服务端拒绝后刷新仍不满足时，使用同一条通用底部提示。保留关卡状态和上局奖励。

共用中文表的 `home.growth.combineHint` 和 `home.growth.materialsChanged` 供英雄升星页提示低级花折算比例和库存变更。比例由共享规则传入。

`ArenaZhHans.json` 的 `home.gear.sale*` 供 Home 背包出售确认、成功提示和粉末详情读取。件数和金币数通过格式参数传入，名称共用物品词条。

共用中文文案表中的 `summon.group.*` 包含组合召唤首抽锁定提示、底部规则及个人倒计时。选择页与卡池页通过召唤模块读取，活动时间和锁定状态来自服务端。

灵药选择页共用中文表内的 `bag.growth.eligible` 与 `bag.growth.confirmPotion`。前者显示筛选后的可用人数，后者按英雄名、等级、星级、觉醒阶数和灵药名生成确认内容。

## 编队详情

普通竞技场在出战前通过 `ArenaTowerBinder.ShowImprints` 打开与副本相同的刻印弹板，只操作己方当前选中队伍的持有英雄。防守记录仍只读。模拟战布阵保留换位操作，基本规则与征兆模式均按四个脚位划分点击区域，避免前排遮住后方换位按钮，不改变角色和底座的绘制顺序。

竞技场沿用公共编队面板，查看已拥有的英雄时传递实例 ID，以便按实际技能强化等级展示。名册的加减按钮保留竞技场原有语义。副本的已上阵提示仅用于副本备战。

## 竞技场编队布局与侧栏

普通竞技场编队使用 [TeamFormation](../../Common/Res/Prefab/TeamFormation.prefab)。[FormationLayout](../../Common/FormationLayout.cs) 分开定位双方四个角色的脚点和底座，操作热区跟随角色。副本使用独立的席位、底座和血条布局。玩家和对手的信息行分别由 TowerNativeLayout、TowerPanelLayout 排列。

工具栏灰色文字、图标、暗色搜索底图、左栏底板和右栏金线由 [ArenaUiBuilder](../../Editor/ArenaUiBuilder.TowerFormation.cs) 的 ConfigureFormationAppearance 统一设置。增量更新可在编辑器执行 ArenaUiBuilder.RefreshFormationAppearance，同步编队预制和竞技场双方第三行字号。筛选状态由 ArenaDraftRosterFilter 读取编队预制的默认文字颜色，清空条件或关闭页面时恢复。回归入口为 FormationEdgeTests 和 ArenaTowerPageTests。

## 配队进场与连续切队

竞技场列表取得推荐关卡后，并行预读名册和已保存的阵容，只在 10 秒内沿用同一批请求。竞技场列表仅暂存首队与预计对手最多八个待机模型的租约。配队接管已完成或在途的读取，首次绑定时回收未命中项，战斗预热让出首帧和入场动画。实际开战仍以用户选中并由服务端确认的关卡与编队为准。等待超过 350 毫秒显示可返回的加载页。数据到达后首绘最多等待 900 毫秒，平时保留列表到队伍就绪，左右栏与角色一起用 180 毫秒入场。

共用编队先等当前队首帧，再预绘最近一队，另准备至多四名不同的后续角色。选队时保留旧画面，待回执成功再整组替换并滚动战斗力数字。在途期间启动、加队、改阵受限，仍收集最后一次切队点击。关闭窗口终止预读与补选。切队用例为 [FormationEdgeTests](../../Tests/PlayMode/FormationEdgeTests.cs)，进场和慢网返回见 [ArenaTowerPageTests](../../Tests/PlayMode/ArenaTowerPageTests.cs)。

## 共用中文目录

[ArenaZhHans.json](Configs/ArenaZhHans.json) 中 `home.artifacts.story.<模板编号>` 用于神器背景，`home.artifacts.rarity1` 至 `rarity5` 供背包、召唤和详情显示级别，强化页使用相应的 `home.artifacts.materialRarity1` 至 `materialRarity5`。通过[神器素材导入工具](../../../../Tools/Arena/README.md#神器图册)补入新模板的简中背景，保留当前目录已校对的文字。故事取自简中词典，技能说明及随等级变化的数字取自神器配表。

`ArenaZhHans.json` 的 `summon.book.*` 供背包打开5★月光英雄自选箱时使用，覆盖选人、持有状态和二次确认。候选名单与发奖仍由服务端背包接口处理。

## 模拟战准入

竞技场的「模拟战」要求账号达到 40 级，并拥有至少 10 名不同且可选的英雄。目录入口直接读取普通竞技场列表中的 `playerRank` 与 `simulationHeroCount`。不足时留在当前界面，用 `arena.error.simulation_locked` 显示原因。不会额外加载配队数据，不改变普通关卡、商店和战报入口。服务端按当前选禁目录重新核验资格。

塔页通过初步检查后，导航先读取当前房间，再显示模拟战。若资格已失效，刷新普通竞技场。战斗记录和房间返回也走同一检查。服务端确认无房间时，目录直接加载列表，手动刷新时再读取当前房间。战斗结束回到目录时允许列表在后台继续加载，关闭页面会取消请求。

## 满编队伍轮换

竞技场与副本共用 `FormationPresenter`。首次出场仍按真实占位准备，换队期间旧队保持可见。已渲染的队伍直接交换四个席位。第三队挤出旧队的播放器后，回切可以重新取得图集租约并复用同页的待机解析结果，每帧最多为己方准备一名角色的首帧。可用播放器仍限当前四名和最近四名，暂存渲染纹理上限仍为 32 MiB。

`ThreeFullSquadsBoundSynchronousPreviewWork` 使用十二个不同的导入角色，覆盖三队两轮切换、席位完整性、重新取得租约和关页释放。测试固定可用的导入资源，单次点击耗时与整队出图时间分开记录。

管理装备的预览提示、推荐操作、多人转移与批量确认文案沿用 `Configs/ArenaZhHans.json` 的 `home.gear` 前缀。对应交互见 [Home 模块说明](../Home/README.md)。

## 队伍预览和段位奖励

竞技场、副本和选人页的编队预览从当前席位的英雄编号选择 `battle/formation/c####`。挂件随身体共用离屏相机和骨骼挂点。换位沿用原舞台，换人或关闭时先清理挂件，再归还资源。生成和检查方法见[角色资源工具](../../../../Tools/CharacterAssets/README.md)。

段位首达的天空石以领取回执为准。确认段位、分区和已领取状态后，由导航层展示顶部通用单件奖励。领取失败、重复点击或退出页面不重复弹奖。已领勾居中绘制，保留深色轮廓和下方数量。

有过场遮罩时，首批模型与后续切队共用分帧准备流程。资源并发读取，每侧每帧只创建并首绘一个新模型。复用已绘制的画面，遮罩只等已占用的槽位，加载取消时不向其他队伍回填。段位首达及周奖数量使用缩小的阴影字体材质。

## 普通竞技场段位与奖励

- 点击左侧徽章或放大镜打开「竞技场信息 → 段位情报」。徽章下方为当前段位和积分进度，红点表示还有晋阶天空石可领。积分按服务端记录的不同首通关卡数计算，每关 10 分。通关 100 关达到银牌 V，通关 199 关为银牌 I（1,990 分）。第 200 关首通后达到金牌 V（2,000 分），可领取 180 天空石的晋阶奖励。金牌 V 每周奖励为 300 天空石和 55 神秘奖牌。
- 徽章下的细槽按当前小段内的积分填充，文字显示累计积分和下一门槛。铜牌 III 达到 540 分时显示 540 / 600，填满 400 至 600 区间的 70%。晋段后从空槽重新起算，最高段保持满槽。槽底和填充复用通用方形滑条素材，文字层置于上方。现有预制可用 `ArenaUiBuilder.RefreshRankMeter` 单独更新。
- 界面按 [Ranks.csv](../../../../Config/ArenaTower/Ranks.csv) 返回的顺序分组倒排，打开时定位当前段位。仅可领取的晋阶天空石显示淡金色方形流光，直接点击天空石领取。成功后关闭流光、就地打勾、保留滚动位置并刷新顶栏，失败时可原位重试。周奖图标只供查看。重复请求沿用同份领取记录。关闭列表仍由竞技场页面接收在途回执，离开页面取消等待。
- 段位晋阶与每周奖励的数量共用编队战斗力的 `DinmedNumbers` 字体。千分位逗号与数字使用同一图集，阴影由 `SoftTextShadow` 随段位面板释放。
- 每周排名奖励列同时显示天空石、神秘奖牌。北京时间周一 03:00，服务端依据此前的累计积分确定一档，合为一封邮件。领取晋阶奖励不影响周奖。详见[服务端结算](../../../../Server/Host/ArenaTower/README.md)。
- 参考 2026-11-28 20-01-10-182 录屏 02:10 侧栏、03:04 至 03:12 段位情报、03:26 配队，录像未标明客户端版本与倍速。沿用项目关卡、赛季与连胜规则。本页只开放段位情报，右上显示当前积分。高档以积分为准，未启用原版额外的全服名次门槛。

### 模拟战选人语音

双方每次新锁定一名英雄，卡槽闪光约 0.30 秒后调用该英雄的日语待命事件。预选停留 0.20 秒只准备音频。初始阵容、相同版本刷新、跨多手重连、预禁和最终禁用均不触发。观众沿用新增锁定反馈。`ArenaPickVoice` 只持有一名英雄的语音播放器，优先复用战斗预载中的音频资源，离开页面或交接战斗时取消准备并释放。详见[录音比对与复验方法](../../../../Docs/Delivery/CombatCue.md)。

### 模拟战头像与操作反馈

目录行随房间和房主更新头像。房间内成员持有缩略图，对战席位复用相应成员的图片。换人、清空席位和关闭页面要释放旧绑定，迟到的头像不得覆盖新行。更新无关成员时保留房主已选席位。房间和频道的头像、表情及按钮由 ArenaRoomEventTests、ArenaDirectoryRefreshTests 和 ChannelChatBinderTests 验证。

## 2026-12-20 模拟战席位与战报

房主可以从成员列表选人、移出对战席或交换双方。房间成员身份与赛场两个席位分开保存，开战、准备、首选与观战按实际席位校验。服务端需使用 072ArenaSeats.sql。上方规则区从当前房间读取设置，房间状态未改变时保留成员头像及聊天。目录为空或仅一行时仍可拖动回弹，右侧保留低对比滚动条。

战报两队从首行依次显示，保留真实槽位用于统计。统计打开战斗结果界面，关闭即回到原战报。

## 2026-12-19 商店回执用语

`ArenaZhHans.json` 中的 `shop.deliveryLine.*` 分别用于企鹅、精灵之花和召唤券。其他资源沿用默认条目。`shop.voucher.delivery` 用于本项目的代金券首购提示。

## 2026-12-20 配队切换

`FormationPresenter` 会在页面初次空闲时用现有的备用模型额度准备一支相邻队伍。选中同一支队伍时直接接续准备，指定其他队伍会取消尚未完成的推测加载。每侧仍只保留四个备用模型，备用渲染纹理合计最多 8388608 像素。冷模型尚未准备好时维持旧队显示，准备就绪后整队交换。此优化减少确认后等待，并未取消请求或降低模型精度。使用 `FormationModelTests.ReadySquadAfterIdleCommitsWithAcknowledgement` 测量真实副本界面的确认到显示耗时，用 `RepeatedReadySquads` 两个用例分别测量实际按钮路径和模型重用的同步耗时。

竞技场和副本选队时，在等待服务端确认期间就开始准备新角色。每侧并行读取和解析骨骼，冷模型分帧创建，每帧最多为一个角色创建相机并绘制首帧。确认成功后复用已准备的模型，整队同时切入。选择失败会取消未完成的预载，旧队伍照常显示。可复用的模型仍直接换位。用 `FormationEdgeTests` 和 `FormationModelTests` 检查确认早于或晚于模型完成、拒绝选队、离页、缓存复用和首帧像素。

## 2026-12-19 配队首帧和换队

竞技场准备页用同一个 `FormationPresenter` 管理两侧模型。防守方只在打开时绑定，调整进攻方时不再重播防守方加载。已显示的队伍在新队员准备期间保持原样。新一组模型、职业图和等级牌一起替换，重复模板的两个位置各占一个实例。已被过场遮住的页面仍可直接准备首帧。

用 `FormationModelTests` 验证过期请求、离页和多人切换，用 `RosterScrollTests` 核对通用滑栏中线换层。

## 召唤文案

`Configs/ArenaZhHans.json` 的 `summon.moon.*` 用于神秘召唤的保底选择与换人，`summon.info.mystic_*` 和 `summon.info.galaxy_*` 分别用于神秘召唤和[月光召唤](../Summon/README.md#月光召唤)的规则及概率。`summon.draw.batch` 和 `summon.confirm.prompt_batch` 按当前可抽次数显示实际批量。神秘奖牌与银河书签分开计费，强化机会使用独立的免费文案。`summon.galaxy.title` 用来核对简中标题资源，`summon.galaxy_remaining` 保留动态次数和高亮区段。详见[召唤模块](../Summon/README.md#神秘召唤)。

## 召唤愿望单进度

`Configs/ArenaZhHans.json` 中的 `summon.wish.total` 使用参数 0 显示已选总数，参数 1 提供六位 RGB 色值。颜色标签覆盖整段进度及括号，标题保持浅色。召唤脚本与文案需同步更新。

## 临时藏书库文案

`Configs/ArenaZhHans.json` 的 `summon.storage.*` 提供英雄和神器两个分页的容量、选择、清空、领取和失败提示。数量参数由召唤模块按本次接口结果填入。

召唤页的单抽文案、保证召唤页签及保管箱空态分别使用 `Configs/ArenaZhHans.json` 的 `summon.draw.single`、`summon.info.guarantee`、`summon.storage.empty`。

## 备战选人

关卡页和资源副本共用 `TeamFormation`。角色横条接收技能强化总和、收藏和代表状态。切换候选不会直接存队，使用加号后通过位置按钮提交。关卡页保留自己的对手、排名和挑战入口。

## 大厅文案

`Configs/ArenaZhHans.json` 的 `rookie.*` 管理萌新签到标题、连续奖励说明、条件与邮件提示。格子复用 `attendance.day`，具体物品名称、介绍和数量由[签到服务](../../../../Server/Host/Attendance/README.md)提供。

竞技场塔在进入编队后准备双方出场模板，换队后替换待载列表。选择关卡和查看首通阵容不会创建战斗。战斗记录用胜方头像旁的 WIN 标记胜负，仅平局和放弃另显示状态。见[进场计时](../../../../Docs/Delivery/ArenaEnter.md)。

竞技场编队共用 `TeamFormationBinder`。卡片按英雄在列表中的绝对下标复用，切换焦点只更改层序和离开可见区的绑定。设置文案使用 `ArenaZhHans.json` 中的 `settings.*` 键。

装备的中文名称和描述在 [ArenaZhHans.json](Configs/ArenaZhHans.json) 中成对配置。使用 `home.gear.item.<文案ID>.name` 和 `home.gear.item.<文案ID>.description`，文案 ID 由[装备图册](../Home/Res/Textures/Inventory/Equipment/GearCards.gearart)指定。

装备背包的「管理」按钮使用 `home.gear.review.open`，它与整理面板标题分开维护。三个排序选项沿用装备分数和装备等级的本地化键。

已拥有英雄的编队界面通过 `FormationPresenter.BindFilter` 传入套装选项，筛选依据是每个英雄实例穿戴后已激活的套装。新增套装时同步 [ArenaZhHans.json](Configs/ArenaZhHans.json) 中的名称、效果说明与筛选文字。

战斗记录行左侧显示场次信息，中间显示双方姓名、头像和对阵图标，胜方头像下方标记 WIN。行复用时重置双方标记。已有预制用 `ArenaUiBuilder.UpgradeRecordBadges` 增量更新，检查窄屏、平局及换页后的状态。

[ArenaZhHans.json](Configs/ArenaZhHans.json) 中的 `home.growth.specialty.*` 供英雄总览使用。标题参数依次为当前名称和目标名称，费用提示依次填入本次报价和余额。改价格请编辑[转职配置](../../../../Config/HeroRelease/Specialty.json)，文案只保留占位符。

角色效果筛选使用战斗效果表。复用原生槽位时，把旧键 `effect_barrier`、`status_Counter` 分别和 `status_Barrier`、`effect_counter` 对照，避免同一效果出现两个选项。

普通挑衅和指定挑衅各有独立的筛选键。用 `ArenaDraftVisualTests` 核对英雄索引，确保两种效果能分别筛选。

增加新效果时，先用 `Tools/Arena/ImportFilterList.py --refresh-keys --check` 检查原位映射，用 `EffectFilterKey` 汇总能触发相同效果的不同战斗操作。回避、无视伤害分配分别对应 `common_17`、`common_21`。原生槽位存在时沿用其顺序和节点 ID，仅给缺少原生槽位的状态追加选项，再运行 `HeroUiAuthor.Generate` 及 `ArenaUiBuilder.SyncRosterEffects`。后者同步已有选项的可选性和扩展项。主页与竞技场共用一份筛选预制，须同时检查两边的英雄索引。

## 回放详情

从战斗记录打开「战斗信息」。模拟战读取战报的 `configuration.formation`，按双方实际选择顺序排五张卡，在原位标记被禁英雄。先选方和双方预禁分别读取 `firstPick` 与各方的 `Prebans`。竞技场和缺少可信选人记录的旧对局按出场槽位显示，保留第五位空底。

`RecordLineup` 校验位置和英雄身份，`BattleRecordsBinder` 管理卡片、头像租约、统计切换和回放入口。更新详情预制使用 `ArenaUiBuilder.UpgradeRecordTeams`，修改生成逻辑时同时检查完整生成和增量路径。

## 共用备战编队

`FormationPresenter.BindModels` 按模板和元素皮肤复用已就绪的待机模型，先移出所有旧站位，再匹配新站位。页内最多保留四名当前角色和四名最近使用的角色。暂存角色停止动画与相机，其额外 ARGB32 渲染纹理合计上限为 32 MiB，超限按最早移出顺序释放。未完成的加载随换队取消，关页释放全部角色。首次进入、缓存淘汰及模型或皮肤不同的情况仍按需加载。

模型等待时保持对应阵位的模型显示入口，不用圆形小头像临时冒充站场角色；换实例、替换及失败反馈由同一 `ArenaHeroSurface` 的持有代际管理。小头像只用于原本要求头像的名册／信息用途，复用方同样遵守这一边界。

竞技场和副本嵌套同一个Common `TeamFormation.prefab`，并由热更通用 `TeamFormationBinder` 管理队伍、四个实例槽位、可见卡池、聚焦滚动和搜索筛选。Arena adapter保留对手、VS、排名、旗帜、改名及加队伍业务；`FormationPresenter` 由组合层注入既有模型、地板灯光和原卡图。修改共用编队时同步生成ArenaTower与副本准备页，不能只给其中一页重做布局。`TeamFormAuthor` 是此共享源的生产作者。

## 收录范围

仅收录竞技场 `tower` 和模拟战 `arena`。本人、全区、详情和回放使用同一范围。客户端会过滤旧接口中的副本行，并在打开详情和读取回放之前再次核对模式。副本战后数据由副本结算界面展示。

角色目录的复活筛选按效果操作分类，包含直接复活与击杀后随机复活。追加同类效果时维护通用分类，并重新生成Home和Arena两份筛选，避免只更新选人名册。[目录与筛选维护](../../../../Docs/Development/CharacterAssetImport.md#角色索引与收集配置)

模拟战选人列表的横卡与普通编队共用 `HeroRosterCard.FitPortrait`。每次卡图加载完成后按原图宽度右对齐，保留横卡的 89 单位高度。筛选和重新滚入视口时同样处理，整行的焦点缩放仍由 `FocusedRosterScroll` 管理。双方已选席位继续按席位高度等比缩放。PlayMode 的 `ArenaDraftPreviewTests` 覆盖延迟加载、筛选及复用，设置 `ASTRAL_ARENA_CAPTURE_DIR` 可在图形模式下查看 `DraftPickRoster.png`。

ArenaDraftArt 不持有全体英雄的专属图片与骨骼。BP 横卡按可见范围加一行缓冲加载，编队与预禁揭示只持有实际显示角色。战斗玩家头像由 BattleOnlineLaunch 持有到场景成功卸载；卸载失败保留。角色资源入口见[维护说明](../../../../Docs/Development/HeroArt.md)。

## 战斗记录与跨端回放

列表、结果和逐帧磁带由已登录区服会话读取服务器永久记录。服务端 `replayAvailable` 且拥有有效 `archiveId` 的战报保留回放按钮。列表直接回放和详情页回放都先比对当前表现编号。编号不同则保留当前页面并用通用底部提示显示“回放已过期”，不读取磁带或下载历史资源。编号相同才借用本次启动的 Foundation。缺少完整服务器档案的旧战斗只能查看结果。

记录页、详情及回放准备取消底部等待文字。加载完成后再刷新相应数据，保留真实失败提示。关闭结果或返回上级会取消该次回放资源准备，不在请求结束后重新打开已经关闭的场景；回放已经转交场景拥有者后由其退出生命周期收尾。分页仍有每页 20 条限制，所有记录请求为认证 GET，不触发实战操作、结算或发奖。[服务端永久记录合同](../../../../Server/Host/BattleRecords/README.md)

## 角色目录维护

角色目录以生成的战斗表与 CharacterLab 目录为输入。仅追加或修正角色索引时调用 Editor 的 `ArenaUiBuilder.SyncDraftHeroes`，更新既有 `ArenaDraftArt.Heroes` 及筛选数据，并用 `SaveAssetIfDirty` 保存该资产；页面预制、按钮、数字、选禁与编队反馈资源不由此入口重建。主页目录使用对应的 `SyncHomeHeroes`。[资源同步顺序](../../../../Docs/Development/CharacterAssetImport.md#角色索引与收集配置)

独立转职形态沿用自身英雄 ID 和目录资源，不能按同名或职业合并。塔战权威面板由共享战斗目录创建英雄时计算满树 profile，选人资源索引不另外叠加属性。[属性规则](../../../../Docs/Development/BattleGrowth.md#独立转职形态的满树属性)

2026-12-07 战斗记录回放文案按底栏实际行为拆为两行，回合号只显示当前/总回合。等待倍速和退出文案继续供右上暂停菜单使用，回放单步无需等待技能表现结束。[底栏原图、素材与待确认项](../BattleScene/README.md)

2026-12-06 竞技场编辑队伍按角色配置 ID 去重。不同角色实例也受同一角色限制。旧预设可继续打开并修正，已冻结回放保持历史身份。

竞技场散图按大厅按钮、图标、底板、塔和选禁语义分组。Unity 图集覆盖贴纸、阵容英雄、筛选和其他界面小 Sprite。选禁倒计时复用 ScoreClockDigits，保留原字距与独立布局；旧阵位数字散图停止导入。

## 模拟战自动观战

基本和征召模式规则房间中，两名参战者按原流程选禁和作战。其他成员入房即读取公开状态，无需等聊天历史或房间事件首包。房主开启选禁以及双方确认阵型或超时进入战斗后，服务端在事务提交后通知房间。非参战成员也在心跳时重新核对状态，补上错过的开战通知。

观战复用只读的 [ArenaDraft](Scripts/ArenaDraftBinder.cs) 和常规战斗界面。已开战时从当前快照和事件游标接续。房主在左，客席在右，倒计时标记当前玩家的昵称。观众可查看双方战况和狂热，不能准备、选禁、调整阵型、释放技能或烧魂。主动退出后，同一场不会把观众拉回，显式重新入房或下一场开始才恢复自动观战。已取消或结算的对局不会自动进入。

联调时用两个参战账号和两个观众账号，一个在房等候，一个开战后加入。检查两人看到的当前行动者、血量、灵魂和回合进度是否一致，再检查退出及下一场自动观战。服务端回归见 [ArenaSpectateTests](../../../../Server/Tests/ArenaSpectateTests.cs)，客户端运行 PlayMode 的 `ArenaRoomEventTests`、`DraftObserverTests`、`SpectatorRaceTests` 和 `SpectatorFlowTests`。

新退出入口嵌套原HeaderBackButton，参与者的按钮、几何、颜色及显示状态在观战退出后恢复。选人标题仅在观战profile采用原CSB宽度799×0.47，四比例真实文字完整且退出恢复，两项回归通过。原片与当前夹具的角色/皮肤不同，背景、段位和公会不捏造为相同输入；详见[实际对照和边界](../../../../Docs/Delivery/CommerceSpectate.md)。


严格Main Draft输入5c的8合同/最新31图实际通过；截图Capture.json明确记录输入5c；整组运行后镜像为89b，具体重写阶段未定位；Main/index未被覆盖。Root已看31图接触表和原比例Pick全幅；参与者模板/空结果不代表实际参与者入口或真八角色结算，4:3红带/窄幅裁切及宽屏留黑仍保留。

2026-12-04 创建房间、模拟战确认及签到共四个外层按钮的32个锚点轴采用标准点锚，保留原生父容器及现有尺寸回调。以同一当前字体输入重采原/后51行、16项历史核对，完整TMP子树285节点最大角点差0.00034像素，四项实际通过；旧资源版本额外27个TMP节点的失败保留，未以跳过子树代替核验。窄生成器仅改原四个实例覆盖，其余原文、GUID与meta保持。内部结果在`.artifacts/core-button-anchor/CurrentResource/AdoptedReceipt.json`，未构建新包。

Records27候选规范19个自有矩形和8个消费布局根，既有页面/行模板两个`RecordsLayout`保原生VLG及162高真实行；隐藏模板仍按实际content高度变化。原19四vector、八PFI合计62条既有布局标量、两个GO引用与两个组件文档之外原文不变；三处Gold标签继续归共享样式。四比例64态Before的1920目标及684真实行已通过并取得canonical RED，After待统一Unity验证；仅只读列表、分页、筛选和结果显示，不启动Replay或交易。

Chat32候选仅规范30个自有矩形及Send/SenderAvatar两个消费根，三个既有节点上的`RoomChatLayout`保原消息VLG、H0模板、42高标题、100高头像与142×114表情。消息测宽改用实际body宽减TMP margin；旧行resize后保留原测高，新行仍走原AppendMessages、100条上限及滚动锚逻辑。四比例64态Before已保存2048目标与4428真实消息行并取得canonical RED；After待统一Unity验证。Composer保原键盘抬升，Room59/Emoji139/Toast3及传输不改；仅节点几何，不扩截图、字形、音效或Native。

RoomTail59布局候选只处理55个自有角色和Host/Guest/MemberAvatar/Start四个消费外根，`RoomLayout`在既有房间根与成员模板两个节点分工；原表情139、聊天32、Toast源3及Common内部不写。真实四比例60态Before保留H0隐藏模板，376个原生成员克隆均420×100；只更新原55组四vector、四PFI既有8项布局标量、两个GO组件引用及两个组件文档，原Grid/Scroll/pivot/ID/alias不改。已取得Measure通过和canonical RED，After待统一Unity验证；本轮不含发送、网络设置、字形、截图、音效或Native。

EmojiPicker139布局候选只处理67格、67图像及5个弹层/滚动条矩形：两个既有节点上的Common `EmojiLayout` 管理弹层和三列格，保原23行VLG的146高、间距4及左右padding4。真实Before四比例32态已录4448目标与736行并取得canonical RED；Before证明Thumb实时X已由原生Scrollbar置0–1，因此仅规范保存声明，运行时不写Thumb，原生UGUI继续管理anchors/value/size。其它85个房间角色和聊天body高度writer不动；After待统一Unity验证。本轮只有节点几何，不涉及聊天发送、截图、字形、音效或Native。

## Roster 外槽39已采用

共享HeroRosterFilter首批只迁移39个外槽，新增Common `RosterPanelLayout`并保六入口三种内部profile；原panel边界、弹层、动态AbilityPowerIcon及其余静态角色不写。`GeneratePanelAnchors`闭合保护源39角色身份，只改四类Rect字段、panel新增一个通用组件；Home原两个药水实例仅清理这39的84条旧anchor覆盖并各加profile，保原Map、字体、GUID及层级。未来BuildRosterFilterPrefab与PotionFilter复用同一作者入口，生产不读artifact。已先实际RED再生成、Play2/2通过并由Root采用Source `5d30274151ce1aa97435ed807a261f6c4b29a0c9bd9bd9438ea939d2fe493051`、Hero `bd462c3162c3dab7fdad682c8f1524e316db73abd67ad7f63ca8859e5f852f27`；24 owner/244状态、105静态角色加root/parent共26108个quad最大角点轴差0.000570px，其它旧字节/GUID/meta精确保留。真实popup淡入至alpha>0.1后的记录只覆盖内部位置及自然图形资格，未扩为像素/音效/Native或实页输入通过。

Roster续批53已先真实RED再生成、After2/2通过并由Root采用Source `46266a543376b3faadd659923f88188811c1b97303813c03db68d6479aa4a3aa`、Hero `9a53baf21a4d6945e7060b80940d1486046a42a1ceb925396e43248e365fbf94`；对原Before与自然Before独立核53928个quad，最大轴/角点差0.000570px。`GenerateTailAnchors`只合并源53的四类Rect字段、清理原两个药水实例28+33条对应覆盖，不新增组件或更换旧39，其余字节/GUID/meta精确保留；唯一新Before为`a30ccd91eba3e57b7a2abd239d538a4c33300165ae3bd341e3bc39ab7c5b043e`，旧证据不改，未扩视听/Native范围。

Roster边界14源角色现已采用严格Clean三资产：Source `ee75e5c0…`、Tower `1b62f06f…`、Hero `e0f3813a…`，完整SHA见`.artifacts/filter-panel-anchor-check/Edge/CleanV2.json`。源仅14组四vector、原布局formation及能力行组件接线变化，旧92字段原文与原UID/Map/meta精确保留；本批移除82个有效非标准节点。V4独立Edge2实际2/2，六入口原105静态加scroll/resize共7682个quad最大几何差0.000440109px、CP误差0。Editor退出后的三资产重排仍使字节闭包失败，Rejected缓存未采用，不把该边界写为通过或扩大成Native验收。

## Draft 静态内件已采用

DraftStage内262个自有静态Rect已冻结ID和排除依据后完成窄迁移并由Root采用Main，SHA为`72b12e133a841fb95bebf759e69cbe6b47347ec315829776b1160e828bba7f64`。完整真实ArenaDraft经实际FitLayout及Canvas布局，四比例Before、After各1/1通过；1048行实际父尺寸均正且Single逐轴相同，Root独立核对几何最大欧氏差0.0003022730554060822，小于0.003。仅262个Rect的anchor/position/size四类字段变化，其它文档hash全同、0份meta复制，原pivot/rotation/scale及旧ID、Map保留；[实际采用回执](../../../../.artifacts/draft-anchor-check/Green/Adopted.json)。`MigrateDraftAnchors`按静态树和明确动态绑定推导角色，不读验收artifact、不重建Draft；BuildDraft末尾复用同一闭合角色规则，未知角色或数量即停止。hint、actionLabel/clock、guide的anchor span读取、10张card portrait、所有RawImage和布局驱动后代、206个排除候选不在写入范围。此批只验固定逻辑父内的保存布局；完整玩法、Native、截图和音效未因此验收。

## PlayerAvatar 内件采用边界

2026-12-03 Run02 已由 Root 严格采用共享 PlayerAvatar 内件与 ArenaDraft 双profile的六个内件Rect样式：frame126、偏移(1.4285715,-1.4285715)，plate/clip110.4；Directory/member/chat等外层仍取真实祖先链与ScrollRect content，未冻全宽或把非方形槽改成方形。ArenaDraft采用SHA为 `c49aca6288d40767e9f8ba973f8c198487f564b5710ffdcaa67887c1768ed482`，原meta/GUID不变；12资产仅声明四份变化，Main VerifyAdopted严格通过。完整四SHA见[采用回执](../../../../.artifacts/player-avatar-anchor-review/Run02/Adoption.json)。

实际Edit5/5、Play3/3、0 skip；913/1271动态工厂、隐藏重绑/改双轴尺寸、清空/裁切/重置及诊断板点击穿透通过，30对图全看、110 owner几何差0。27对RGB相同，最大整图均差0.00011471994063105847、最大通道差4/255；四组样式120个原像素ROI相同。PostPlayer正式重扫16158有效/6654保存/5795非标准、unresolved0，较6079移除284且0新增非标准；新增Artwork增加70有效节点，仅旧身份和外层合同受严格保护。63外层槽位、完整Arena实页焦点/按压/滚动、原版同状态、Native和新包未因此完成，保存源蓝底实例也未当作实际页面头像已显示。[全部前后证据与限制](../../../../.artifacts/player-avatar-anchor-review/Run02/CandidateReview.html)。

## 通用头像归属与采用后核验

Tower头像工厂及SetBadge按最近BindingMap（包含隐藏对象）解析头像归属，不再假设其直接父节点就是映射。真实跨层SetBadge先失败后通过，未保存的真实Tower工厂与隐藏池化重绑定也实际验证；与通用头像相关Edit15/15、Play5/5通过。Main采用后静态审计减少176个头像/等级内件候选，完整ArenaTower页面、OS输入和Player仍待验，不能由隔离控件替代。

## 筛选固定网格锚点续修

HeroRosterFilter强化/弱化151.5×84、一般300×82.5的固定Grid内件，采用中心锚及明确设计单位；背景、内容滚动及布局驱动另按真实职责处理。`GenerateFilterAnchors`只加载并迁移既存三组options，验证源Grid尺寸/列策略、pivot/scale/rotation，保留原对象与GUID；后续`BuildRosterEffectChoice`复用同一尺寸准入，不允许无Grid、错误模板或列策略静默生成固定布局。首批288来源Rect/六实例1728候选已采用：Edit8/8、Play1/1，36帧RGB差0、14928角点最大差约0.000061px；严格审计只有五类Rect属性改变。源尺寸准入后实际16/16、0跳过。余下Filter275身份/1648候选的Set/Ability/Compact/主容器仍逐批验证，不能称整个筛选已整理完成。证据：`.artifacts/filter-anchor-review/Report.md`、`Adopted.json`、`GateGreen/EditMode.xml`。

## 共享英雄宽卡锚点续修

模拟战选人、普通竞技场编队与主页共用HeroRosterCard，卡内固定内容回到361×112设计单位。运行时头像宽度仍取实际源Sprite，保持原右缘；战力后的属性/星星和已入队标记保持原矩形。FocusedRosterScroll的滚动、右缘外伸、焦点缩放、叠放与上下暗卡职责未改。Root已真实先RED后窄生成并通过卡Edit2项、Focused/Grid各1项，四比例Focused逐角最大浮差约0.000244px、像素均差0；追加影尾/前行合同也单独先红后绿，Main卡预制已与镜像一致。完整实页/Player仍待统一验收；不能以主页展开网格有意改变尺寸替代Focused路径保持证据。见`.artifacts/anchor-review/report.html`、RosterRender和GridReference。

## 同角色编队规则核对（2026-12-03）

用户本轮截图实际出现三名相同埃德勒；验收目标为同队按配置 `heroId` 唯一，而不是按持有实例 `instanceId` 唯一。库存允许保存多个同角色副本，编队选择另一个副本应替换原槽的实例；指定空槽时则移动到该槽。不同配置身份保持独立，不按名字、立绘或光暗来源合并。模拟战选禁已按配置 ID 去重，固定防守配置也已有逐队去重。

调查定位：`ArenaTowerBinder.Formation` 的加入和空槽放置只比较实例 ID；权威保存与新挑战共用 `InventoryStore.ReadLockedFormation`，原来仅拒绝相同实例，未检查持有实例的 `template_id`。修复前截图保存在 `.artifacts/squad-unique-review/Before.png`；客户端失败用例 `SquadUniqueTests` 覆盖满队副本替换、指定空槽移位、已有非法队伍禁开战与三副本修复。测试状态、最终文件哈希与实际执行证据由 `.artifacts/squad-unique-review/Report.md` 记录。

既有非法预设保留原槽位供玩家修正，不在读取时静默删除或改库；在修正前禁开战。已冻结的历史对局、首通阵容与回放不因这次编队准入规则而被改写。无音效、模型、动画与布局变更，视听逐帧验收不适用；实际界面文字和操作仍需 Editor 回归，不能用服务端测试替代 Player 验收。

`BattleRecords`普通View/Binder通过认证GET读取本人/全区20条游标页，详情和回放分开；`StartupNavigation.Records`接目录原预留入口。原 `pvplive_history_item`、`inbattle_replay` 和官方回放帮助图作为依据，原控件最小切图5张；未提交战斗指令或奖励。后端732项副库通过、入口/磁带合同已跑；真实列表及两模式回放截图、历史资源和最终Player待验，见[本轮证据](../../../../Docs/Delivery/EntryUiReview.md)。

HeroRosterFilter保留既有GUID与 `arena/hero-roster-filter` 地址，新增主页主英雄入口共用，能力值改为独立子列表；模拟战与编队分别按其数据能力启用排序。预制保留原有20个选项，已持有英雄的编队按装备目录补齐并启用全部套装；编队通过Common `AcceptSets`匹配真实生效套装，避免多选变为不筛。未改变战斗套装规则或未实现的锁定/亲密度/刻印数据。来源、失败回执及未完成图形/Player验收见[筛选方案](../../../../Docs/Plans/RosterFilter.md)。

本轮命名与共用UI同步：节点规范名与源资源/服务端身份分离，绑定key和稳定地址保持；相关资源读取改用公共source key，Editor物理路径经NameMap边界。人物亮度、共享徽章、通用提示、实际红绿回执及未完成的文件迁移/Player验收见[实施记录](../../../../Docs/Plans/UiNameRepair.md)。当前已分发仍为R59，不能用历史Player结果验收新源。

## 2026-12-01 公共英雄数字与提示修订

普通竞技场、首通阵容和两药候选共用的 `HeroLevelBadge` 改为 `value(GameText)` 与两参 `HeroLevelBadgeBinder.Show`；小徽标仍显示 `01`。模拟战队伍槽保留 levelRoot 外壳，用 `levelValue(GameText)` 显示原不补零的等级。模拟战宽卡的速度和持有英雄宽卡的战力分别使用公共卡的 speed/power 文本，保留原格式、透明边和布局步距，不再读取 speed0..2、power0..6 或数字 Image 库。两份位图字体材质使用 Common `SourceBitmapNumber`，只包装原 UI pass 并补 TMP 元数据；四个 UI 裁切变体由 SourceTextVariants 保留。MAX、星图、段位图标与倒计时演出不作数字字体替换。

英雄详情、两药与战斗的技能提示由热更 `InspectionPanel` 复用 AOT 卡片排版，主卡竖向中心对齐技能中心，关联说明整体避让安全区。相关预制/生成器与运行时必须同批更新；Common AOT 合同改变要求新母包，不能向旧 R52 母包直接下发这组新预制。依据见[本轮计划](../../../../Docs/Plans/HeroUiEntryFollowup.md)，截图、失败/修后回执与新母包构建状态见 [R60 交付](../../../../Docs/Delivery/R60UiFollowup.md)。当前新母包待构建，不称本轮 Player 已通过。

R59 签名包再生成目录/编队预制以同步共用控件引用，继续使用原有 GUID。签名来源使用实际隔离编辑器工程；48 项完整图形回归含目录刷新、权威钱包和英雄列表，原 R52 入口已升级 R59，Windows 胜利、失败与开场战败实际通过，原生钱包与页内数字比对一致；[本轮回执与残差](../../../../Docs/Delivery/R59UiReview.md)。

立绘合成着色器支持用两层有色渐变的原始透明度，还原 sRGB 前景。背包的两种灵药在人物材质上启用 `SOURCE_GAMMA_RAMPS`；竞技场选禁沿用现有材质。渐变贴图、颜色、位置均由使用它的窗口传入。[两药对照与像素测量](../Home/README.md#背包图鉴与签到的弹板交互)

R57 的普通竞技场目录、备战和模拟战目录继续嵌套 Home 的 `AccountHeader.prefab`，标题及帮助使用同一生成辅助方法。顶栏图标、货币字基线和内距在 2464×1200 的原片有效画幅下复核。备战的标题变化随 `ArenaTower.prefab` 重生成，既有预制 GUID 保留。[逐页顶栏与状态对照](../../../../Docs/Delivery/N20261130HGroAArB3F6.html#header-tower)

[R56 竞技场与战后统计截图](../../../../Docs/Delivery/N20261130HGroAArB3F6.html#battle)收录了原片和工程中的开窗、关窗与三个统计页签。可对照内容出现的时序、板框和图表占比。

关卡列表按服务端返回的每个防守英雄显示实际星级和等级，角色详情复用通用英雄面板。攻方备战战力读取该实例的实际觉醒，开场以服务端冻结的阵容为准。[关卡配置](../../../../Config/ArenaTower/README.md)

竞技场关卡的入口复用模拟战目录外壳。中央按原版 34 秒画面显示三行，按服务端返回的实际关卡数滚动复用。当前目录共 200 关，保留前 130 关的阵容和通关进度。已通关第 130 关的玩家可继续挑战第 131 关。全部通关后仍定位第 200 关，可再次挑战或查看首通阵容，重打不再获得首通积分。公开的关卡只能按已有解锁进度挑战。备战目录支持按名字搜索持有英雄。首通放大镜只展示已经冻结的双方阵容。参见[原版、修前与对照标尺](../../../../Docs/Development/AreTowVisuRevisi3138.md)。

左侧原有的赛季标题按录像 00:34 的金色标题、白色副行排版。项目采用「逐风赛季」「第1期」，不显示起止日期。修改时更新 `Configs/ArenaZhHans.json` 的 `tower.season`。关卡奖励和备战连胜栏参考同一录像 03:26 的位置。

备战连胜栏由 `ArenaTower` 配队页管理，副本编队不展示。上排显示已取得的连胜次数，下排优先显示本关可得的首通积分，已首通的关卡改为显示连胜加成，征服点图标后始终标出获胜合计。已连胜两场时，下场胜利可得 20 点基础奖励和 2 点连胜加成，图标后显示 +22。段位积分仅限首通。双加号、向下箭头和征服点均使用现有图标，不拦截点击。图标和文字由 `ArenaUiBuilder.ConfigureTowerStreak` 统一制作，单独刷新现有预制使用 `ArenaUiBuilder.RefreshTowerStreak`。

首通与重打获胜均发放征服点。全部关卡每胜基础奖励均为 20 点。第 2 至第 5 胜分别额外获得 1 至 4 点，第 6 胜起固定额外获得 5 点，失败清空连胜。选关和备战共用 `GET /api/arena/tower` 的 `stages[].reward` 与 `nextWinBonus` 预览下一场胜利的奖励，`winStreak` 表示已经取得的连胜次数。

返回关卡页时，组合层将 `GET /api/arena/tower/battles/{id}/reward` 的收据传给 `ArenaTowerBinder.LastBattleReward`。状态行按该场实际到账额和连胜加成显示，选择关卡后恢复选关提示。缺少收据时只显示选关提示。钱包、连胜和首通队伍均由服务端维护。

固定防守关卡使用 `ArenaTower.prefab` / `ArenaTower` / `ArenaTowerBinder`。参考本次用户录像 02:11 交战对手列表及 03:26 左右对阵编队、04:29 攻击指南；首通阵容页按用户要求显示个人队伍，中栏按服务端配置滚动展示全部关卡，打开时滚动到当前关（通完后到最后一关）。选关、组队、首通阵容查看和侧栏使用独立作用域；对战记录先保留第三项，商店、模拟战及进入战场由 Foundation 组合。详见 [服务端接口、阵容和奖励](../../../../Server/Host/ArenaTower/README.md)。

编队背景取自 `Res/Textures/Tower/BasePvp.png`，双方阵型地板取自 `Res/Textures/Draft/hero_config_*.png`，中央使用已有的 `_battle_pvp_icon_vs.png`。两侧模型、持有英雄目录的卡绘和星星分别复用 `Configs/ArenaDraftArt.asset` 和 `Res/Textures/Draft/TeamBadges/CmIconStarJ.png`。首通放大镜按服务器记录显示当时双方阵容，使用居中固定尺寸的通用样式底板。按钮沿用通用反馈。

普通竞技场的 PlayMode 用例读取与服务端相同的 [关卡表](../../../../Config/ArenaTower/Catalog.json)，使用模拟玩家进度及请求回执。真实账号进度、奖励和重启恢复在服务端测试中独立验收。

- `ArenaTowerPageTests.ScrollsToCurrentStageAndRoutesClearTeamAndOwnedFormationIndependently` 从已过第 54 关的进度打开，核对第 55 关定位、滚动至第 200 关时的权限、上场收据、赛季标题、跨关奖励预览、首通阵容、出战队伍和三个侧栏入口。
- `ArenaTowerPageTests.ExpansionUsesTheServerRangeAndUnlocksGoldFive` 依次显示已过 129、130、199、200 关的列表。检查第 131 关顺序解锁、第 200 关首通及重打权限、银牌 I 到金牌 V 的进度和晋阶奖励领取前后状态。
- `GmUsabilityTests.TowerSkipAccepts200AndHonorsServerMaximum` 分别模拟上限为 130 和 200 关的 GM 快照，核对步进、越界拦截与跳关请求。GM 解锁仅改变可挑战范围，首通积分仍按实际通关记录计算。

设置 `ASTRAL_TOWER_CAPTURE_DIR` 后，带图形设备的 Editor 可输出关卡列表、首通阵容、对阵编队及段位奖励截图。扩展用例的截图名以分辨率开头，后缀为 `Tower130`、`Tower131`、`Tower200`、`Tower200Cleared`、`GoldVReward` 和 `GoldVClaimed`。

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

模拟战目录、创建房间弹窗和房间页由独立 View/Binder 管理。目录用 ScrollRect 支持鼠标滚轮与触屏拖动。更新目录从服务端查询，可按公开状态、人数、最近创建和房名筛选。创建房名最多 28 字，支持四位数字密码、聊天开关、五个规则选项。「基本」使用各自持有的英雄及战斗养成，同名模板取战力最高的实例。最近预禁只显示本局可选英雄。「征召模式」仍用全部开放英雄与标准属性。进入这两类房间后，房主可从顶部按钮设置预禁人数（0–3）和第三手禁用保护，在两个席位资料下方勾选一方先手。变更时房间聊天显示系统提示，两席准备复位。客席重新准备后房主可以开始，双方进入选禁。双方确认阵型后，竞技场通过当前 Foundation 资源包进入战斗。详细流程见 [联机选禁与入场](../../../../Docs/Development/ArenaDraft.md)。

区服正式账号的会话同时用于竞技场与英雄背包。测试直进时，由主页启动组合层复用当前竞技场的访客会话。选禁仍使用原有模拟战模板目录，持有英雄背包的实例不参与该规则。

房间打开后向 `GET /api/arena/rooms/{id}/events` 建立一条带区服会话的 NDJSON 连接。`sync` 在首次连接和重连时对齐成员、选禁状态与聊天。`room` 更新成员和选禁状态，`chat` 从已展示的历史游标继续读取。消息按 ID 排序去重，发送者立即显示发送回执，回执不会跳过其他玩家较早的消息。服务端每 15 秒检查会话与成员租约并发送心跳；客户端据此更新聊天的相对时间，健康连接每两分钟再做一次完整校准。离开页面会取消订阅及在途读取。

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

竞技场和主页共用的 `ImportArenaArt.py` 纹理模板按 Unity 2022.3 保留 `TextureImporter` 空值字段的冒号后空格，已有元文件及其 GUID 继续原样使用。

本轮先交付房间设置、预禁、选角闪烁、禁用防护与入场的 Unity 实机截图，用户确认后才构建或发客户端包。

BP 待选框沿槽位轮廓呼吸。服务器确认新增选人后，按本机视角播放原包同槽的 `blue_set` 或 `red_set` 骨骼与粒子。中央立绘保留待机、短暂上跳并用轮廓白闪渐退。录像 4:24 附近的确认卡槽先短白闪，再还原头像细节并退出亮边和星点；原包分层颜色和 Unity 离屏合成的调校记录见[选禁流程](../../../../Docs/Development/ArenaDraft.md)。预禁底栏使用原 CSB 尺寸的头像和金框，红色印章越过金框外沿。终禁起始隐藏立绘，选择目标后用去色立绘与暗卡提示，提交成功播放原包中央 BANNED 和红橙粒子。双方终禁结果公开后，在靠中轴的印章位同步播放缩小的原包终禁爆光与火星，随后保留静态红章。阵型模型的显示面绕原脚点放大 50%，超宽或超高模型保留按原待机网格的限幅。预禁已提交后暗显「选择」，对手选人和本方终禁、阵型已提交时暗显「等待中」。保护槽依源文件镜像并显示本地化说明。配套服务端必须注册预选接口，对手才能同时看到预选卡槽的闪烁和中央立绘。出现只见红框时，按上面的选禁流程文档核对当前服务进程；Windows 成品验收会检查双向预选。选人阶段预载战斗场景和已锁定的角色模型，阵型最终确认后按权威快照接管。两侧弧形进度按当前选禁截止时间填充，空槽、蒙层、轨道在同一设计坐标对齐。双方预禁头像分组，图标和标题整体居中。阵型常规播放 `idle`（缺失时才回退 `b_idle`）。顶部不放返回箭头。右栏小卡按原包斜切底板、肖像蒙版和觉醒星贴图拼装。初始第一张位于第三个视觉槽；滑动时焦点卡保持最高绘制层并向左跨过边栏分隔线，所有卡片贴齐右边界并沿竖向相叠。列表保留上下裁切，只有卡片本身能在边栏外接收点击，空白拖动区仍在边栏内。目录只显示战斗配置中的速度，不显示尚未接入的账号装备加成、锁定状态等资料。筛选底板按原包九宫格切片，详见[筛选说明](../../../../Docs/Delivery/DraftRosterFilter.md)。

共享中文文案表提供召唤普通 UP 标签和愿望单的职业筛选、推荐名单文案。这些界面由 Summon 模块生成。

房间目录左上使用公共 HeaderBackButton，返回先处理当前浮层，再回主页。

选禁目录 `ArenaDraftArt` 按战斗表生成当前目录英雄的头像、卡图、动态立绘与战斗模型。新增状态也要同步更新选禁 Prefab 内的筛选候选，本批在弱化中增加炸弹、吸血之手，强化中增加反射。[角色目录验收](../../../../Docs/Delivery/Roster3140Assets.md#主页与竞技场目录)

BP 角色目录已覆盖 50 人。随机状态候选分别进入实际增益或减益，依目标、暴击或施加状态获得的行动值可用提高行动条筛选。六种新增状态能从相应组进入筛选。[第 41–50 名角色验收](../../../../Docs/Delivery/Roster4150Assets.md)

选禁目录现在覆盖 60 名普通英雄。基础模型由正式角色目录选择，支持同一英雄拥有多个模型文件。塔玛林尔、卡威利、菲奥雷托分别可按歌姬、魔力力场、识破的实际正面效果筛选；修尼尔可解除剧毒，选禁筛选以实际赋予状态和实际技能结果为准。 [第 51–60 名角色资源与验收](../../../../Docs/Delivery/Roster5160Assets.md)

## 第 61–70 名普通角色

第 61–70 位增加 10 张普通选人侧脸，团队、英雄目录与选人资源覆盖 70 人。迪埃妮的穿透抗性提升归入强化，杰诺的冻伤和破裂归入弱化。护盾按璐璐卡的攻击力结算时也能筛出，卡瓦朱触发被动的推进可按速攻值提升筛出。普通召唤结果、英雄详情所用的本批简中获得语、人物简介、故事和日语演员共 40 项。 [本批来源与验收](../../../../Docs/Delivery/Roster6170Assets.md)

开发GM邮件页本轮沿用Arena简体中文文案目录中的`gm.mail.*`稳定key，并新增真实行动力资源名称。Mail运行时仍独立于Arena；文案聚合由Foundation既有locale服务注入，不把Arena战斗作为Mail业务依赖。邮件类型/奖励/模板唯一源为Config/Mail/Catalog.json，具体行为和验收见Mail模块及本轮交付记录。
### 竞技场持久编队

2026-12-06 黛莉亚 `c3021` 的普通竞技场阵位原先只显示地面阴影。原 `AxeFire` 骨骼的 `default` 只有辅助槽位，身体在 `fire` 皮肤。普通竞技场和模拟战的阵位缩影现使用现有英雄属性作为皮肤提示，由播放器仅在骨骼包含该皮肤时应用；沿用原 `idle`、资源引用与阵位逻辑。原版 2026-11-28 录像 03:26 及 2026-11-29 落位对照可见身体应跟随阵位，形态与本次黛莉亚夹具不同，游戏版本和倍速未标注。[原版 03:26](../../../../.artifacts/arena-tower-review/frame-206.jpg) · [落位对照](../../../../.artifacts/r55-verification/formation-reference.jpg)

按 `ArenaDraftArt` 引用和角色目录 `battleSkin` 对照，独立 Spine 采样在两个入口分别核对 130 名角色各四个待机时点，15 人恢复非默认皮肤，115 人的几何与原默认保持一致。两个入口的黛莉亚在修前均为静止的 4 顶点阴影，修后为 669 顶点且随待机变化，全部采样与战斗皮肤吻合。复现记录为 `.artifacts/TieriaFormation/{Red,RedDraft,Green,GreenDraft}.log`。同一阵位与待机 0.40 秒的源骨骼投影用于核对角色网格。Unity PlayMode 已通过模拟战全名册 `EveryRosterMiniatureKeepsItsFeetAnchoredWithoutClipping`，普通竞技场夹具的首轮执行在阵位操作前遇到头像层级断言，已改按运行时相同的祖先查找绑定，待定向复测。[修前投影](../../../../.artifacts/TieriaFormation/TieriaProjectionBefore.png) · [修后投影](../../../../.artifacts/TieriaFormation/TieriaProjectionAfter.png) · [PlayMode 首轮结果](../../../../.artifacts/DecReview/UnityPlay/First.xml)

在关卡页选取可挑战关卡后进入编队。03:26 原帧左侧为可滚动的队伍列表，活动队伍右侧有羽毛笔；下方固定添加入口。队伍按账号读取，初始十支空队，每支四个固定阵位。右侧使用英雄页和模拟战共用的 `HeroRosterCard` 与 `FocusedRosterScroll`，播放已有滚动音。滑动及点击卡面只改变焦点。焦点卡左侧可增删英雄；点击空阵位可以直接放入焦点英雄。点场上角色展开本人的移除、详情及其他位置的换位按钮。点目标阵位可交换或移入空位。战斗力左侧的阵型标志与连胜奖励旁的小加号都只显示图标。当前队伍、名称和四个位置自动保存，战斗开始前等待保存结束；请求失败保留待提交的最新状态，避免旧响应覆盖新操作。

四种顶部货币、双方 Rank、玩家昵称与段位、连胜、胜利奖励、队伍战斗力都来自服务端或本次选中的关卡和英雄。普通竞技场对手采用项目规定的机器人等级。返回、邮件、频道、背包、快捷菜单和旗帜费用按钮复用已有通用控件。页头问号说明编队操作及挑战规则。首次胜利放大镜继续显示历史快照。

点击绿色出战键，使用当前保存的四个阵位进入普通关卡战斗，空阵位保留原位置。服务端创建战斗时扣除一面战旗，结算后玩家可查看战斗统计并返回关卡列表。首次胜利解锁下一关，重打已通关关卡保留首通阵容。普通竞技场只提供手动挑战。

生成入口为 `ArenaUiBuilder.GenerateSquadRosters`。PlayMode 的 `ScrollsToCurrentStageAndRoutesClearTeamAndOwnedFormationIndependently` 覆盖空队、滚动不写入、加入、换位、切换、改名、添加和按阵位开战。参考为用户 2026-11-28 录屏 03:26 与后续红框截图；录屏未标明原作版本、发布日期和倍速。

### 关卡对手及编队控件

2026-11-29 用户录屏 `Screenrecorder-2026-11-29-11-20-15-386.mp4` 01:34 的 NPC 牌位于列表中央，底部为渐进的金色选中区域。关卡行使用此尺寸及 NPC 标记，保留本项目的挑战状态和通关阵容放大镜。00:40–00:54 展示点选阵容头像。首次点未选中关卡的头像选中该行，再点已选中行的守方头像打开共用英雄详情，显示该 NPC 配置等级；关闭详情返回原列表位置。

编队、模拟战与副本共用 `Common/Res/Prefab/HeroRosterFilter.prefab`（GUID `35a816b11720e7641839f3379fefda41`），并嵌套通用 `HeroSearchPanel`。筛选窗以 01:42 为依据，搜索窗以 01:43 为依据。录屏为 2608×1200，左侧黑边 144 像素；截图未标注游戏发布版本、播放倍速。编队默认显示战力标识并按战力降序，模拟战选人默认按等级降序。数值相同时按英雄名称升序，同名再按实例或英雄编号排列。预禁用网格保留原有星级排序。编队按真实持有角色的职业、属性、稀有度、等级及生效套装筛选。当前未实装的好感、刻印排序置灰。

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


2026-12-03 主筛选属性内件Trait35已由协调者实际审图及严格采用，源预制56fe071c…保留原GUID/meta和原35身份，仅五类Rect布局字段变化。16图标和5数字按实际参考固定，14个All/空标签标准fill；三组外层、19可变槽及WornBag通用工厂未改。实际Edit26/Play7通过，48图全部查看；4个Home/Tower2464参考RGB0，窄比例图形取消旧压缩而父槽位保持。Main正式PostTrait重扫本来源减少210、余160来源定义/958有效候选；不是整个筛选或普通Native完成。见`.artifacts/filter-anchor-review/TraitAdopted.json`、`TraitVisual.json`和`Docs/Delivery/UiAnchorReview.md`，完整剩余继续验收。

2026-12-03 排序54内件改用标准拉伸的原生H/V布局轨道，54原节点身份、15外行、两药不同箭头比例保留。最终事务只合入两药2个明确PrefabInstance，隔离Unity保存时其他控件缓存变化；实际24入口/宽度组合1296部件最大几何差0.0001831参考单位，事务复跑Play1/1通过，前轮同布局Edit5/5与Play7/7通过。仅采用共享HeroRosterFilter及HeroInventory两资产、meta未改。Main重扫本批减少324，余5471；本轮按用户要求只核前后几何，无新报告/截图。


2026-12-03 竞技场固定面板62、席位actor/特效外壳16均已标准锚点并采用；原62的744条、席位16的192条及168边界位置保持，实际Edit2/2及128个origin+delta/SmoothStep数值位移样本通过；独立4416组角点最大差0.000190参考单位。只源78个Rect四字段，层级/素材/Map/输入/Binder逻辑/meta原文不变；不冒称OS拖拽、人物渲染或完整实战已验证。

## 国际服缺失名单首批十人

模拟战目录补齐这十名英雄的原头像、模型及技能信息，当前战斗源80人，分界前可用77人。背包与发放沿用同一开放边界，配置分界保持c1112。见[接入记录](../../../../Docs/Delivery/HeroReleaseBatch1.md)。

2026-12-03：竞技场阵型搜索面板复用HeroSearchPanel同GUID和SearchPanelLayout，仅Formation profile配置替代原4个Panel anchor覆盖。三入口四比例真实528条节点及精确Source/Tower raw范围通过，原Tower其余字节与meta保留；未打包。

2026-12-03：Directory88按页面、VLG实际181行和原ARF装饰分配布局owner；不强改原H0模板或先隐藏W0装饰，不动nested按钮/头像覆盖。四比例16状态、13672实际矩形最大角点差0.000540，Play2/2及raw88/4组件闭包通过。未新增节点，未打包。

2026-12-03：创建房间41及密码10源节点（含Directory嵌套共61展开）采用原native框体语义布局。规则HLG/ARF和Focus键盘位移保留，四比例19状态及3156矩形最大角点差0.000490；两资产各3既有节点新增owner，0新GO，原资源/meta/其它raw保持。联合Play4/4，键盘为数值seam不宣称移动IME/音画验收，未打包。

2026-12-03：Emoji139标准锚点采用，既有PickerFrame和Content两处EmojiLayout负责响应式外框/三列67格；23原native行、VLG146高/间距padding及Scrollbar保持。Thumb保存为合法fullstretch，运行时整组anchors/size/value完全归原Scrollbar，不补横向inset。四比例八状态Play2/2，4448目标/736行及边界5408矩形最大角点差0.000867；严格139四向量+两原GO引用+两新组件，其余85/chat原文不变，未打包。

2026-12-03 锚点续改：房间59实际2/2通过并严格采用，8456矩形最大角点差0.000321像素；竞技场静态64实际3/3通过并严格采用，39232原矩形最大角点差0.000480像素，480个原生头像按实际父高/126精确核验，原stage/squad动态写入另测。聊天32初始化发现隐藏祖先查询缺失，修为includeInactive后实际2/2通过，尚待Root严格采用；战斗记录27修改前测量通过、规范断言按预期失败，尚未实施。

2026-12-04：Tower64 信息/侧栏/页脚角色已严格采用，1043旧文档身份与次序保持，仅64个Rect四向量、原根一组件引用及一个新布局组件，0新GO、meta不变。真实Tower三测通过，39232原矩形最大角点差0.000480；480个HeroAvatar按唯一实际父高/126精确验证，均匀XY/Z1及像素extent保持，其它scale精确。原Before与失败After保留，联合Records失败另列，不冒称整份XML全绿或音画验收。

2026-12-03 动态编队38与战斗记录27已严格采用。编队64帧/2432源记录与原生162/90列表、真实座位动画端点/输入/碰撞标签核对，25656矩形最大角点差0.000372像素、所有缩放精确；记录页64状态与684真实行共10020矩形，最大0.001197像素，保留共享Gold标签及结果弹窗。此前聊天32也已严格采用，31968矩形最大0.002010像素；未改变战斗/网络/经济逻辑。

2026-12-03 八个原HeroLevelBadge消费根已实际2/2并严格采用a393，288次父尺寸/27高原生绑定及5节点全树核验，最大角点差0.000121像素、缩放精确。模拟战97已实际3/3并采用clean4516（原72b仅97四向量+2原GO引用/通用组件）；68964矩形最大0.000507像素、旧262及3外来实例原文完整。蓝/红guide只按真实Rect/父尺寸恢复同一原生ctor公式，160次精确公式核验与负例通过，红色1ULP派生尺寸最大上屏差0.000091像素，不声称FX画面验收。Unity退出的d2缓存包含3未知实例改动，仅作诊断从未采用。

2026-12-03：头像消费框10处已实际核对并采用：竞技场目录/模拟战、神器佩戴者、成长选择企鹅及背包企鹅共4资产，88帧360条/14168矩形最大角点差0.00015像素，尺寸与缩放精确。Directory 首次隐藏模板补原生初始化回调；保留12个原隐藏缓存，原GUID和其余原文不变。仅节点验收，不另写报告；未打包。

2026-12-03：5个末尾弹层锚点已核对并采用：Directory选择框、Mail/Shop确认条和BattleResult徽标原点/背景条。复用原页面布局owner，结算View按实际父尺寸计算位置、Binder渲染订阅随scope释放；同步生成入口。4比例20组原根/父/完整子树前后矩形.003像素内，源仅3原PI/2原Rect四vectors，0新文档/GO且meta/GUID/其余原文不变。仅节点验收，未打包。

2026-12-03：共享按钮35已实际4/4通过并采用7个严格候选。508实例/4064状态/16968矩形最大角点差0.000732像素，颜色、资源、scale/pivot、HLG、禁用/选中/按压状态逐叶精确。4样式复用原隐式rootGO身份物化布局owner，5明确本地布局实例关闭默认owner；Tower3价格保留12个原继承零轴，Records首次隐藏模板显式发布实际宽度。未采用V1/V2失败候选，原meta/GUID与其它原文保持。节点验收，不另写报告；未打包。

2026-12-03：装备槽78、属性行24、固定按钮23已联合实测并采用最终5资产；Slot→Stat→Fixed每个中间源字节严格衔接，未将未单独测过的中间Hero冒称实测。最终Edit3/3、Play8/8；Slot4104行/52帧/36原生显示转移及10拒绝负例通过，最大角点差0.000346像素，45原生高度比和scale精确；修正左helm/armor原450位置及首行隐藏槽初始化，采用原parent边缘差维护184.950012精度。Stat21原PI展开24位置；Fixed15原PI展开23，Potion2由真实布局回调维护；Common508/4064与Flow44状态同步核对。新增组件、376个缺失轴等仅在声明原文闭包内，meta/GUID/原节点身份保持。只节点验收，未打包。

## 第二批十人BP资源接入

ArenaDraftArt仅新增本批十人英雄块，旧80块与其他UI字段保持；正式Draft源清单保留原记录，接入十张原生_l卡图，源无可用_fu时不捏造替代。90人BP资源与独立英雄包从实际Unity生成，采用时保留原meta/GUID及本批限定字段，不覆盖现有竞技场布局。


## 2026-12-04 第三批十人接入（Rules20）

固定Timeline第三批使源码目录达到100人；BP仍只暴露三项公开技能，雅莉莎/史宾S4由权威追加条件内部触发，不能作为手动选项。规则20与既有击杀/复活及同次攻击光环政策同源。 采用、提交和发布状态及完整证据见[第三批记录](../../../../Docs/Delivery/HeroReleaseBatch3.md)。本批源码接入与现用试玩分开记录；未打包或切服。


## 2026-12-04 第四批十人接入（Rules22）

BP资源扩为110人，本批只追加十个英雄资源块和十张原生_l卡图，保留原UI字段及GUID。Arena权威调用显式PvP模式；伤口不由狂热开关推测。 完整分项验证与未执行边界见[第四批记录](../../../../Docs/Delivery/HeroReleaseBatch4.md)。本批未打包或切换现用服务。

## 2026-12-05 第五批十名英雄（源码接入）

第五批 c3041–c3045、c3051–c3055 仅新增十张原生 Draft 卡图和 ArenaDraftArt 的十个英雄资源块，保留旧英雄、现有 UI 字段、布局与 GUID。

本次为源码接入，未发布 Player。分项证据与边界见[第五批记录](../../../../Docs/Delivery/HeroReleaseBatch5.md)。

## 2026-12-05 第六批十名英雄（Rules25）

追加十名英雄原生BP卡图与Roster引用，生成资产只合并新增英雄字段，保留既有UI布局、节点及GUID。 [完整验收与边界](../../../../Docs/Delivery/HeroReleaseBatch6.md)。

2026-12-07 英雄说明条目补充卡琳 S2 的基础文案和觉醒条件。卡琳暴击尝试施加一回合破防，第三阶觉醒才额外取得行动。回放控制条和演出复用当前 Foundation，表现编号不匹配时仅允许查看结果和统计。[回放约定](../../../../Docs/Architecture/Adr/BattleReplay.md)

## 图集目录归属

`Res/Atlas` 的 V2 图集按独占目录收集；Draft 的通用小图在 `Textures/Draft/General`，头像在 `Draft/Heroes`，原完整 Fu 插图在 `Draft/Full` 独立取样。新增头像放入对应头像目录即可进入原图集，不把整图或字体输入页放进图标目录。旗帜图标 TokenPvpkey 由 Common ItemIcon 持有，原 GUID 与稳定地址通过 NameMap 保留。目录调整后由协调者执行 `CommonAtlases.SynchronizeFolders`，构建时 `UiAtlasPackRule` 展开目录内精灵依赖。


## ASCII 来源身份

来源清单使用 [SourceOrigins.json](../../../../Config/SourceOrigins.json) 登记的 ASCII 来源 ID 表达外部原始目录，仅 Editor／离线作者在恢复、重导入和审计时结合显式参数或 `ASTRAL_SOURCE_ROOT` 解析物理根。该来源字段不是运行时加载地址；资源的稳定地址、原生内部标识及 GUID 保持原有含义。请通过所属作者更新来源记录，不把本机完整目录或中文原目录重新写入清单。


## 英雄资源维护

新增英雄时，通过资源作者按英雄 ID 合并 ArenaDraftArt 的原生卡图引用；只追加英雄块，保留原 UI 字段、布局和既有 GUID。转职形态使用独立英雄 ID，不能用普通形态卡图代替。

## 配队和开战性能

ArenaHeroSurface 对 Model 用途保留原有贴图、蒙皮、事件定义和材质，配队只播 idle 或 b_idle。针对可识别的紧凑 2.1.27 导出在工作线程提取该动作，不能安全识别的模型保留全部动作并异步预解析。绑定最多同时准备两个，换槽和页面关闭按原请求生命周期取消。立绘、召唤和战斗仍用完整原动作。

## 配队首次显示

`FormationPresenter.BindModels` 允许已有转场的调用方接收一次首队就绪任务。按实际占用的站位加载待机模型，在当前页面相机上绘制后再报告成功。空队立即完成，后续选队沿用页内复用策略。预览解析默认最多并发两份，检测到至少 8 个逻辑处理器和 8192 MiB 系统内存时允许同时解析四份。只共享并发额度，模型、纹理和相机仍由各自页面管理。

### 切换到未缓存队伍

竞技场与资源副本共用 FormationPresenter。新角色并行准备离屏首帧，等待期间保留旧队动画。全部准备完成后同步更换四个站位和等级标识。连续切换取消旧请求，退出时释放绘制和资源。已停用的角色最多保留四个，备用渲染目标最多 8,388,608 像素，不含正在出场和准备中的角色。

## 组合召唤与入门关资源

ArenaZhHans.json 包含自选组合召唤的选择、锁定、兑换、倒计时与错误提示文案，使用 group 相关键。
