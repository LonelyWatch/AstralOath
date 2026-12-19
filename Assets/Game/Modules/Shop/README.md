# 商店

## 2026-12-19 商品目录和升级礼包

商店与竞技场交易所共用 `ShopWindow`、`ShopItem` 和 `ShopPurchase`。当前版本保留升级礼包、天空石充值、商店和交易所入口。商品名、价格、限购、可见时间及奖励在 [Config/Shop](../../../../Config/Shop) 维护。客户端以服务端返回的当期商品和剩余次数呈现。下文旧版现金商品记录用于保留美术与测量依据。

| 页面 | 目录参数 | 约定 |
| --- | --- | --- |
| 一般、天空石、传承石 | `normal`、`sky`、`transmit` | `sky` 消耗天空石购买物品。每日免费商品展开完整奖励清单。 |
| 知识粉末 | `powder` | 当期 UP 神器随召唤配置变化。知识罐每月限购一次。常驻四星、五星神器各四个位置，按配置轮换。 |
| 升级礼包 | `packs` | 当前配置 20 份，全部免费。未达等级时显示条件，达到等级后限时 7 天，每份领取一次。确认窗口可滚动查看整份奖励。 |
| 天空石充值 | `skystones` | 通过代金券兑换，档位为 6、18、30、98、168、328 券。每档首购加赠以报价中的 `bonusQuantity` 为准。 |
| 竞技场交易所 | `arena` | 保留征服点数、赛季装备目录和购买流程。 |

目录按 `serverTimeUtc` 与客户端经过的时间显示倒计时。到期重新获取报价。查看神器时使用目录中的 `artifactId` 加载对应星级、图标和通用信息面板。随机召唤券的概率表通过 `TicketOdds` 读取服务端的模板、星级及概率，由组合层统一换算成百分数。升级礼包、每日商品、代金券共用兑换接口，实际发放按回执的 `rewards` 和 `deliveryId` 展示。关闭界面或切换目录会回收商品行、闪光渲染订阅及倒计时。

### 美术与生成

- 商店参考为 12 月 19 日第一段录像 07:20–09:10 和升级礼包录像 00:05–01:25。只读来源通过 `ASTRAL_SOURCE_ROOT` 配置。运行 `python Tools/Shop/ImportCommerce.py --catalog-only` 可核对商品素材并补齐缺图，更新 [Commerce 来源清单](Res/Textures/Commerce/Source.json)，保留已有 GUID。此参数跳过通用数量控件和本地化文案。
- 运行 Unity Editor 入口 `AstralOath.Editor.ShopUiAuthor.GenerateCatalog`，按购买窗口、商品格、商店窗口的次序更新三个预制体。新增商品大图在 `ConfigureCatalog` 登记，奖励小图使用同一方法中的 `reward_` 映射。标题及奖励类型文案使用 `shop.*` 键。
- 资源地址沿用 `shop/window`、`shop/purchase`、`shop/wallet-buy`、`shop/motion`。商品格由窗口内嵌。新增 35 张图有 33 张由商店窗口直接引用，商品格和购买窗口各引用一张。`Commerce.spriteatlasv2` 采集整个 `Textures/Commerce` 目录，Foundation 构建时由 `UiAtlasPackRule` 展开目录依赖。

### 验证边界

2026-12-19 本轮商店专项 PlayMode 测试通过 19 项，包含 2348×1320 截图 14 张、2464×1200 截图 18 张，以及商品闪光位移和解绑、首购加赠、重试和历史数量字形检查。素材清单连续生成两次结果一致，新增 35 份素材的来源文件、校验值、GUID 和预制体引用已核对。

