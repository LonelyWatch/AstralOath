# Mail

## 金币补偿与知识罐

单封金币补偿最多 50,000,000 金币，列表和领取横幅保留全部位数。服务端按实际已领取的邮箱编号接续发放，客户端不自行推算剩余额度。知识罐使用公共物品图集的 `KnowledgeBottle`，与强化和商店奖励一致。

## 定制装备附件

单件装备使用附件名称、冻结的装备说明和实际品质。收件箱、历史记录、详情、长按与领取回执都通过 [启动页](../FoundationDemo/Scripts/StartupNavigation.Mail.cs) 注入的背包图册解析图片。普通模板沿用固定图标，邮件定制装备查找指定部位的图标，未指定图片时按实际等级、套装和品质匹配默认图。多件附件在领取前保留礼包封面。

邮件不持有装备背包，也不在客户端重新生成属性。领取后使用服务端下发的装备实例。回归入口为 `MailTooltipTests.MailGearTooltipUsesFrozenDescription` 和 `GearRouteTests.MixedMailRewardsResolveOnlyEquipmentByTemplateKey`。

收件箱、历史列表和详情统一开启寄件人的圆形遮罩，裁切区跟随各自头像框，GM 标记保持在框外。参考 11 月 22 日录屏 00:51 的送货员头像，回归入口为 `MailPresentationTests.MailAttachmentRowMatchesCalendarRecording`。

星辉熔晶使用公共物品图标和传说底框。邮件单件回执优先采用材料登记的分类，与附件长按和通用领取面板一致。

## 钱包恢复时钟

`MailSession.Recovery` 在登录期用服务端 UTC 和本地单调时间计算剩余秒数。相同修订号只接受较新时间的余额。长按查看与顶栏绘制共享同一时钟，多个页面同时到期只发一次摘要请求。刷新限时 6 秒，网络失败后退避 10 秒，退出登录即取消。客户端不预测补充后的余额。

收件箱与历史邮件初次读取、刷新不再弹出底部等待消息。列表回写前检查窗口与请求代次，保留失败和领取结果。

邮件列表与领件展示均在本次窗口生命周期内准备附件图标。英雄按附件 ID 批量预取缩略图，神器按模板解析战斗图标，强化材料、货币及背包物品复用已有资源。由 [入口](../FoundationDemo/Scripts/StartupNavigation.Mail.cs) 注入加载逻辑，邮件模块不依赖具体养成模块。领取数量和奖励仍以服务端回执为准。

## 单件回执

SingleItemRewardBinder.Play 接收图标、实发数量文本、已翻译的分类与名称、物品标识。单件蓝条用 reward.key 解析物品品质，连续展示时切换底框并重置边光与粒子。MailWindow 内的 singleIcon 与 singleQuantity 引用嵌套的通用物品格。已接入 PresentReward 的邮件仍沿用通用领奖页。

## 物品底框

