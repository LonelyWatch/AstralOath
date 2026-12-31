# Unity 资产作者

Foundation 构建期间使用 `BundleLayout` 对非寻址依赖分组，退出时还原采集器。角色动作数据、贴图、演出和独立音频库按不同变更频率打包。原生缓存只读，`BundleAlignment` 在 YooAsset 生成物理文件名之前复用一致的 LZ4 块，记录可重用布局和物理摘要。修改规则后运行 `BundleLayoutTests`，逐平台复验纹理、Unity CRC、地址与依赖。

## 知识罐

使用 `Tools/UI/同步知识罐图标` 或执行 `AstralOath.Editor.KnowledgeBottleArt.Synchronize`。在已经登记的知识罐商品纹理上生成商品与物品两个精灵，刷新背包、奖励、邮件、商店及公共图集记录。切片通过 Unity Sprite Editor 的数据接口写入。重复生成须保持纹理 GUID、两个精灵文件编号和既有引用稳定。

### 退出确认

`DungeonPauseAuthor` 创建暂停页时保留嵌套的通用确认预制，确认区域按 `ConfirmationLayout` 设置。核验副本和竞技场两处取消返回暂停、确认只触发一次，以及顶部标题和正文的最终样式。

运行 `ArenaUiBuilder.SyncHomeHeroes` 可按战斗目录重新生成英雄资料。生成器分别读取三觉前后的说明、基础冷却和附加效果，仅在存在差异时写入觉醒前的整组资料。同步时先生成战斗配置，再生成 `HomeHeroArt.asset`，保留原有资源标识。

`ArenaUiBuilder.SyncImprintArt` 同步英雄条相关图集引用。`HomeHeroArt.rosterLock` 复用已有的 `CmIconEtclock` 白色闭锁图，详情开关仍用原有资源。更新引用后再次运行同一入口检查生成结果稳定性。

`ArenaUiBuilder.SyncImprintFamilies` 从战斗目录的角色名称键同步 `HomeHeroArt.Hero.imprintFamily`。完整生成和 `SyncHomeHeroes` 使用相同规则。刻印列表先展示服务端允许消耗的实例，再展示同组受保护的英雄。分组仅用于展示，无法据此发起消耗。

`Tools/游戏主页/同步刻印材料槽装饰` 调用 `ArenaUiBuilder.SyncImprintArt`，同步 `HomeHeroArt.promotionStar.imprintDecoration` 的 `MemoryImprintBg3` 引用以及 `Growth` 下的 `ImprintPlate`、`ImprintTag` 和 `ImprintSocket` 三张图，按 D、C、B、A、S、SS、SSS 顺序绑定 `HeroDediA` 档位图。完整生成英雄索引时绑定相同资源。无需重建升星预制体或更改资源地址。

黄色卡底以项目已有的 `HeroBgNormal` 对照用户提供的 `Screenrecorder-2026-12-28-23-18-52-413.mp4` 校色。`Up!` 角标与空槽分别取自该录屏约 97 秒和 82.9 秒处。此次未直接导入外部原图。

`SettingsBuilder` 生成显示页的帧率选项与绑定，调整布局时同步生成 `GameSettings.prefab` 并保留已有资源标识。运行时偏好由 `ClientPreferences` 管理。

英雄操作区用 `ArenaUiBuilder.InstallHeroActions` 同步既有锁图，新增与已安装实例共用 `SetHeroLockMark`。副本奖励在 `DungeonUiAuthor` 中复用 `RewardItem`，通过 `FitRewardIcon` 为备战、攻略、结算的图案留边，保持通用预制和装备卡原尺寸。

召唤舞台及配对确认使用 `SummonPresentationBuilder.BindGroupArt` 引用 `Styles/Green/ConfirmButton.prefab` 根节点的 BindingMap。重新生成后运行 `SummonBannerAndFooterTests.GroupSelectionUsesCommonGreenButton` 核对引用和按压配置。