`ShopCapture.ConfiguredCatalogCardsOpenWithTheirOwnArtAndConditions` 使用真实预制体、Binder 和本地配置生成测试报价，覆盖六个商店目录和竞技场交易所。设置 `ASTRAL_RECORD_CAPTURE_DIR` 可保留 2348×1320 的页面、购买详情和滚动截图。概率表截图使用两项固定样例，仅检查布局与入口。六档价格和首购回执分别见 `CommerceCatalogTests` 与 `ShopLookTests`。旧录像的 30、155 字形对照由 `CashFooterTests` 单独提供固定样例。客户端截图用例不进行线上购买，不代表已验证正式支付、线上邮件领取、发布包加载或全部屏幕比例。

## 历史记录

普通数量和现金商品共用购买窗口。`ShopPurchase` 每次按当前商品更新外侧遮罩，分别对照原片的顶栏白字取样。仅调整关闭区域，保持商品内容、询价和确认流程。回归见 `OpacityTests`。

2026-12-06 天空石装饰的来源与输出哈希保存在 `Res/Effects/Motion/Source.json`。同目录 `CashEffect.json` 保存只读原版 CFX 的转换结果，供复核源布局。运行时通过 `shop/motion` 加载已登记的骨骼、atlas 和纹理。

竞技场商店及通用购买两组小 Sprite 各自分图集。商店右上栏共享通知、背包与更多预制，并保留已绑定的购物入口。

旗帜、行动力购买选项在绑定时保留按下亮度。选项仍可切换，确认和取消按钮各自处理按压效果。旗帜选项的 PlayMode 回归复现图标亮度变为 0.7，修后两个图标为原亮度，松开点击切换选中项。叶子货币缩略图复用 Common 的 TokenLight。

旗帜购买画面对照 `CommerceReview/Reference/Frame4.jpg`，取得在 1200 像素高画面中兑换图框比上一版低 10 像素的量测。图框与交换箭头下移 6 设计单位并保留数量文字基线。中缝复用 Common 的 ZTileBar，按原布局设置旋转及透明度，保留两个端点的亮点。

## 2026-12-05 购买与详情的本轮核验

旗帜、叶子及天空石兑换读取同一权威报价与库存；未定请求由登录会话保存原商品、数量、价格和请求ID，关闭重开及分类往返不能重算已派发意图。现金天空石只还原选档、详情和未接入提示，服务端明确拒绝现金兑换，不发放奖励。

商店商品和顶栏快捷购买在收到已验证的兑换回执后，共用 `common/single-item-reward` 的非模态单项蓝条。显示冻结报价的单份发放量乘以回执确认的份数。行动力及其自然上限、叶子等余额使用回执快照即时更新，较旧目录或重试回执按货币修订号过滤；登录顶栏沿用账号钱包合并。商品目录刷新不阻塞到账提示。参考为 12 月 3 日录像 01:24，商店上方显示到账 40 点和同步后的余额，01:26 蓝条消失。[购买回执原片帧](../../../../.artifacts/CommerceReview/Reference/Frame84.jpg)

购买/充值沿用ShopWindow、ShopItem和两个已有动作按钮，按配置切换原皮肤；数量统一嵌套Common QuantitySelect。普通40/80/60行动力使用原商品大图，钱包与顶栏继续各用货币小图。现金两张奖励卡嵌套同GUID EquipmentItemCard，仅实例启用ItemProfile；默认装备卡不变。完整作者用ShopUiAuthor.Generate，GenerateLook不能替代购买绑定步骤。

三种行动力实际3/3通过；最终20张页面由ShopCapture真实Binder/本地冻结报价捕获，现金零提交。数量拖动、最少/最多、资源不足暗态、往返绑定、迟到报价及重试的分项回执与源码位置见[本轮验收](../../../../Docs/Delivery/CommerceSpectate.md)。未打包、未接支付、未切换现用服务。


ShopItem10候选仅规范7个自有矩形、Buy/Directory外根和价格局部覆盖，既有商品根上的一个`ShopItemLayout`按实际父矩形保原羽边；隐藏模板随全窗、真实17商品仍由原Grid分配尺寸，不冻结为232×282或285.48×349.92。真实四比例40态Before已保存6520目标并取得canonical RED；源只改7组四vector、两PFI的19个既有布局值及价格AP.x/SD.x两条必要覆盖、一个GO引用和一个组件文档，原Map/GUID/meta/层级与Common不变。After待统一Unity验证，不触发购买、网络、截图、字形或音效。

