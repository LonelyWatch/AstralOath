# 购买与观战本地验收

> 本轮源码与Editor局部视效自检；新包、听感与真实多客户端联机另列未验。最终源提交由协调者在 Delivery.json 冻结，未打包、分发或部署。

[打开截图对照页](CommerceSpectate.html)

## 已知差异与边界

- 首次纯树MySQL运行2001/2002，Mail事务出现HTTP503，根因尚未定位；相同21d源码与配置复跑B为2002/2002零跳过，只说明未再现，不宣称修复或归因容量/死锁。
- 战斗花园为静态原层合成与项目取景拟合，原动态分层/idle/CFX未完整还原。选人夹具与原片英雄/形态不同，英雄自带伞面/云/房间图层不可当公共背景缺失；同英雄完整场景尚未对照。
- 原生三客户端账号自然入房/观战整流程尚无收据；当前为真实后端HTTP测试与Editor页面/真实角色夹具。观众退出5/5实际通过，Root已实际看普通门图，按压/恢复由原始回归验证。
- 无权威段位字段则隐藏；区服只显示实际可用项目数据，未知realm/rank不伪造。字体/版面保留已知残差，不宣称全页逐像素一致。
- 音效未人工试听；未构建Player/签名Yoo包、未打包分发、未部署生产。Yoo11地址是生产服务的EditorSimulate加载。
- 内置浏览器因file://协议策略拒绝打开报告，未绕过；当前仅完成静态链接与媒体指纹核验，HTML浏览器渲染/播放器拖动界面未实际验收。
- 现金支付按用户确认保持未接入；七档目录/详情可查看，购买只提示未接入，0支付POST/0发币。
- StrictDraft新31图仅Root接触表及2464×1200 Pick全幅已看；参与者模板和空结果不是完整业务视觉验收。4:3底部红带/窄幅裁切、宽屏主体留黑仍为既有比例残差。

## 最终行为

钱包兑换与普通购买由服务端报价/数量/总价/限购和事务持有，冻结展示意图；重试按requestId幂等，冲突/报价更新返回明确失败。现金七档仅目录与详情，用户确认支付暂不接入，不发放天空石。
商店、强化页共用QuantitySelect同GUID，View只维护整型范围和值。购买弹板、线条与按钮复用Common嵌套资源，局部样式使用实例profile，旧默认卡/原Arena入口正控保留。
旁观复用既有ArenaDraft与BattleScene，公开DTO只读，原参与者路径保留。服务端时钟与权限为权威；胜利展示实际赢家，缺失段位不伪造。聊天通知透传、过滤历史/本人/重复并随登录生命周期释放。狂热为纯C#权威规则与冻结配置投影，不在动画中推进或结算。

## 原片、修前与修后

文件名日期2026-12-03，发布日期未确认；源媒体1倍速，不推断游戏内倍速。原帧2608×1200含左144黑边，有效2464×1200。本报告不重绘、不重存媒体，不把不同账号/角色当同态逐像素证据。
新界面在任务开始前不存在，未保存其初始UI截图。旧TopBarToken源和缺失能力/有效RED可追溯；本页Before均明确是历史中间候选、原参与者正控或受控A/B，不伪造任务前界面。