装备背包工具栏通过 `ArenaUiBuilder.RefreshBagEquipment` 和运行时共用 `EquipmentBagLayout`。七个筛选页签采用与英雄页相同的基准宽度。神器详情的技能标签字号和闪电图标随详情栏宽度调整，生成入口见 `ArenaUiBuilder.ArtifactBagDetail.cs`。

副本备战、首领攻略和结算的普通物品通过 `DungeonUiAuthor.ReadyRewardItem` 嵌套通用奖励预制，结算装备单独使用 `EquipmentRewardItem`。更新怪物时，`MonsterAssets.Build` 按规则目录校验可玩身份及其表现资源，不依赖写死的怪物总数。后续索引生成与依赖见 [CharacterPresentation](../Modules/CharacterPresentation/README.md)。

正式游戏构建在打包工具中设置顶层 `GameApiUrl`，填写 HTTPS 根地址，可带端口。游戏请求从根路径解析。正式资源清单、签名和游戏 API 都拒绝回环、未指定及 `.invalid` 主机。通过脚本调起时，构建进程用 `ASTRAL_GAME_API_URL` 传入游戏地址。直接执行 Unity 强更入口时，也需要给该进程设置这个变量。

正式强更由 `FoundationSceneEndpoint` 在 Unity 处理启动场景副本时写入地址，保留开发场景源文件。地址属于母包，变更须重新强更。编辑器、开发 Player 与独立角色试验场保持各自入口。

打包专项包含 `PackageWindowTests` 时，调用 `Tools/InvokeUnity.ps1` 请使用 `-Mode EditMode -Graphics`。这些测试实际打开和关闭 Unity 窗口，默认的 `-nographics` 会使窗口初始化失败。隔离镜像已同步待测源码时，可加 `-NoSync` 复用镜像。

召唤选择面板使用 `SummonPresentationBuilder.BindSelectionArt` 更新通用技能预制、选中框、刻印、组合选择背景、限定徽章、配对空槽及推荐图标。远征推荐的角色编号随该步骤写入展示资源，须按已确认的角色画面维护。完整生成也执行此步骤，缺少依赖时停止。

使用 `SummonPresentationBuilder.BindConversionArt` 绑定自动传送的银光传承石和两档精灵之花，沿用现有金币与粉末资源。`ArenaUiBuilder.RefreshRankMeter` 只更新竞技场段位进度显示。

## 通用单件奖励生成

在编辑器执行“工具菜单 → 游戏主页 → 更新顶部单件奖励”或调用 ArenaUiBuilder.RefreshSingleReward。该入口更新 SingleItemReward、专用星光材质和邮件嵌套绑定。通用 RewardItem 保留自己的默认布局，单件蓝条在实例上定位。完整生成邮件时仍由 BuildSingleItemRewardAssets 创建同一蓝条。

## 备战和背包作者入口

DungeonUiAuthor.InstallReadyManagement 更新 DungeonReady 的管理队伍与自动配置控件。ArenaUiBuilder.RefreshBagHeroLevel 只修改 HeroInventory 背包行等级字号，完整生成使用同一字号。两者沿用已有预制及其资源地址。

`ArenaUiBuilder.RefreshTowerRanks` 为尚未接入段位的旧竞技场预制补齐入口和段位情报面板。已有 RankPanel 时保留原节点。完整生成随 BuildArenaTower 调用 ConfigureTowerRanks。段位行和分组由模板复用，共用通知红点、确认按钮、奖励底框和货币图标。面板以内框设计高度 720 为准，宽度不足时整体等比缩小。

更新通用装备详情用 `ArenaUiBuilder.RefreshEquipmentDetail`，等级数字图集用 `ArenaUiBuilder.RefreshEquipmentDigits`。后者包含 TMP 绘制线条需要的下划线字形。同步检查模板、领奖、已穿戴三种状态以及角色召唤卡的插图裁切。

