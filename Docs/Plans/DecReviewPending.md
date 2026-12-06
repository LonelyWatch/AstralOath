# 12 月 6 日待确认事项

## 优化后的实测边界

- 六个业务模块的纹理根共移动 315 张散图，图与其 `.meta` 成对移动。Unity 生成八个业务模块的 47 份图集，验证 1,915 个精灵，并重建 11 份 Common 图集。后续将聊天分隔线和召唤圆钮归到已有共享图集，最终 58 份图集包含 2,002 个精灵。Foundation 将图集和源精灵放入同一依赖包。合成素材 Windows Player 验证了普通加载会使用打包纹理，主项目的实际 YooAsset 构建图也验证了购买预制的依赖。正式签名包及设备运行仍待分发前验证。[Unity 图集日志](../../.artifacts/UiOptimize/VerifyFinalPack.log) · [Player 对照](../../.artifacts/UiOptimize/NativeAtlasOutput/Player.log)
- 合并 26 份同图同导入设置的副本，包含召唤四个圆钮和聊天分隔线。金色按钮普通、按下两种图各只保留一份 PNG，装备与普通 UI 使用各自的九宫格 Sprite。Windows 与 Android 导入目标下，三种尺寸、两种背景、两种按压状态的 UGUI 采样均一致。战斗血条以及刻度的线上与普通版本使用不同压缩或采样，保留分图。召唤金底按钮的实际页面采样还需单独验证，其他导入差异见优化前清单。[Windows 取样](../../.artifacts/CommonSpriteVariants/GoldSlice/First/Win64/Receipt.json) · [Android 取样](../../.artifacts/CommonSpriteVariants/GoldSlice/First/Android/Receipt.json)
- 右上动作、聊天和邮件头像、背包排序触发条完成共享预制接入。数字改用五处文本入口，退役 60 张独立数字图，原 `.meta` 随图归档。定向 PlayMode 20/20，新增共享预制 EditMode 9/9。竞技场塔延迟首读的黑幕回归 1/1；商店和战斗记录的单独延迟实跑仍待完成。[界面回归](../../.artifacts/UiOptimize/VerifyPlay.xml) · [黑幕回归](../../.artifacts/UiOptimize/FadeGreen.xml)

- 最终扩展回归中，EditMode 通过 29/31，PlayMode 通过 31 项、失败 4 项、跳过 26 项。六个失败分别涉及召唤再抽按钮价格牌的旧锚点断言、c2003 立绘引用、频道奖励条目计数，以及背包的槽位查找、名单卡片锚点和神器面板间距。把对应预制与角色目录换回本轮前的提交后，六项失败信息一致。真实召唤与部分背包联机用例需要本地开发服务。[最终 EditMode](../../.artifacts/UiOptimize/VerifyRoutesFinal.xml) · [最终 PlayMode](../../.artifacts/UiOptimize/VerifyFinalPlay.xml) · [召唤基线](../../.artifacts/UiOptimize/VerifySummonBaseline.xml) · [聊天与背包基线](../../.artifacts/UiOptimize/VerifyPlayBaseline.xml)

## 优化前的全项目复查

以主分支 `eeb0db4a` 为基准读取 Git 中的资源，覆盖 11 个业务模块、Common 和启动层。检查了 `Assets/Game` 中 6,052 张栅格图、299 个 Unity 文本序列化文件。其中预制和场景共 90 个。贴图用文件字节、导入器和实际序列化 GUID 交叉核对。界面复用检查实际的 `PrefabInstance`、绑定及生成入口。本次完成资源和源码复查，最终界面、按压动画及安装包行为仍需在对应改动后实测。数字和贴图的原始计数与文件路径见 [纹理清单](../../.artifacts/ProjectUiAudit/TextureInventory.json)、[图标引用](../../.artifacts/ProjectUiAudit/IconTraceSerializedRefs.json)、[控件预制清单](../../.artifacts/ProjectUiAudit/PrefabTraceInventory.json)和[数字引用清单](../../.artifacts/ProjectUiAudit/GlyphAuditRaw.json)。

### 散图与图集