本轮30个自有节点锚点候选依据四比例40态真实Before处理：24个内件的实际父尺寸始终相同，仅在作者入口转换中心锚；另6个响应式角色由既有窗口根上的Common `ShopLayout` 管理。原457.2左边距、两行商品Grid/Scroll、商品卡内部及目录确认按钮的居中/恢复writer不变。原1200目标加612实际商品格根已取得Measure通过和canonical RED，After待统一Unity验证；本轮只验节点几何，不含截图、字形、音效、交易或Native交付。

本轮命名与共用UI同步：节点规范名与源资源/服务端身份分离，绑定key和稳定地址保持；相关资源读取改用公共source key，Editor物理路径经NameMap边界。人物亮度、共享徽章、通用提示、实际红绿回执及未完成的文件迁移/Player验收见[实施记录](../../../../Docs/Plans/UiNameRepair.md)。当前已分发仍为R59，不能用历史Player结果验收新源。

主页「商店」、展开菜单「商店」和竞技场的商店入口共用 `ShopWindow.prefab`。返回时回到打开商店的页面。竞技场分类按录像使用两行横向滚动布局。商品顺序、名称、价格、货币发放数量、限购以及赛季目录内容来自 [竞技场商店表](../../../../Config/Shop/Arena.json)。

`Res/Prefab/ShopItem.prefab` 是通用商品卡。商品名称、插图、次数、周期和按钮采用原布局 `shop_item_short.csb` 的坐标。`Scripts/ShopItemBinder.cs` 用服务端回执刷新剩余购买次数。普通商品使用绿色共用按钮显示货币与价格，赛季目录使用蓝色共用按钮居中显示「确认目录」。目录上方标示当前收录的装备数量。十一个目录共收录 66 条装备，打开和关闭目录均不产生交易。[目录数据来源](../../../../Config/Shop/README.md)

`GET /api/shop/arena` 保留竞技场目录读取别名；新目录入口为 `GET /api/shop/catalog?category=arena|normal|skystones`。购买统一使用 `POST /api/shop/exchanges`，提交 `requestId/offerId/quantity/revision`，数量表示商品份数，回执以 `page` 返回余额及限购。旧购买 POST 已替换，预发行测试数据无需兼容。扣款、限购、真实库存、固定收据与操作审计同事务；项目按 UTC+8 零点切换日限，每周一零点切换周限。

每个已登录玩家的导航会话持有一个 `ShopIntents`。超时、断线、取消或无法识别的收据后，跨弹窗重开保留原请求 ID、商品、份数与目录 revision，不能按新报价改写已派发意图。有效收据或明确业务拒绝后才释放；服务端校验同 ID 的完整命令指纹并恢复原收据。原 `ShopExchangeRequests` 只留给尚未配置新组合入口的隔离旧夹具，不承担新购买。

原版商品位置及名称见用户提供的录像 02:13–02:16。所用商店背景、商品框、货币及商品图来自只读原素材，导入入口在 [ImportTowerShopArt.py](../../../../Tools/Arena/ImportTowerShopArt.py)。[实施及验收记录](../../../../Docs/Delivery/ArenaTowerShop.md)

商店顶栏显示征服点、金币和天空石。可从顶栏打开背包、邮件、聊天或快捷菜单。左侧八行及上方四个交易分类按原片布局，未开发入口共用功能提示。商品列表在最后一列预留原片可见的尾部间距。[分区尺寸、截图坐标与项目差异](../../../../Docs/Development/ArenShVisuRevisiE3A1.md)