`AstralOath.Editor.ShopUiAuthor.GenerateSeason` 更新商店预制里的赛季商品行、次数、价格和钱包。生成器会移除旧简易详情和绑定。只读详情由运行时复用库存模板。

执行 `AstralOath.Editor.ArenaUiBuilder.UpdateDailyMailRewards` 可单独更新 `RookieRewardArt.asset` 的友情点数、银光传承石、声誉和每日成就增益图标。完整生成签到资产也会登记相同键。运行前先执行[两张每日奖励图标的原图导入](../../../Tools/Mail/README.md)。

## 更新召唤愿望单

运行 `AstralOath.Editor.ArenaUiBuilder.GenerateWishFilterOnly` 仅更新召唤窗口的愿望单筛选。筛选控件复用英雄列表的预制和绑定，保留窗口资源地址和原 GUID。检查 `SummonOfferTests` 的筛选、切换和已选状态用例。

## 2026-12-19 商店、背包和奖励的增量生成

使用 `ShopUiAuthor.GenerateCatalog` 生成目录及购买预制。已有背包使用 `ArenaUiBuilder.UpdateArtifactSaleTools` 更新自动选择边框与竖线端饰。`ArenaUiBuilder.InstallRankCap` 在原节点上修改数字字库和背景，`DungeonUiAuthor.GenerateStageCompletion` 同步难度条样式。生成后核对引用和差异，保留已有预制与脚本的 GUID。

## 好友与浮层

`ArenaUiBuilder.BuildFriends` 生成 PlayerProfile 的 `FriendWindow`，依赖同模块的 `FriendHall.asset` 与 `FriendSent.wav`。与 `BuildPlayerProfileAssets` 共用删除确认和资料展示资源。调整底色时，`InfoModalAuthor.UpdateBackdrop`、`ArenaUiBuilder.UpdateNoticeBackdrop` 和 `DungeonPauseAuthor.Generate` 分别维护通用信息、横向提示与战斗暂停。深灰预设由 `SourceOverlay.Apply` 登记到 Common 材质目录。

## 编队与资料入口

`ArenaUiBuilder.GenerateHeroRosterCard` 更新独立横条。已有编队运行 `TeamFormAuthor.InstallSeatIcon` 将独立副本替换为内嵌的 `HeroRosterCard`，更新位置按钮和四个通用等级牌，重连竞技场别名。副本与竞技场均通过 `TeamFormation` 引用同一英雄条，校验时按最终预制来源判断。`ArenaUiBuilder.InstallHeroActions` 更新英雄管理与传送，`GenerateEnemyInfo` 将免疫折叠区加入英雄资料预制。`GenerateSummonUiOnly` 更新召唤入口和神器对比面板。后两者只处理相应模板，完整构建也使用相同配置。

## 萌新签到资源

执行 `AstralOath.Editor.ArenaUiBuilder.GenerateRookie` 重建萌新签到预制、图标图集及奖励资源，并注册两个 HomeArena 地址。主生成入口也会调用此方法。使用 `ArenaUiBuilder.Validate` 校验实际收集地址和预制绑定。[资源核对](../../../Tools/Attendance/README.md)

英雄升级语音按 `Home/Res/Sounds/LevelVoices` 目录收集。运行 `AstralOath.Editor.UiAudioCollector.Refresh` 同步收集配置，使用 `GrowthVoiceTests` 检查音频导入和地址。

普通装备强化改动后执行 `AstralOath.Editor.ArenaUiBuilder.SyncEquipmentForge`，再执行 `AstralOath.Editor.ArtifactUpAuthor.Generate` 更新英雄背包中的神器强化区。两页共用 Home 下的 `ForgeGlow.mat`。已有预制原位更新，保留数量选择和强化角标的公共预制来源，结果扫光绘制在数字下层。