邮件行右侧与通用领奖列表共用 [RewardItem 预制](../../Common/Res/Prefab/RewardItem.prefab)和 [RewardItemBinder](../../Common/HotUI/RewardItemBinder.cs)。邮件行只负责格子定位和窄屏缩放。内层数量在图标下沿居中，长数字自动缩小。单件附件、信件详情、长按信息和领取回执按同一物品键选底框。多件附件保留礼包封面，展开后的每个奖励单独取品级。周奖天空石为蓝底，神秘奖牌为紫底。默认底框仍用于行动力等 1 级道具。说明来源见[物品说明与图标核对](../../../../Config/Mail/README.md#物品说明与图标核对)。

## 竞技场每周奖励

`towerWeekly` 是普通系统礼包。天空石与神秘奖牌在一封邮件中显示，长按可同时查看数量。领取后沿用通用奖励窗，支持逐项长按。结算与补投规则见[每周结算](../../../../Server/Host/ArenaTower/README.md#每周结算)。

## 每日任务奖励

`dailyQuest` 是普通多件邮件，服务端按 [DailyQuest.json](../../../../Config/Mail/DailyQuest.json) 默认冻结六项奖励，不再发放声誉与战斗金币增益。客户端只读邮件附件与实际领取回执，已发的旧邮件保留原清单。长按礼包查看清单，领取后可在通用奖励窗逐项长按查看道具说明。普通多件附件和领取界面分别沿用[原版附件说明](../../../../.artifacts/mail-reference/1122/t-25.jpg)和[普通礼包结果](../../../../.artifacts/mail-reference/1122-second/at-69.jpg)的已有组件。

登录会话接收摘要中的可空 UTC 字段 `dailyGoldBoostUntil`。仅领取回执中的每日成就增益显示本地截止时间。没有服务端时间时只显示效果说明。只更新钱包的旧摘要不会清空时间，同版本较新摘要可清除已到期效果。发放、时长和实际战斗金币由服务端处理。

原图经 [邮件导入器](../../../../Tools/Mail/README.md) 进入 Common 与 Mail 图集。使用 `ArenaUiBuilder.UpdateDailyMailRewards` 更新共享图标表，不重建邮件预制。回归入口为 `MailTooltipTests`、`MailSessionTests` 和 `MailPresentationTests.DailyQuestParcelShowsSixRewardsAndTheirDetails`。

## 未读角标和领取等待

首页与邮件窗口共用 `MailEntryBinder.BindCounter` 和 `UnreadCounter.Set`，按有效邮件数量调整底板宽度、数字和显隐。窗口内只订阅计数。领取提交期间暂时锁定输入，剩余可领行的文字保持亮度，历史行仍按实际状态置灰。额外誓约免费次数按领取日生效，配置见[邮件目录](../../../../Config/Mail/README.md)。

### 多件邮件与通用领奖的长按

普通多件附件显示一个礼包，长按给出完整清单。领取后物品图标和数量下沿都可触发通用说明，松手仅关闭详情。特殊礼物封面和直接领取的明细共用奖励组件。默认说明由 Common 的 RewardItemText 按物品标识解析，数量以回执为准。

## 2026-12-20 礼包邮件与领取

一封邮件含多种物品时显示礼包图标，长按可查看清单。领取后逐项复用通用奖励信息，松手关闭物品说明，保持领奖层。左栏选中效果贴合分界线，单封领取期间全部领取保留绿色底图并阻止重复提交。

## 2026-12-19 复用奖励标题

`MailRewardEffects.Present` 只实例化标题光带和粒子层，声音与画面随本次回执释放。全屏到账使用短时集中发射，邮件保留原有发射时序。业务层决定何时展示，动画不改变背包与邮箱。

顶栏角标和频道复用 `UnreadCounter.Set`。正文外侧遮罩使用 `SourceOverlay`，避免亮色底图穿透。改动 `ArenaUiBuilder.Mail.cs` 后用 `InstallLetterDim` 更新预制体并检查 `OpacityTests` 和 `MailPresentationTests`。

## 邮件角标

入口未读数量由 `MailEntryBinder` 提供。共享红点底图使用白色顶点色，`MailCountDigits` 调整白色字面和暗红描边，邮件页与顶栏共用。

## 新手签到附件

`rookieAttendance` 是普通可批量领取的邮件。列表优先展示服务端排序后的第一个附件。点附件图标可打开通用信件详情查看补发清单，点领取按原流程入账。奖励展示从 `ExtraItemIcon` 补充自选箱和史诗书签等图标。签到发信不消耗箱子。

打开邮箱时由外层容器渐显。`MailWindowBinder` 在首次有效列表返回后让视口从上方落位，移动中暂时屏蔽列表命中。换页签、收取和刷新只更新现有列表。

`MailWindowBinder.ConfigureGearCards` 接收按模板 ID 查图的委托。列表、详情、长按提示和领奖界面用装备附件的 `key` 查图，其他附件沿用邮件图标。

邮件资源按奖励图标、发件人、面板和控件分图集。物品提示框共享素材归 Common。列表与详情的发送者头像共用基础模板，NPC、GM 头像及原文字保留邮件侧的绑定。

顶栏计数所用原 Dinmed 字体源统一位于 `Assets/Game/Common/Res/Fonts/MailCount.ttf`，由 `Tools/Mail/ImportMailBadge.py` 和 `Res/MailBadgeSource.json` 的 `outputFont` 指向同一路径。搬迁保留源字体字节与原meta GUID，不在邮件目录再放一份。邮件仍持有自己的 `Res/Fonts/MailCountDigits.asset` 字形页和材质，Editor的 `ArenaUiBuilder.MailBadge.cs` 仅在需要创建该派生资产时读取Common字体源；计数格式、零值隐藏及既有数字显示规则不因源目录调整改变。

邮件剩余86个自有锚点的布局候选由 `MailLayout` 分别管理页面、原生168高行模板和奖励面板三个既有节点，数量文本由现有 `PresentRewards` 的144/76格尺寸同步；未被网格writer接管的隐藏格继续随实际父矩形响应。原四比例5160目标及真实克隆Before已完成并取得canonical RED，After待统一Unity实跑；210粒子、详情动画/缩放、原VLG/Scroll与嵌套Common边界不变。本轮仅验节点几何，不含截图、字形、音效或Native交付。

奖励粒子210个节点已改为中心锚并由Root采用Main，MailWindow SHA为 `bfec17fce835b76f564c660391c6856316af22d957455fd70442065a72f24049`；原pivot(.5,.767)保留，MailRewardEffects在既有Tick中将原规范化发射点按实际parentRect换成中心偏移，原位移、旋转、尺寸与FX数据不变，不硬写1080高度。`ArenaUiBuilder.MigrateMailParticles`只原文替换该池210个Rect的420行anchorMin/anchorMax，其余文档hash相同，后续创建也使用中心锚。实际旧源Before最后canonical合同真实失败；父尺寸同Single的JSON比较问题修正后，实际Play1/1通过，四比例、Inset、resize/replay共1470行由Root另按.003严格核对全部四角/parentLocalPivot，最大差0；原测试容差.01未混称.003。正式PostMail余4816非标准候选，本批减少210；不新增截图、音效或业务验收，完整页面与Native未据此完成。

2026-12-03奖励后景范围核定：原173.3/177.4帧的聊天边缘仍清晰，不套用Friend的模糊强度。Common新增独立`MailBackdrop.mat` range0预设，本轮不接入Mail：零range不捕获、没有实际视觉收益，却会要求调整现有父Image dim层及GM cover/items/关闭顺序。现有SubmitAsync→权威回执→reconcile→LoadAsync→ShowReceipt、单物品分支、同一次claim两阶段及FX/SFX全部保留。不能把通用RewardNotice夹具称为真实Mail新接线通过；原片与范围理由见[BlurPlan](../../../../.artifacts/entry-filter-review/RemainingAudit/BlurPlan.md)。

本轮命名与共用UI同步：节点规范名与源资源/服务端身份分离，绑定key和稳定地址保持；相关资源读取改用公共source key，Editor物理路径经NameMap边界。人物亮度、共享徽章、通用提示、实际红绿回执及未完成的文件迁移/Player验收见[实施记录](../../../../Docs/Plans/UiNameRepair.md)。当前已分发仍为R59，不能用历史Player结果验收新源。

账户顶栏通过 MailSession 的余额快照展示金币、天空石、征服点与竞技场旗帜。相同邮箱版本下可以接收服务器时间更靠后的余额，切换背包和竞技场时可看到自然恢复后的旗帜。[对应服务端](../../../../Server/Host/Mail/README.md)

钱包摘要包含竞技场旗帜及上限、征服点和原有货币。旗帜自然恢复或消耗时，账本版本可能相同，客户端使用服务端时间决定是否更新余额；迟到的旧快照不能覆盖新余额。邮箱自己的版本独立判断，确保新邮件与旗帜同时正确刷新。

签到与附件共用物品详情窗口。签到优先在按住格子的右侧展开，靠近屏幕边缘时避让；附件沿用原锚点。邮件窗口随所属页面的生命周期淡入淡出，关闭期间拦截输入。[本轮改动与验证](../../../../Docs/Delivery/AttendanAreFollo8641.md)

邮件附件、梅露铃签到与背包使用同一物品详情预制 `Common/Res/Prefab/ItemTooltip.prefab`（GUID `79e2dfcb8d249b64986d726e1ecc7dce`）。邮件热更程序集引用 `AstralOath.Client.UI`，通过 `Common.ItemTooltipBinder` 填入物品名、类别、描述、可选数量栏并计算浮窗位置。签到由组合层传入显示回调，背包给出长按物品的图标和实时持有数。[共用组件说明](../../Common/README.md)

11 月 29 日受控 PlayMode 从主页「活动」进入签到，点击第 4 天的誓约书签并关闭说明，验证了同一物品弹板的名称、正文、数量和生命周期。[共享说明实拍](../../../../.artifacts/arena-entry-fix/attendance-captures/inspect-bookmarks.png)

11/28 R44候选重新生成共享顶栏ChatEntry嵌套；Mail不拥有公共聊天业务，Foundation只在当前Mail opening scope绑定该入口。主页面全树扫描排除缓存Mail portal，关Mail会取消由它打开的Chat，重开只绑定一次；实际Play行为回归通过。共享确认文字用源灰180、常规字重/.06细轮廓；43纯白/过重被用户否定，失败图保留，不能因功能通过声称视觉一致。联合Editor53/53、Play14/14；Native44/包结果另验。[本轮上下文](../../../../Docs/Development/HoProfiChReferen9C52.md)

11/28后续用户复核明确43说明过白、按钮过粗，因此43下文仅是功能/构建阶段历史。当前44文字候选在Common共享预制中统一修为RGB180说明、同号内容和.06细白描边；实拍核心灰180、按钮255。当前MailPrefab8/8与邮件Play7/7通过，Native44尚待集成验证，不计入其他组件的测试数量。失败的117灰候选保留，不能把预先linear转换写作通用规则。[本轮现状](../../../../Docs/Delivery/MailUiFollowup.md)

## 邮件UI修订（11/28内容43交付）

42实际原生14状态行为通过，但按钮描边因编译shader变体缺失未过视觉终验，失败包/图保留。产品源824d49ee的内容43显式收集SVC，实际DX11 vertex/fragment均保留四种OUTLINE组合，Native1080/4K各14状态及关键帧实际复核通过；数字字体补初始化特殊`_`字形，沿用原font/atlas/material GUID且警告消失，角标仍只显示数字。Editor43/43、Play7/7；旧41/42入口普通Limited实际启动43通过。33母包文件不变，暖重开新增Yoo业务payload0；详情见本轮回执。人工试听、Native排序2秒完整视听、书签国服逐字/单独Native近照及权威恢复计时未完成，不称全部原效果还原。

提示复用嵌套Common/GameToast及GameToastBinder，2秒关闭、替换重新计时、页面取消立即隐藏。排序只播放一次普通声；领取拒绝复用UiBlocked（原片93.042/94.258波形匹配），关闭仍沿OneShots淡出。确认复用Common/SourceConfirmation完整预制与源圆角按钮，保存后重载核对四处中文及UiAccept/UiCancel，禁止用装备直边样式替代。顶栏角标按top_bar.csb固定锚点、九宫格和原Dinmed数字；零隐藏，一位31/两位38原设计宽，三位48是项目容量扩展。

附件使用原物品卡底板及方形物品底，卡内容固定480×375，GM礼物480×285；源图自带约31–35px阴影内缩，框体单独外扩留白，图标/文本不能盖框。定位跟随所点附件左侧，边缘安全约束只改变位置/整体缩放。显示原分类与描述，行动力持有量取摘要；未提供权威恢复计时不编造倒计时。书签说明来自原日文DB的项目翻译，未核实国服逐字文案；未知物品不再以名称×领取数量冒充描述。[来源、修前修后与验收](../../../../Docs/Delivery/MailUiFollowup.md)。

## 内容41系统交付历史（UI最新为上述43）

产品739ec080复用R37/app0.1.27母包，实际IL2CPP/D3D11的1080p与4K各14状态、GM自发、独立HTTP生产者事件通知、领取真实资源、礼包一次回执两阶段、历史与原页重开通过；前后摘要完整保留。API修后受影响Edit20/20，后端645/645，普通启动助手通过。38/39线上复杂字段解析和40诊断摘要漏写失败均保留，不把旧候选当交付。最终入口/准确文件/原版对照与未完成内容见[本机交付](../../../../Docs/Delivery/MailSystem.md)。267ms粒子、业务倍率/绝对同步、聚合排序差异与试听仍列边界；下文Editor历史不代替最终原生。

## 职责、地址与接入

独立热更业务模块，仅引用Core/Common、TMP和UGUI。`MailWindow : UIBaseView` / `MailWindowBinder`为普通C#；MailWindow.prefab、MailEntry.prefab只挂BindingMap和基础控件，不挂业务组件。Foundation拥有登录scope和页面返回，Mail不反向引用Foundation/Home。

- `MailWindow.Address = mail/window`；`MailEntry.Address = mail/header-entry`。Entry绑定button/count/counter/audio，audio为原btn_mail的AudioSource，按钮FeedbackSound=Silent。
- `new MailApi(Uri endpoint, Func<CancellationToken,Task<string>> bearer)`；可注入HttpMessageHandler用于真实transport边界测试。协议使用后端camelCase契约，奖励规则唯一源为`Config/Mail/Catalog.json`，客户端不决定奖励或重随机。
- `new MailSession(IMailApi)`由每次登录持有。公开Summary、Changed、Invalidated、Claimed、Uncertain及RefreshAsync/ObserveAsync/ListAsync/ClaimAsync/ClaimAllAsync/RetryPendingAsync。退出账号Dispose，不能跨登录重用。
- `new MailWindowBinder(MailWindow view, BindingScope scope, ILocaleService locale, MailSession session, Action close, Func<MailClaimReceipt,CancellationToken,Task> reconcile)`后调用InitializeAsync(token)。同一个缓存View可以每次新建Binder/scope；关闭不Dispose登录session。

## 收信与一致性

收件/历史按服务器结果展示。普通信直接领；GM先正文、点击收信才提交；打开正文/附件不减数。批领只提交确认时的deliveryIds快照，取消不POST；GM由服务端排除。奖励仅由权威回执显示，特殊gmGift同一次claim先封面、点击再道具，不第二次发奖。

页面取消只结束等待；已dispatch请求由登录token继续。IO/超时/5xx等不确定结果触发一次Uncertain，保留原requestId。Claimed包含完整affectedKinds供登录级库存/钱包校准，页面关闭后仍触发。明确4xx移除已知失败意图且不触发Uncertain。重新开页先RetryPendingAsync，不依赖旧邮件行还可见；账号退出清理全部意图。

mailbox.version、energy.revision和balances.revision分别单调合并；同邮箱版本可接受较高资源revision，新邮箱版本不能倒写旧余额。旧成功回执缺balances或revision为0时不覆盖已有新资源。首次摘要落后已知事件版本直接丢弃；serverUtc只向前更新。金币/天空石/行动力及PVP旗帜均显示真实摘要余额；旗帜与行动力同时显示服务端上限，不造固定数字。

HTTP20秒、事件心跳失活40秒；事件重连补摘要。NDJSON在累积第4097字符时中断，不先缓存整条无换行消息。迟到列表/正文有版本及tab/read意图generation守卫，切tab取消旧Read；关闭取消网络等待、移除监听/行实例/动画订阅。所有自由标题/正文richText=false，长正文可滚动。固定文案集中MailLabels稳定key，未完成的实现状态不放玩家提示。

### 协议 JSON 与嵌套礼包（11/27 原生修复）

Native候选39实际返回HTTP200且预览基础字段有效，但`JsonUtility`解析后的`mail/totalRewards`均为null，证据见 `.artifacts/mail-system-review/native-mail/runs/diagnostic39/player.log`。同源Mono对真实后台能解析，却产生递归`MailReward.children`的Unity TypeTree深度告警；因此Mono通过和AOT成员兼容检查都不足以证明该Native序列化桥接成立。

MailApi与开发GM Mail API现统一沿用现有SummonApi已经Native验证的`JsonConvert.SerializeObject(object)` / `JsonConvert.DeserializeObject<T>(string)`，复用项目已安装及R37母包保留的Newtonsoft.Json预编译插件，没有新增库、版本、AOT或第三方改动。写请求、读普通响应/稳定错误码及事件行均使用同一路径；保持默认`TypeNameHandling.None`，不启用类型名构造或放宽库默认深度界。无效JSON包装为固定文案IOException，不携带正文片段。HTTP8Mi字符、20秒、NDJSON4096字符、40秒心跳、取消及`dispatched`时机均保持原语义，`[NonSerialized] dispatched`不写进协议。

服务器允许礼包递归到depth8，客户端保留原`MailReward.children`完整树及服务端另行flatten的rewards，没有用一层leaf模型截掉嵌套信息。`GmMailWireTests`用JsonConvert写入合法八层bundle→末层137书签的HTTP fixture，覆盖玩家list/read/claim及GM preview/receipt，逐层核对children、末层数量、复合余额及无Unity TypeTree告警。旧实现实际RED2/2为零告警断言遇到2/3条原生TypeTree告警，叶数据在该Mono环境仍保留，不能表述为Mono丢树；Native39字段全null是独立实际失败。日志和XML在 `.artifacts/mail-system-review/gm-tests/wire-depth-{red,green}.{log,xml}`；最终Native内容40由协调者构建并验收，Editor结果不能替代原生闭环。

## 原素材与生成

运行前初始化Tools/ProjectEnvironment.ps1。使用项目`.tools/character-assets/Scripts/python.exe Tools/Mail/ImportMailAssets.py`最小导入，D:/sevenepic只读；音频输入是本次原声审计导出的4条FMOD WAV，需保留`.artifacts/mail-reference/1122-audio/sources`。来源/原始哈希/输出哈希、尺寸、切片见`Res/MailSource.json`。当前为62张原PNG、2400×1080原WebP解码、2张原SCT粒子贴图解码、原标题24帧图集、单项蓝条64帧图集及4条原音；不含整目录导入。

- 邮件胶囊绿按钮cap(30,12,92,35)→Unity(30,14,30,12)，不同于装备直边。正文_box_popup cap(44,44,38,140)→(44,48,48,44)；行_box_r_list边21；正文_bar_24 cap(22,4,3,17)并使用原蓝色(42,70,116)。确认金/蓝按钮200×128原cap(100,64,1,1)，不能按152×61绿色按钮切片。
- GM蓝龙npc1010_s、送货员npc1004_s；紫金邮件礼物箱为实际查看后确认的item/sp_promotion_package.png，棕红sp_7th_giftbox不是该封箱。头像使用已有圆框，头像内缩避免盖框。
- 第一阶段插画准确源为story/bg/img_event_3000days_1.webp；原框img/_frame_s.png。保留完整原图，在UI的217×123参考viewport等比放大裁切，不拉扁、不以纯色代替。源图/框的确认不意味着服务端授予了插画解锁；本项目该状态为礼包presentation。
- 标题原源uieff_msgbox_title的SCSP/CFX曲线由现有Spine38离线采样成24帧30fps图集，1024×192单帧、4×6排列4096×1152。明确ImportOverride、RGBA32、sRGB=false、平台max4096；Unity测试实际重导后检查GPU尺寸/格式。运行时RawImage与既有UiTouchPulse材质，不增加Spine运行时依赖。单项原蓝条按item_get_panel.cfx / item_get_panel_eff.cfx实际指向的_1版Spine3.8 intro/loop及intro动画采样，保留SkeletonClipping；64帧30fps、768×192单帧、4×16排列3072×3072，显式RGBA32/max4096。所有采样时间与源链哈希由同一导入器生成到mail-source，不依赖手留的临时脚本。
- 原ui_reward_popup_pati_blue_copy的3个emitter与原zodiac_star1/pati_03贴图接入UGUI；参数由导入器生成，不手改Generated数据。随机种子及显示单位缩放为项目复现参数，不能称逐粒子与录像一致。源音沿已有UiAudioPlayback AudioClip入口，关窗0.20秒淡出，没有扩Common/AOT音效枚举。

`AstralOath.Editor.ArenaUiBuilder.GenerateMail`先生成Common的SingleItemReward、MailEntry，再MailWindow；协调者全Generate额外重建各页嵌套顶栏。新增meta由Unity生成并保留，不重建旧GUID。

### 通用单项奖励蓝条与源星粒子（11/28）

单项奖励现在嵌套 `Assets/Game/Common/Res/Prefab/SingleItemReward.prefab`，原外部诊断键 `singleReward/singleEffect/singleIcon/singleQuantity/singleKind/singleText` 保留；`singleEffect` 改为UGUI `Image`，不能继续直接写RawImage.uvRect。预制只引用Common用途资源和现有基础控件，普通 `SingleItemReward : UIBaseView` / `SingleItemRewardBinder` 留在已登记Mail热更程序集，Common没有反向业务引用或新增AOT组件。基座仍用原64帧30fps、768×192格、3072×3072图集及UiTouchPulse材质，显示1024×256；源图集字节原样移到Common/Res/SingleItemReward，原GUID `2541e29b5dbb58759159550eb674bb7f` 保留。Binder创建稳定000..063索引的临时Sprite矩形，不创建新Texture；关闭owner销毁这些Sprite。SourceAdditive.shader/.mat同步移到Common保留GUID与内容，礼包原粒子只改材质路径，不替换成单项粒子。

用 `Tools/Mail/ImpoSingItRewAssC424.py` 最小重导，或全量Mail导入器自动调用它。编辑入口是只读原 `effect/item_get_panel_eff.cfx` / `effect/item_get_panel_pati1_2.particle`，专用导入器同时生成Common审计JSON和Mail `SingleItemRewardSource.Generated.cs`，禁止手改Generated。运行用既有Newtonsoft解析生成常量，不依赖JsonUtility反射复杂热更字段。来源、哈希、SCT解码、PMA像素依据、原字段与源到设计.68倍率均在 `Common/Res/SingleItemReward/source-manifest.json`。

本次实际查看原055截图及54–57秒连续36张12fps取帧：约54.417蓝闪、54.833–55.083星点密集、55.167–55.583散开并消退。源CFX在267ms后将粒子放到y35/z8；两个emitter的 `burningType=1` 是一次burst max50+30，不能把duration=-1误当成持续50/30每秒刷星。寿命为.7±.5，速度/角度/出生位置/大小/径向40±39和2500±2000、切向0±200、gravity等字段按原值使用。原五点 `colorBlends` 列顺序是time/alpha/red/green/blue，按每个粒子的归一寿命分段插值；不是礼包的近似颜色或RGBA猜测。128×128原zodiac_star1.sct解码后12356个半透明像素全部R=G=B=A，证明为中性白PMA；因此复用已有SourceAdditive，不再次乘纹理alpha或猜改shader。所有星点是UGUI Image，原方差由局部固定种子1122抽样，120Hz固定步进保证不同Canvas帧率不改变轨迹积分；不能把随机星的每个位置称为与录像逐点相同。

接入：`SingleItemReward.ForInstance(root)`，`new SingleItemRewardBinder(view, owner)`；required bindings为effect/Image、icon/Image、quantity/kind/text/GameText、particles/RectTransform（原80个Image池）。`Play(Sprite icon,string quantity,string kind,string text)`重置本次表现；`Update(float elapsed)`接Play后的累计unscaled秒，非delta；`Stop()`清场并隐藏；owner关闭Dispose解绑并释放临时Sprite。只读 `Duration` 为64/30，`ActiveParticleCount/IsPlaying`仅供表现与诊断。动画不发奖、不写网络、不自行播放另一份音效，根组合层仍按真实权威领取回执和原音入口调用。

专用四项Unity真实RED在 `.artifacts/home-social-visual-fix/reward/prefab-red.xml` / `prefab-red.log`：缺通用预制、源数据或普通类型，4/4失败且无编译错误，之后才实现。回归覆盖Common依赖/80Image、源delay/burst/曲线/加速度、图集GUID/64帧/外6键及delay前0→burst80→最大寿命后0、重播/Stop/owner清理。源取帧、PMA像素、修改前无粒子截图依据在同reward目录。当前新生成预制、联合GREEN、连续表现截图、Native及R37真实AOT兼容仍待协调者执行，不能由源码或PMA检查推为视觉通过；音频未改，实际听感未试听。

## 实际验证与证据边界

- 原片文件名日期2026-11-22，版本/原作发布日期/可见倍速未知。已实际查看原版收件、历史、正文、附件、批领确认/取消、两阶段礼包、单项提示、空箱及连续联系图。源封面与框调查为`.artifacts/mail-system-review/cover-reference/located/README.md`；紫金箱候选与精确源亦已实际查看。
- 独立.NET10同源Session行为现8/8通过，保留每次真实RED→GREEN：旧GET防回退、同request重试、关页保留回执、Claimed、energy/balances独立revision、Uncertain+脱离旧行重试、首次落后事件摘要NRE。命令`.tools/dotnet/dotnet.exe run --project .artifacts/mail-system-review/session-tests/MailSessionTests.csproj`，各阶段txt在同目录。
- Unity预制最初2/2实际RED（缺真实预制）后GREEN。最后联合Edit15/15实际通过，含真实HttpMessageHandler丢回执/4xx/NDJSON与实际GPU导入断言；该次回执`.artifacts/mail-system-review/tests/client-Edit.xml`。该次包含首次旧摘要回归。最后布局/数量适配另有下述实际图形验证；Root并行集成与Native仍需最终联合验收。
- 受控图形完整流程已实际通过一次：5封→批领取消→5→2 GM→仅GM提示→正文/附件保留下层→同次封面/2-5-5→1→行动力→0→历史GM再看不写入。1080p、4K、4:3截图已经生成并实际查看；属于客户端受控权威响应，不能代替真实数据库或Native。迟到Read在Unity有效RED后修复，最后Play2/2已绿（`tests/client-Play.xml`）；奖励数量曾因小框省略，已新增实际字形可见断言并真RED1/2→GREEN2/2，回执`tests/reward-quantity-red.xml`。单项蓝条另录70连续帧与实测Time.unscaledTime，已实际看联系图，静默视频已编码/完整解码：after/single-bluebar-editor-silent.mp4、single-bluebar-times.csv；不是Native录像，不假定采样间隔为30fps。
- 可打开原版/修改前基线/修改后图录为`.artifacts/mail-system-review/client-comparison.html`；修改前没有邮件页面。截图after目录会随最终联合回归更新，签名包/原生/分发状态由协调者交付文档给出，不能从旧截图外推。

## 仍有差异与待核

排序展开、纯文本/选一、即时满箱/满背包、开信时到期缺同版参考；排序当前保持接收时间新→旧，只提示该事实。特殊礼包封面身份已定位，奖励语义不由文件名推定。淡入曲线约0.20/0.16秒及行框运行时色调是复现参数，未证明原Tween精确曲线。

单项蓝条的CFX调用链与骨骼原帧保留，267ms附带星粒子按上节补回；源到设计.68来自既有烘帧.51×显示1024/768，原版业务的最终倍率及与录像绝对逐帧同步仍须新视听证据确认，不把源字段实现等同完整原效果。原粒子细节、所有状态原生1080p/4K、两账号实时通知与旧token、实际声音听感仍由协调者最终联合验收；本代理未实际试听，不把PCM/波形检查冒充听感。兼容检查、热更登记、签名与分发由协调者负责。源码/资源/README/变更日志须同批提交。

11/27交接前最后修正：to_covenant改用既有Summon余额同源的item/token_ticket_rare.png，修正误用绿色友情书签；只改展示图索引，不改奖励数量或规则。受控after旧图里的绿色书签是该纠正前快照，最终分发版以协调者重拍Native图为准。

`MailEntryBinder.Bind`提供顶栏入口的页面作用域监听，业务Binder命名与MailEntry预制一致；缓存入口隐藏不解绑，页面结束才精确移除自己的监听。Foundation只注入开窗动作，不再持有另一份入口业务绑定。

### 列表响应字符上限（11/27边界回归）

HTTP普通响应以`StreamReader`解码后的JSON字符数限为8×1024×1024，仍在追加下一块前拒绝超限；事件流独立保持4096字符行界。收件/历史最多100封，当前接口返回完整正文，单封正文可达8000个UTF-16代码单元。ASP.NET默认编码虽保留普通中文，仍会把合法的U+3000全角空格和U+2028分隔符写为六字符转义；原2Mi字符界会拒绝合法长正文页。当前18种资源/2礼包的保守完整页上界实测6,695,066字符，8Mi界覆盖它；未来扩充嵌套礼包或目录需重验，不能无界增加响应。

`MailResponseBoundsTests`在真实Unity JsonUtility和同源MailApi上实际1失败+1通过→2/2通过、0跳过：100封各3000全角空格+5000中文能完整读回；超过8Mi的响应仍提前拒绝。回执`.artifacts/mail-system-review/tests/response-bounds-{red,green}.xml`，调查与纯.NET真实Host DTO/Freeze/Results.Ok测量见`.artifacts/mail-system-review/response-bounds.md`。该工具未启动监听或访问数据库，不替代Native/数据库联调。

邮箱详情、附件提示、批量确认和多件奖励弹板使用统一 `UIPanelBase.Panels`。从主界面打开邮箱时外层窗口容器控制透明度，详情额外保留原本的局部位移。单件领取继续使用专用的奖励演出。

### 2026-12-02 原片邮件复核

依据本轮 Original.mp4 173.3秒邮件列表及177.4秒批领结果的实际原帧（`.artifacts/entry-filter-review/Native`，原作发布日期/可见倍速未确认），列表附件与奖励图标的数量应水平居中，六项批领奖励为三列两行。`PresentRewards`仍只消费同一次权威回执，没有动画发奖或新增网络写入。邮件钱包四项改为嵌套同一个Common `TopBarToken.prefab`，对应摘要flags/flagCap、energy、gold、crystals；窗口内摘要后续更新继续刷新，不沿用造数占位。

三项真实失败用例已由协调者取得，见 `.artifacts/entry-filter-review/MailRedNoticeGreen.xml`：旧附件为BottomRight、奖励六列、缺flags绑定。修复后重新生成 `ArenaUiBuilder.GenerateMail`、联合绿灯与本轮原生截图待协调者执行；此处不把源代码落盘当作视觉/发包通过。`MailUiFollowTests`为真实预制和Binder显示方法的隔离夹具，不是服务端领取或实导航证明。背包四页另有只读隔离7868抓图用例，不消耗材料/道具；实际截图完成后再判断布局缺口。

### 2026-12-02 二次图验：邮件横板尺寸与亮暗

实际看本轮05-mail-flags70、07-mail-six-rewards后，三列本身已正确，但物品可见板偏小、上下行过近、正文/关闭过白、源低alpha双边线在Linear中过亮。新的MailCurrencyRed/EditMode.xml真实14项中8失败（lookup+5币池+2Mail几何/ink），其余6通过后才修。源 msgbox_rewards.csb/expand：96单位物品、100单位行间距、title字体50×.63白描边、正文RGB180；底rule原高10/alpha51、顶rule高12/alpha127，close白字alpha102。静态TextOptions与可见框尺寸分开记录，未将52高的文本框当作50字体本身。

当前6项用144设计尺寸、150行距、159横距；相对纵向位置按177.4实际原帧修正。超过6项保留旧七列小图避免20项溢窗，尚无该数量的同版原片，不声称此分支完全复原。原PNG双边线与两rule复用SourceOverlay处理gamma合成，保留原alpha；body复用RoundCaption，title复用白描边RewardTitle；关闭提示保留原102alpha与独立MailClose SDF preset，FaceColor alpha为1；白色小箭头复用Common原图与普通UI材质。这些近似仍需最终图验，不凭材质字段宣称像素全同。

第一次生成曾因新局部face与既有附件RectTransform同名编译失败（GenerateUiFinal2.log），已改closeFaceColor。这是编译失败，未伪称测试红；生成成功与修后新图由协调者执行。当前MailCaptureReceipt明确本轮六项结果为内存IMailApi显示夹具，真实服务写入0。

13:54新图再次与原片自检发现关闭文字和箭头过暗，MailClosePixels记录相同区域峰值原片约177/117、当前104/31（以RGB最小通道计）。原vertex alpha102未错，额外FaceColor alpha约0.332及白箭头SourceOverlay造成额外压暗。MailCloseRed/EditMode.xml两项已实际失败后才将faceAlpha恢复1、箭头恢复普通UI合成，保留原alpha和其它横板字段；修后重新生成和新图仍由协调者复核。

随后获得横板复核发现Pop与Growth仍有独立背景代码，现三入口共用Editor.ResultBannerArt的原PNG/切片/SourceOverlay。邮件外框同时按msgbox_rewards原top119/720、height474/720，替换旧手调.17/.65；内容与真实权威回执保持。ResultBannerActualRed真实6项合同全红、GPU该项maxRuleError73后才实施；最终材质绿灯和177.4对应新图另由协调者验收，不能仅凭资源GUID相同称整页相符。

最后一次原片177.4与MailBagAfter/07近照复核确认，数量及关闭提示的白色字芯仍偏细。原TextOptions为daum.ttf常规体、RGB26的1px外描边；关闭透明度102已经正确，不能再用提高alpha掩盖。`MailInkTests`读取真实邮件/通用奖励预制的四例已实际全红后，Mail/Pop仅为数量使用新RewardCount材质、为关闭提示保留既有MailClose GUID，令TMP FaceDilate与OutlineWidth同为.18，使居中描边不再侵蚀原白色字芯；正文、标题及共享RoundCaption不改。.18是现有TMP材质空间宽度，未宣称在所有缩放及中文回退字体都精确等于Cocos的1px。原始解析、同坐标裁图及验收边界见`.artifacts/entry-filter-review/MailFontReview/Review.md`；最后生成、绿灯、重新审图与Native仍以本轮交付记录为准。


2026-12-03 信件固定1440×765面板的10个直属控件改中心锚点，位置尺寸用anchoredPosition/sizeDelta，生成入口同步。原比例、宽屏、窄屏40条记录及其后代四角前后保持，联合Edit7/7通过；只10个Rect四字段变化，旧邮件粒子210、层级、素材、业务与meta均未改。本轮按用户要求仅内部位置验收、不新增报告。

2026-12-03 邮件剩余86个布局角色采用标准锚点；Page/Row/Reward三处既有节点负责响应式尺寸，奖励数量随真实Items网格更新，未改210粒子、原生行高和共享内件。真实MailWindowBinder的4比例×15状态、领取内存回执与GM遮盖回归2/2；10536个矩形最大角点差0.000551，8次无可滚动距离的normalized0/1观察值单列。正式重扫1376→1290；按用户要求只验节点，不作本轮视觉/声音/报告或分发通过。

2026-12-03：5个末尾弹层锚点已核对并采用：Directory选择框、Mail/Shop确认条和BattleResult徽标原点/背景条。复用原页面布局owner，结算View按实际父尺寸计算位置、Binder渲染订阅随scope释放；同步生成入口。4比例20组原根/父/完整子树前后矩形.003像素内，源仅3原PI/2原Rect四vectors，0新文档/GO且meta/GUID/其余原文不变。仅节点验收，未打包。


2026-12-04 `MailEntry` 独立源根改用中心锚点并保留 88.5 × 99 设计尺寸，页面入口的明确布局覆盖及共享确认框的实际消费者位置保持；默认根联合 EditMode 2/2、70 个保存根/260 个入口/36 个横卡克隆比较通过，最大角点差 0.000244 px（阈值 0.003 px），GUID、meta 与原具体节点身份不变。未改邮件收取、奖励或弹板音画，证据见 `.artifacts/control-root-anchor/FinalDependency/ActualAuditCurrent.json`。

## 图集目录与作者来源

邮件的 V2 图集使用各自独占目录；跨页面使用的货币图位于 Common ItemIcon，原 GUID、SourceKey 与 `art_` 稳定绑定不变。`ArenaUiBuilder` 生成邮件 Artwork 时从 `Res/MailSource.json` 读取稳定 `id` 和当前物理 `path`，覆盖 Rewards 子目录及 Common 共享货币，不再只枚举 Textures 顶层。帧表仍由原动效采样入口管理，不作为 Artwork 图标。来源清单由 `Tools/Mail/ImportMailAssets.py` 维护。