- **钱包兑换：旗帜与体力**：00:00–00:13；此图00:04。复用Common弹板、线条及圆角按钮，两个实际选项和余额不足态见下方20图。旧发暗候选单列，前景不再随背遮罩一起压暗。源几何标题小样与原同高49px，白芯宽202对194仍有约8px残差，不以追宽强改字形。 实际WalletBuy Binder + 局部固定账号DTO，未请求真实账号、未发币。 [实际After](../../.artifacts/CommerceReview/FinalPagesV6/Run20261205043350fe671b87/FlagsFriendship.png)；[原参考](../../.artifacts/CommerceReview/Reference/Frame4.jpg)。
- **天空石七档目录与静态装饰/原CFX**：00:15–00:35；目录00:28。30/155/990/3800上排，60/320/1800下排；现金目录不提供假支付。静态649×117原装饰与原生CFX是两层，不能以扫光替代静态字。 商品图/尺寸/间距按原源实例配置；Arena原ShopItem入口不整体改大。 [实际After](../../.artifacts/CommerceReview/FinalPagesV6/Run20261205043350fe671b87/SkystonesCatalog.png)；[原参考](../../.artifacts/CommerceSpectate/Reference/KeyFrames/Ref028.jpg)。
- **现金详情与奖励卡**：00:20与00:30两档同态参考。复用Common EquipmentItemCard同GUID实例profile，方形等级底、深色footer和数量各有归属，旧Common默认行为正控保留。 七档全部可看详情；点击购买只提示未接支付，不提交也不发币。 [实际After](../../.artifacts/CommerceReview/FinalPagesV6/Run20261205043350fe671b87/CashThirty.png)；[原参考](../../.artifacts/CommerceReview/Reference/Frame20.jpg)。
- **普通体力详情和正确商品图**：01:22；01:34目录交叉核对。40/80/60三个offer均使用原167×158商品大图；Wallet、顶栏和tooltip货币小图独立保留。补源竖线、颜色与字号，本页实例正文材质不改变全局RoundCaption。 实际3offer/数量1与max资源断言及小图正控通过；字体身份有记录，不宣称逐像素同字形。 [实际After](../../.artifacts/CommerceReview/FinalPagesV6/Run20261205043350fe671b87/EnergyPurchase.png)；[原参考](../../.artifacts/CommerceReview/Reference/Frame82.jpg)。
- **一个数量条用于商店和强化**：用户899×163附件；录像01:17–01:25数量交互。最少、−1、整数滑条、+1、最多及1/88显示共用同一GUID。原40×40贴图的白芯21×21；旧22设计矩形把白芯一并缩小，现保原40设计尺寸，52拖拽命中区不变。 附件与全屏尺寸不同，须比较控件内比率；下方12张为真实GPU柄ROI，不是12个完整页面。 [实际After](../../.artifacts/CommerceReview/FinalPagesV6/Run20261205043350fe671b87/QuantityOne.png)；[原参考](../../.artifacts/CommerceSpectate/Review/QuantityOriginal.png)。
- **观战复用既有ArenaDraft**：01:48–03:48；此图02:10。沿原ArenaDraft同GUID以只读Binder显示公开选禁。最新标题四比例真实renderedCharacters完整，原Ellipsis模式、字体及关闭恢复合同不变。原Ref130灰大面是c2062伞面；155s云与210s房间图样在对应c1172/c2125原portrait atlas内，未证存在缺失的公共暗云层。 严格Main输入5c的最新31图；Root已看31图下采样接触表及2464×1200 Pick全幅，未逐张全幅验完。ParticipantBefore是未打开参与者业务的模板正控，白CTA/0CP不是真实参与者入口通过。HostWinner/Draw为空结果夹具，不替代真八角色NativeGardenScene胜利证据。角色与原片不同；4:3底部红带/窄幅裁切、宽屏主体留黑保留为无对应原片的布局残差。 [实际After](../../.artifacts/CommerceSpectate/FinalDelivery/StrictDraft/Captures/Run12050724134cacbe/2464X1200/Pick.png)；[原参考](../../.artifacts/CommerceSpectate/Reference/KeyFrames/Ref130.jpg)。
- **原BattleScene、真实八角色与NativeGarden**：03:52–04:39；此图04:09。使用原场景与实际八角色资源；NativeGarden从只读原atlas/层字段生成并有显式源frame，mock-only等比框适配不污染原Castle分支。 当前花园是静态合成与地标拟合/overscan策略；原动态分层、idle和CFX未完整还原。此图为本地观众DTO驱动，不是三账号原生联机。 [实际After](../../.artifacts/CommerceSpectate/ReuseDraft/NativeGardenScene/Run1205034848766a27/SpectatorLive.png)；[原参考](../../.artifacts/CommerceSpectate/Reference/KeyFrames/Ref249.jpg)。
- **观众退出按钮：原生普通/按压与释放恢复**：04:09原观众战斗；退出行为以真实Flow合同验收。仅观众分支将既有返回按钮切成原退出门图及SpriteSwap按压图，监听与矩形不变；释放后精确恢复原暂停样式。实际5/5含八角色退出/胜利释放和原Artifact返回正控。 普通图e261、按压图0fd，解除恢复81b，rectBefore/After完全相同。实际Editor图已保存，Root已看普通门图，按压/恢复由实际5项验证；不是原生联机或Player证明。 [实际After](../../.artifacts/CommerceSpectate/WatchExit/Green/Frames/ObserverExit.png)；[原参考](../../.artifacts/CommerceSpectate/Reference/KeyFrames/Ref249.jpg)。
- **胜利资料和真实原生徽章**：用户单独胜利附图，非录像04:09战斗帧。原胜利骨骼和atlas；两条金线经原图与真实槽隔离核实，不删槽。赢家文本位于徽章上层，真实终态隐藏战斗操作HUD并在释放后恢复，保留比分与八角色。 徽章项目坐标/比例来自实图拟合。缺权威段位字段则隐藏；区服按实际可用项目字段显示，不能用等级或虚构资料代替。 [实际After](../../.artifacts/CommerceSpectate/ReuseDraft/NativeGardenScene/Run12050349158ef358/SpectatorVictorySettled.png)；[原参考](file:///C:/Users/Admin/AppData/Local/Temp/codex-clipboard-ec10aed0-1744-407f-a551-07ec557f1486.png)。
- **即时聊天气泡与生命周期**：06:16.8–06:20.4，原片19点每0.2秒。通知由真实消息入口过滤初次历史、本人、重复和偏好；共用登录通知层透传点击，替换、取消与登出释放。原四图为Enter/Shown/Replace/Hidden真实节点，新增85帧实际GPU ROI记录完整淡入/保持/淡出。 连续片段实际Editor 1/1通过，2.8202452秒unscaled、1漏采槽。最终Exact MP4按实际时戳、1/1000秒时基VFR编码，完整解码85帧/2.83秒（毫秒量化与尾帧），未插帧、无音轨。Root已看帧与Timeline；不是Player或声音验收。 [实际After](../../.artifacts/CommerceSpectate/Captures/CommonFinal/NoticeShown.png)；[原参考](../../.artifacts/CommerceSpectate/Reference/ChatTiming/Timing.jpg)。
- **狂热规则投影与提示面板**：弹层为04:09.9；04:09整数帧仅live HUD，不冒充弹层。权威完整行动计数驱动七阶段与五修正；服务端冻结配置/回放，客户端hydration还原最大生命。新12组stage0/3/7×4比例实际字形完整、间隔49.563..90.345design。此次是当前源鲜绿回归，未改产品；旧重叠图是历史中间候选且没有源pins，不能回溯成当前Main。 fresh8来自真实BattleFrenzy Binder隔离UI夹具，0角色/0HTTP/0音源；Inputs记录实际Root/对照Main、7文件与12精灵无差异。静态背景直接绘sprite，不能代替原BattleScene取景、完整战斗动画或声音验收。 [实际After](../../.artifacts/FrenzyReview/Ui/FinalPinned/Stage3Open.png)；[原参考](../../.artifacts/FrenzyReview/Ui/Opening/Ref249.9.png)。

## 实际验证

- [商品图与小图所有权 3/3](../../.artifacts/CommerceSpectate/EnergyProductsGreen/PlayMode.xml)：实际Editor三offer及幂等/错误归属拒绝；不验证真实支付。
- [观战标题与关闭恢复 2/2](../../.artifacts/CommerceSpectate/WatchTitleGreen/PlayMode.xml)：四比例实际TMP字符/rect；TitleFrames.json不是PNG。
- [观众退出/按压恢复与真实Flow 5/5](../../.artifacts/CommerceSpectate/WatchExitGreen/PlayMode.xml)：原门图/SpriteSwap/矩形及作用域精确恢复，含原Artifact暂停正控；不依赖真实网络。
- [最新商城20图采集 1/1](../../.artifacts/CommerceSpectate/ShopCaptureFinalV6/PlayMode.xml)：实际Editor相机、本地报价、0支付；不等于逐页视觉批准。
- [聊天85帧真实GPU连续采样 1/1](../../.artifacts/CommerceSpectate/ChatVisualFinal/PlayMode.xml)：同一真实Binder与相机，实际unscaled时戳VFR、1漏采槽；Editor无音轨片段。
- [狂热完整标题/字形间隔 1/1鲜绿](../../.artifacts/CommerceSpectate/TitleRedBackdropCheck/PlayMode.xml)：只统计FrenzyTitleTests一例；该联合XML另一例Galaxy历史失败不算Title RED。12样本已全记录，产品没有为本项更改。
- [狂热带输入指纹fresh8图 1/1](../../.artifacts/CommerceSpectate/FrenzyVisualPinned/PlayMode.xml)：实际7files/12sprites与Main无差异；旧FrenzyFinal只有Receipt且无输入pins，不能对应当前版本。
- [既有原生银河绘制与精确恢复 1/1](../../.artifacts/CommerceSpectate/DraftBackdropExactFinal/PlayMode.xml)：已有c1034同watch portrait renderer的受控A/B与FFD恢复；无产品改动、不新开放英雄或公共背景。
- [地图路由与源frame 4/4](../../.artifacts/CommerceSpectate/NativeGardenRoutesGreen/PlayMode.xml)：实际frame/等比/原Castle分支与资源读取；不等于原动态花园完整还原。
- [真实资源/八角色/层级联合 7/7](../../.artifacts/CommerceSpectate/NativeGardenYooFinal/PlayMode.xml)：含Yoo Editor模拟、实际8角色、Flow、MockHUD、WinnerLayer。各项不重复加成。
- [旁观服务端定向 16/16](../../.artifacts/CommerceSpectate/PresenceFinal/Green.trx)：真MySQL + ASP.NET TestServer/HttpClient合成身份；含旁观7例，不是三个Native客户端入房录像。
- [历史工作区MySQL组合2032/2032（非最终纯树）](../../.artifacts/CommerceSpectate/ServerRoot24/ServerRoot24.trx)：仅对应当时含WIP的Main工作区组合，0跳过；不替代b55a纯451树的新2002 fresh MySQL或13门结果，也不是部署证明。
- [最终纯树MySQL首次（保留真实失败）](../../.artifacts/CommerceSpectate/ServerPure451/PureServer.trx)：首次纯树MySQL运行2001/2002，Mail事务出现HTTP503，根因尚未定位；相同21d源码与配置复跑B为2002/2002零跳过，只说明未再现，不宣称修复或归因容量/死锁。
- [同源码同配置MySQL诊断B](../../.artifacts/CommerceSpectate/ServerPure451B/Receipt.json)：独立真实MySQL，未再现首次Mail503；不是修复证明、不是部署或Player。
- [严格Main Draft输入合同与31图](../../.artifacts/CommerceSpectate/StrictDraftNative8/Receipt.json)：截图Capture.json明确记录输入5c；整组运行后镜像为89b，具体重写阶段未定位；Main/index未被覆盖。

## 采用与影响

Root按SHA/GUID限定采用共用购买/数量、原选人页观战、赢家/Frenzy资源与11新地址，既有meta不改。51项其它源码WIP继续留工作区；必要目录租约4件与状态替换7件仅纳纯修复，工作区旧路径改动保留。源码提交身份以独立最终交付收据为准，未打包、未分发。
现金支付未接入、音效听感、Player与签名包、真实三客户端联机、选人背景以及原动态花园不以Editor测试代替。
保留当前视觉残差、未试听和无Player/三客户端实机边界。首次Mail503待定位；下次复现只补最小MySqlException.Number级诊断，不在本轮新增代码。Root最终采用文档并按最终Git交付收据冻结版本；HTML浏览器交互仍未实测。

[完整20+31+12图清单](../../.artifacts/CommerceSpectate/FinalDelivery/Manifest.json) · [源码/资源GUID与SHA附录](../../.artifacts/CommerceSpectate/FinalDelivery/Appendix.json) · [Root自检数据](../../.artifacts/CommerceSpectate/FinalDelivery/SelfReview.json) · [451路径/OID/SHA与入口行号](../../.artifacts/CommerceSpectate/FinalDelivery/Source451.json) · [最新31图实际看片范围](../../.artifacts/CommerceSpectate/FinalDelivery/StrictDraftReview.json)


## 提交树与最终门禁边界

精确451业务树21d3的13门实际全过：Server1876通过/126DB条件跳过，State15/15为同TRX子集。真实隔离MySQL首次2001通过/1Mail503失败，原因未定位；同源码同配置B复跑2002/2002零跳过，未再现不等于修复。严格Main Draft输入的8合同与最新31图已完成，实际看片范围与比例残差单列。最终含文档Git提交/交付收据由Root另冻。

- **451业务树与完整blob导出**：21d3精确34564blob导出通过；451业务路径/OID/SHA及入口行号齐。ExportV5逐blob校验；两次仅测试因果时序修正，产品不变。最终Git另加文档，不循环写自身提交。 [Source451.json](../../.artifacts/CommerceSpectate/FinalDelivery/Source451.json) · [ExportReceiptV5.json](../../.artifacts/CommerceSpectate/StageCI/ExportReceiptV5.json)
- **Root实际视觉自检**：20态与11分区已填接受范围及残差。按Root原SelfReview展示，部分为20态接触表，另标全幅查看项；不推成每张全幅、同英雄逐像素或HTML浏览器交互通过。 [SelfReview.json](../../.artifacts/CommerceSpectate/FinalDelivery/SelfReview.json)
- **PureUI444首轮**：15通过/1环境设置失败，独立Yoo复跑1/1。唯一失败为未设D盘证据输出目录。原首轮仍为15/16；独立重跑不能拼成同轮16项全绿，也不称Player包验证。 [Receipt.json](../../.artifacts/CommerceSpectate/PureNative16/Receipt.json) · [PlayMode.xml](../../.artifacts/CommerceSpectate/PureNative16/PlayMode.xml) · [Receipt.json](../../.artifacts/CommerceSpectate/PureNativeYoo/Receipt.json)
- **State最小修复来源与历史回归**：历史RED12(6过6失败)与历史15分列；新Run7内State15/15。仅小状态替换两caller及必要helper/测试；Windows1175、1MiB、同目录/身份/SHA、1秒有界重试，不删除后Move。新State15/15来自Run7同一Server集的选中子集，不是独立15-run，也不代表126跳过DB及其余13门通过。 [Ready.json](../../.artifacts/CommerceSpectate/StateReplaceFix/Ready.json) · [StateActualRed.trx](../../.artifacts/battle-record-review/BoundPath/StateActualRed.trx) · [StateFreshGreen.trx](../../.artifacts/battle-record-review/StateReplace/StateFreshGreen.trx) · [StagedReceipt.json](../../.artifacts/CommerceSpectate/StateReplaceFix/StagedReceipt.json) · [StateReview.json](../../.artifacts/CommerceSpectate/FinalDelivery/Checks/StateReview.json)
- **PureContent451与精确Shared的Yoo**：完整Content exit0；新独立Editor Yoo1/1。Content日志真实记录所有场景通过；六Shared精确同步后的Yoo真实加载11地址。新版仅Server测试时序一blob变化，产品不变；这两项仍不替代13门/真实MySQL/Player。 [Content.log](../../.artifacts/CommerceSpectate/StateReplaceFix/PureContent451/Content.log) · [Receipt.json](../../.artifacts/CommerceSpectate/PureNative451Yoo/Receipt.json)
- **13门与最终纯树MySQL**：Run7十三门全绿；独立MySQL B2002/2002零跳过。同21d树：Run7 Server1876通过/126条件DB跳过，State15/15为其子集；真MySQL首次Mail503失败保留，B同配置复跑未再现，未定位且无产品修复。 [FoundationReceipt.json](../../.artifacts/CommerceSpectate/StageCI/Run7/FoundationReceipt.json) · [StagedServer.trx](../../.artifacts/CommerceSpectate/StageCI/Run7/StagedServer.trx) · [PureServer.trx](../../.artifacts/CommerceSpectate/ServerPure451/PureServer.trx) · [Receipt.json](../../.artifacts/CommerceSpectate/ServerPure451B/Receipt.json) · [Review.json](../../.artifacts/CommerceSpectate/StateReplaceFix/Mail503Review/Review.json)
- **提交安全与空白例外**：指定451树秘密/无关产物/GUID问题0；cached diff实际exit2。1120条空白提示中1118为标准Unity空字段，2为ShopMotionAuthor内嵌YAML；普通源/脚本/JSON正文额外问题0。不能写git cached check全通过；该审计对应7f4，下一test-only树由Root最终核。 [Receipt.json](../../.artifacts/CommerceSpectate/FinalDelivery/Checks/Receipt.json)
- **ArenaDraft严格采用资产与新媒体**：严格Main输入8/8通过，31最新图已替换旧候选。截图Capture.json明确记录输入5c；整组运行后镜像为89b，具体重写阶段未定位；Main/index未被覆盖。1909文档ID/506Mono/Map76同；极小toggle覆写与float/顺序差见独立审计。Root只看接触表+Pick全幅，不把模板/空结果当真实业务，既有真八角色胜利After保持。 [Receipt.json](../../.artifacts/CommerceSpectate/StrictDraftNative8/Receipt.json) · [Applied.json](../../.artifacts/CommerceSpectate/FinalDelivery/StrictDraft/Applied.json) · [ImagePins.json](../../.artifacts/CommerceSpectate/FinalDelivery/StrictDraft/ImagePins.json) · [StrictDraftReview.json](../../.artifacts/CommerceSpectate/FinalDelivery/StrictDraftReview.json) · [DraftAssetDelta.json](../../.artifacts/CommerceSpectate/FinalDelivery/Checks/DraftAssetDelta.json) · [Review.json](../../.artifacts/CommerceSpectate/FinalDelivery/StrictDraft/Review.json)