- 有 256 张已由 Unity 资源直接引用、根目录无图集的 ≤256 像素小 Sprite。竞技场 66、频道聊天 38、主页 11、邮件 59、个人资料 24、召唤 58。例子包括竞技场目录的 `Bar1.png`、聊天的 `CheckMark.png`、资料页的 `Eye.png` 和召唤的 `BtnGachaGold.png`。另有小图仅由动态路径或独立贴图方式使用，列入完整清单供按用途核对。尺寸仅用于筛选。
- `Arena` 的 `ChatStickers`、`Draft`、`Tower`，`BattleScene` 的 `Backgrounds`、`Frenzy`、`Hud`、`Replay`，`Home` 的 `Artifacts`、`Entry`、`Header`、`Inventory`，`Shop` 的 `Arena`、`Commerce`，共 13 个已有 Sprite 的分类缺少对应 Unity 图集。应先按实际用途区分小控件、独立大图和开页生命周期，尤其是战斗背景及主页入口。当前 11 个 Unity 图集均在 Common。角色模块的 Spine `.atlas` 和独立帧集继续按各自渲染入口核对。[分类计数](../../.artifacts/ProjectUiAudit/TextureSummary.json)

### 重复贴图、通用图标和归属

- 按实际内容 SHA-256 核对普通 Git 文件和 LFS 图，找到 276 组源图字节相同，涉及 711 张图。其中 187 组跨至少两个业务模块，160 组完全位于 Common 之外。已确认使用的同模块例子包括战斗 `Online/AstralOathOnlineHud` 与 `Textures/Hud` 两处的 `GameHudBarHp.png`、`GameHudBarSplit.png`，以及 Home 神器与装备强化两套 `PantaBg.png`、`PantaIn.png`、`Star01–03.png`。聊天的 `GreenJoin.png` 与 `GreenSend.png` 各自被同一页面引用，切片分别为 `14/14/14/12` 和 `40/11/40/11`。竞技场目录刷新与选禁筛选也有相同的黑色按钮图，切片有差异。压缩、切片、动画采样和加载时机仍决定能否合并。[逐组文件与导入信息](../../.artifacts/ProjectUiAudit/IconTraceDuplicates.json)
- **金币、旗帜、体力、天空石和召唤券仍有跨模块副本。** `TokenGold.png` 在 Common 装备按钮和 Home 神器强化两份的文件字节相同，`.meta` 除 GUID 和行尾空白外一致。前者供顶栏和商店使用，后者供英雄背包和装备强化使用。Mail 的 `ToGold.png`、Shop 的 `Gold.png` 同属金币图标，导入格式有差异。另一个已确认的候选是 Arena、Home 两份相同导入的 `CmIconEtcbp.png`，分别用于塔阵容和英雄背包。在处理道具和属性图标时应保留道具身份、稳定地址和现有模块消费契约。[通用图标清单](../../.artifacts/ProjectUiAudit/IconTraceSummary.json)
- **共享资源的依赖方向仍有倒置。** `Common/Res/Prefab/ItemTooltip.prefab` 实际引用 Mail 的 `Bar2.png`、`ItembgStuff1.png`、`MailItemTooltipFrame.png` 和 `ToStamina.png`，被 Home、Shop、Mail 嵌套。生成器也从 Mail 取图。现有装备卡 `BoxEquip0.png` 和邮件提示框虽然字节相同，九宫格是 `50/86/50/86` 与 `65/60/65/60`，引用需保留原切片。Common 的 `EpicSeven.asset` 还将 FoundationDemo 的 `FoundationFont.asset` 用作回退字体。Home 的 `AccountHeader` 与 Arena 的 `HeroRosterFilter` 也有已经核实的横向业务资产引用。[提示框生成器](../../Assets/Game/Editor/ArenaUiBuilder.MailTooltip.cs#L51) · [预制引用明细](../../.artifacts/ProjectUiAudit/PrefabTrace.md)

### 数字艺术字

- **五处运行显示仍用数字贴图。** 模拟战选禁倒计时、在线战斗倒计时、战斗状态剩余回合、连击数、受击目标顺位。选禁和在线计时两组 `Score0–9.png` 虽然 PNG 编码有差异，解码后十组尺寸、RGBA 像素完全相同。有独立的倒计时字距、显隐和尺寸逻辑，合并字形时须保留这些显示规则。[选禁换图](../../Assets/Game/Modules/Arena/Scripts/ArenaDraftBinder.cs#L896) · [在线战斗数字](../../Assets/Game/Modules/BattleScene/Scripts/BattleOnlineHud.cs#L362) · [状态回合](../../Assets/Game/Modules/BattleScene/Scripts/BattleStatusIcons.cs#L258)
- **作者工具会重新导入已经退出运行路径的数字图。** `Draft/TeamBadges/HeroLv0–9.png` 无保存引用，原 `ImportArenaArt.py` 仍保留导入入口。`ImportHeroBagArt.py` 和 `ImportTowerShopArt.py` 还列有单独的满级散图。主页和个人资料中的 `HeroRank.png` 是固定 Rank 前缀，实际等级由 GameText 绘制。动画帧、原版整张字形纹理和固定前缀图各有独立用途。[选禁导入器](../../Tools/Arena/ImportArenaArt.py#L467) · [背包导入器](../../Tools/Arena/ImportHeroBagArt.py#L31) · [塔商店导入器](../../Tools/Arena/ImportTowerShopArt.py#L74)

### 通用控件与加载入口

- **右上动作栏、头像和排序触发条仍有重复搭建。** Shop 与 Summon、Mail、装备强化、单槽装备页面各自搭建通知、背包和更多的外层控件。相同图和右锚位置有可复用部分，显示模式和按下图保留为实例差异。聊天玩家行仍自行搭建头像底板、肖像和边框，Mail 列表和详情各自搭头像框，Home 已穿戴、装备和神器三处分别搭排序触发条。主页账号栏已有 7 个实际嵌套实例；共用 `PlayerAvatar` 有 23 个、返回按钮 17 个、货币单元 24 个，数量选择器及通用选项弹层也已跨模块复用。[动作栏生成入口](../../Assets/Game/Editor/ArenaUiBuilder.HomeMoreLayout.cs#L80) · [聊天头像生成入口](../../Assets/Game/Editor/ArenaUiBuilder.ChannelChat.cs#L70) · [实例与 GUID](../../.artifacts/ProjectUiAudit/PrefabTrace.md)
- **首屏等待没有统一走黑幕。** 召唤等待首个就绪帧。竞技场塔、商店和战斗记录的开页路径用了共用窗口协调器，各 Binder 仍在打开时分别等待列表、目录或记录首读。现有页面内加载提示与用户看到的空画面是两种不同状态，仍需用延迟首读逐页看实际显示。空白处按压也应在实际页面按面板和动作按钮分别采样，当前源码只证明通用 `GameButton` 默认会给自身图形树上色。[竞技场塔入口](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.TowerShop.cs#L50) · [商店首读](../../Assets/Game/Modules/Shop/Scripts/ShopWindowBinder.cs#L49) · [战斗记录入口](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.Records.cs#L39)

复查清单可从仓库根目录用 Python 运行 `.artifacts/ProjectUiAudit/Inventory.py`、`IconTraceScan.py`、`PrefabTrace.py` 和 `GlyphAudit.py` 重建，输入固定为该提交的 Git 对象。

## 优化前的 Common 资源候选

- **相同按钮贴图的图集采样。** 金、绿和小按钮有 7 对字节相同的 PNG。隔离 Unity 工程实际导入 Win64 与 Android，在两种源贴图导入方案上复跑。单份 PNG 的候选保留两套九宫格，在未打包取样中像素一致。打包后其中 6 对的覆盖范围改变，例如金色按下态从 147.85×56.85 变为 152×61。即使复用原 Sprite 网格，差异仍存在。小号白色正常态 `BtnSmallWhite`、奖励横板与购买底板两组在这次取样中像素一致，仍需在业务预制内核对实际材质和引用。暂时保留生产素材与切片。详见 [Win64 日志](../../.artifacts/CommonSpriteVariants/Win64.log) 和 [Android 日志](../../.artifacts/CommonSpriteVariants/Android.log)。
- **顶栏归属。** `AccountHeader` 的 7 处嵌套使用同一源预制。商店、邮件、召唤复用返回键和货币控件，各自组装顶层。整条顶栏迁入 Common 前，需要处理 AccountHeader 对业务邮件、聊天预制和本地货币图的引用。迁移必须保留稳定地址和各入口现有操作。
- **图集的正式包加载。** Editor 实际打了 11 个图集，78 个贴图 GUID 均与目录一致，所有成员通过绑定检查。最小 Win64 AssetBundle 实验中，单独收集图集可以生成独立包，但两个只引用 Sprite 的预制都没有产生指向它的清单依赖。Editor 加载这组试验包时报告运行时版本不兼容。正式 Foundation 走 YooAsset 的 Builtin 管线，还需核对资源级依赖及安装包中的实际贴图绑定。详见 [最小构建日志](../../.artifacts/DecReview/AtlasBundleProbe.log)。

## 试玩画面

- **账号升级。** 用户录像约 09:05 可见 Rank 2 补 75，10:00 可见 Rank 5 补 81，10:05 可见自然上限 150 → 161。客户端现走项目共用提示弹板。录像中的满屏等级徽章、连续特效和声音仍无对应实现。当前弹板从服务端读等级与自然上限，显示权威规则和上限变化。
- **额外回合。** 现有共享说明卡采用项目的金棕机制样式。12 月 5 日录像约 03:00–03:26 的长按画面可见普通状态卡，未找到原版额外回合同状态的独立画面。待对照色相和布局。
- **召唤下一期。** 用户说的罗非按项目现用名萝菲处理。新池从已知交接点开始。还没有提供下一期的截止时间或单独技能演示参考。
- **完整实际入口。** 隔离 Unity EditMode 64/64、PlayMode 21/21。包含黛莉亚落位、主页菜单动画、四种视口的鱼形武器取景、标题背光、购买卡片实采和艺术字渲染。召唤的有效卡池、实际立绘和退出时序已在定向夹具验证，真实登录后共用黑幕的联网用例仍需服务地址。正式签名包、母包兼容性、实际安装入口、完整音效与动画连续对照需在后续打包时执行。

原始录像文件为 `2026-12-05 07-19-11.mp4`，录制元数据为 12 月 5 日 07:19:11（北京时间），60 fps。所取片段的游戏内倍速与确切版本未确认。

## 未暂存文件整理

已保全整理前 146 项文件和逐项 SHA-256。实际字体字距、可验证的业务源码及相关回归分批入库。编辑器默认设置、一次性采图夹具、无引用的竞技场贴图、动态字体图集缓存及场景调试差异已退出工作区。可选奖励模糊当前缺少运行入口，连同着色器、材质与夹具一并归档。需进一步实看再改的三个纹理导入候选保留在备份。

本次 Unity EditMode 52/52、PlayMode 19/19，另有资产导入检查 27/27。定向 .NET 83/83、独立 MySQL 26/26，Content 验证退出 0。现行签名包与真实安装仍依各自发布回执核对。[原始文件和哈希](../../.artifacts/UnstagedCleanup/Before.json) · [客户端检查](../../.artifacts/UnstagedCleanup/PlayMode.xml) · [服务端检查](../../.artifacts/UnstagedCleanup/ServerReview.md)

## 上一轮的工作区保全记录

- 提交后核对了暂存区之外的文件。只复原确认差异限于行尾空白的 1,383 份 `.meta`。四个布尔值探针和误放的商店截图及其 `.meta` 已移到本地备份目录。原始文件在 [.artifacts/DecReview/UnstagedBackup](../../.artifacts/DecReview/UnstagedBackup) 内可恢复。
- 已验证关联的字体、购买文字材质和装备按钮切片单独提交。其余实质改动包括动态字体、纹理压缩、战斗头像的导入格式，以及其他模块的源码、测试、配置和文档。保留现有文件，待按所属需求核查。差异字段和保全哈希记录在 [UnstagedTriage.json](../../.artifacts/DecReview/UnstagedTriage.json) 与 [UnstagedProtectedHashes.json](../../.artifacts/DecReview/UnstagedProtectedHashes.json)。
- 上一轮清理后留下 148 个工作区文件，包括 81 个已跟踪修改和 67 个未跟踪文件。此次搬迁保全了其中三张竞技场贴图的用户压缩设置；Common 后备字体沿用原提交的字节入库，本机字体参数随物理移动保存在工作区。