修改技能消耗与强化说明后运行 ArenaUiBuilder.SyncHomeHeroes，让英雄页和战斗长按说明使用同一份词条。MonsterBattleAuthor 从 MonsterArt 的独立横图字段生成战斗引用，导入步骤见[怪物工具](../../../Tools/Monsters/README.md)。

使用“工具栏 Tools → 游戏主页 → 生成设置”单独刷新设置预制和收集项。设置和副本备战的底图共用 `Common/Res/Materials/ReferenceBackdrop.mat`，不要在页面根节点上叠加全屏遮罩调色。原图对应关系与验收入口见[设置与战斗表现](../../../Docs/Delivery/BattleUiDec17.md)。

GearCardImporter 在导入时将装备图标和文案 ID 一起写入图册。普通分组需填满六个部位的文案 ID。已有组合可只改图标或只改文案。[配置示例](../../../Docs/Delivery/GearCards.md)。

工具菜单「游戏主页 → 刷新装备背包工具栏与信息板」只更新装备背包和单件弹窗的工具绑定，沿用原预制和图标。整理图标随装备图册的来源清单校验。见[装备背包](../../../Docs/Delivery/EquipmentBag.md)。

`FoundationBuilder` 为入口生成黑色相机清屏和全屏底图，`ArenaUiBuilder` 生成主页时沿用它们。`CharacterLabSceneBuilder` 只将独立输出相机清为黑色，预览相机保留原色。

副本作者保存后调用`DungeonCollect.Synchronize()`，在`HomeArena`唯一登记原怪物索引的`monster/art`地址；按路径/GUID检查已有归属并拒绝重复。索引使用既有非PNG显式UserData地址规则，独立打包且保留原资产GUID。`ArenaUiBuilder`必需地址表与正式构建验证同时覆盖该入口；真实YooAsset BuildMap测试检查索引及其依赖，不能以AssetDatabase加载成功代替发行地址检查。

`DungeonCollect.Synchronize()`在`CommonFormation`保留共用队伍预制与图集的原公开地址；图集显式使用`UiAtlasPackRule`和对应图集bundle。自动`UiAtlasDependencies`遇到唯一且配置正确的显式图集owner时只补同包成员，不再次登记图集；迁移后已空的旧图集保留GUID并跳过。真实Foundation构建图回归同时验证完整地址、同步幂等、唯一归属及消费者依赖。

`DungeonStageAuthor.Build()` 从正式Damed来源输出创建独立世界预制、PMA材质和 `DungeonStageCatalog`，只写BattleScene/Res/DungeonStages/Damed；不修改Scene、既有WaveArt或其他模块。源配置、选择性导入和Native校准边界见Tools/BattleScene/README.md。原资源路径和atlas内部身份保持，已有资产/meta GUID不重建。

## 副本跑动与结算衔接

DungeonWaveAuthor.InstallRunArrow 从现有副本波次目录读取箭头骨骼、CFX、粒子和图页，复用已有粒子贴图。单独更新共享 DungeonWaveArt 配置时使用此入口，重新生成整套波次配置时保持相同的绑定和时长。

## 配队和战斗左上角的局部生成

`DungeonUiAuthor.InstallReadyLight` 根据副本来源清单只导入队伍暗底，应用准备页背景材质并保存准备页。`ArenaUiBuilder.GenerateDinmedNumbers` 在既有数字字库中补齐波次斜杠。运行波次素材导入后，`DungeonWaveAuthor.InstallCounters` 更新技能横幅、计数和路线引用。完整生成也调用同一配置逻辑。

### 原声绑定入口

ArenaUiBuilder.InstallFormationSounds 将通用配队与开战音频绑定至 GameHome。DungeonWaveAuthor.InstallDeathSound 将副本阵亡音绑定至 DungeonWaveArt。运行前先用 Tools/Common、Tools/BattleScene 的导入工具核验音频，运行后核对已有资产的 GUID 与其他字段。