商店左栏使用各行已有的图标、标题和蓝色选中板。页面绑定时为左栏启用 `KeepBrightnessOnPress`，按住期间保留当前亮度，实际点击并切换目录后更新选中状态。初始选中项和切换后的当前项使用粗体，离开选中状态时移除粗体。顶部快捷按钮、商品与弹窗继续按原控件反馈。原版 02:13 帧可见选中的交易所蓝板和较粗的标题。[左栏参考](../../../../.artifacts/arena-tower-review/frame-133.jpg)

竞技场商店的兑换确认与赛季目录共用 modal 根。组合层给每个页面创建同一套淡变控制器，关闭动画结束后再释放对应浮层作用域，兑换仍以服务端回执为准。

2026-12-03：商店30标准锚点已在真实Binder四比例10状态Play2/2通过；24固定成员只改保存位置，6响应式成员由既有根上的ShopLayout管理，原两行Grid/Scroll与共享确认框居中写者保留。1200目标、612真实商品格根及边界2692矩形最大角点差0.000220；未触发购买。严格30Rect四向量+1根组件引用+1组件原文外均未改；Main余1245，未打包。

2026-12-03 ShopItem10（展开20）已实际2/2通过并严格采用：6520目标含612原生Grid行、8052矩形最大角点差0.000492像素；仅7原Rect、2嵌套按钮既有19值及Price所需2条布局覆盖、原GO一个通用组件。隐藏全窗原型和真实网格尺寸分别保留，原生Grid/报价/Binder/GUID不变。共享确认框原淡入采样alpha随时钟微变，仅记录为观察，不作为本批动画或颜色验收。

2026-12-03：5个末尾弹层锚点已核对并采用：Directory选择框、Mail/Shop确认条和BattleResult徽标原点/背景条。复用原页面布局owner，结算View按实际父尺寸计算位置、Binder渲染订阅随scope释放；同步生成入口。4比例20组原根/父/完整子树前后矩形.003像素内，源仅3原PI/2原Rect四vectors，0新文档/GO且meta/GUID/其余原文不变。仅节点验收，未打包。

## 共享货币与 V2 图集

Friendship、Skystones、Flags、Energy、Gold 及竞技场征服点图标由 Common ItemIcon 持有，保留每个现用 Sprite 的 GUID 与导入设置；商品大图、骨骼和运动纹理仍归商店。CashFrame 与商店原独立背景保留在 `Textures/Standalone` 对应分类。两组 V2 图集按独占目录收集，`UiAtlasPackRule` 将新精灵与引用它的普通页面纳入同一图集包依赖。导入器与 NameMap 同步维护物理分组，界面资源地址保持稳定。

购买获得物品提示复用既有 SingleReward 原始音效和 `ScopedUiAudio`，由提示窗口作用域持有声音资源并在关闭时收尾；交易发奖仍以服务端收据为准。

`ShopGrant` 冻结已确认报价的 Resource、OfferId、数量及显示文案；它携带的旧 Sprite 对象不代表资源租约。组合层在获得物品提示的独立 BindingScope 中重新加载对应钱包或商品 Artwork 依赖，直到提示关闭后才释放，不能沿用已关闭购买窗口的资源所有权。

商店和钱包开页复用 `DelayedLoadingHint`：先清旧提示并立即进入读取状态，持续等待超过共享 350 ms 后才显示加载文字；读取完成马上呈现结果。计时及终态回写核对当前作用域与请求代次，关闭或重开不能让旧请求覆盖新状态。


## ASCII 来源身份

来源清单使用 [SourceOrigins.json](../../../../Config/SourceOrigins.json) 登记的 ASCII 来源 ID 表达外部原始目录，仅 Editor／离线作者在恢复、重导入和审计时结合显式参数或 `ASTRAL_SOURCE_ROOT` 解析物理根。该来源字段不是运行时加载地址；资源的稳定地址、原生内部标识及 GUID 保持原有含义。请通过所属作者更新来源记录，不把本机完整目录或中文原目录重新写入清单。
