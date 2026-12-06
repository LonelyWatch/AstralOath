# UI 锚点与交互的历史核验

本文件保留 2026-12-03 开始的锚点与界面调查，基线为 `f116904425e0a62db0028549c5def0317b193ee2`。页面、测试与构建状态以各段日期和对应回执为准。当前状态见 [项目状态](../ProjectStatus.md)。

## 全项目锚点

用户 Inspector 截图要求固定内容以中心锚点为主，侧边栏按归属贴边，修改前后画面一致。扫描已定位 TopBarToken.prefab 的 Plus 节点（RectTransform fileID 1538012105226280595），Min=(0.48,0.33)、Max=(1.17,1.02)，位置和尺寸均为零。ArenaUiBuilder.Area/Place 把 x/y/w/h 换算为锚点，是主要生成来源；直接全局替换会破坏背景、分栏及父尺寸未建立时的布局，须分类处理。

AGENTS.md 与 ProjectStandards.md 已写入固定中心、边缘归属、标准拉伸和例外规则。扫描范围为自有 Assets/Game 预制、场景、嵌套 override 与生成器/运行时代码，第三方、缓存和外部只读来源不改。证据在 `.artifacts/anchor-review/`。每批按真实父尺寸、布局驱动、嵌套覆盖和运行时重写核验，不对离屏零尺寸节点批量反算。首轮9130候选，经Token69、角色卡68、Filter固定网格1728的实际采用后，PostFilter/Receipt.json重扫剩7265，扫描期间资产未变化；未完成全项目整理。

锚点首轮封版扫描为77资产、6622本地Rect、15942展开节点，9130非标准候选，其中876实质越界；2746条Min/Max覆盖与位置覆盖分开计数，11条旧target覆盖待核。首批TopBarToken已同步生成器并保留原GUID：Plus中心锚、尺寸41.7312方形、位置(19.656,10.584)参考单位，基准为实际布局后的60.48方形Icon。先在旧预制取得Edit/Play有效RED和Before，再生成并复测：Green/EditMode.xml 1/1、Green/PlayMode.xml 1/1、0跳过。1920×1080、2464×1200、3440×1440、1280×1024四比例四角通过≤0.5px校验，RGB均差均0；已实际打开前后PNG确认可见加号。夹具显式模拟Canvas缩放，不等同69处引用的Home/Summon实页或Player，后者仍待核。

第二批角色卡发现展开网格改变根尺寸，Common的FitPortrait/PlaceLeft/Mark也会运行时重写比例锚；不能只改生成器或一律冻结361×112。原64.509帧的361×112源图含透明边，按可见牌面当完整矩形会算错间距。量测、七批计划及剩余节点在anchor-review/BatchProposal.md与Plan.json，尚未完成全项目转换。

## Editor 竞技场崩溃与输入所有权

旧日志和 crash.dmp 在 `.artifacts/temp/Unity/Editor/Crashes/Crash_2026-12-02_175251679/`；脱敏日志在 `.artifacts/arena-editor-crash/PriorEditor.log`。崩前大量 D3D11 纹理创建报 8007000e，随后资源视图报 80070057，另有两个 EventSystem 同时激活警告。尚无证据证明后者是崩溃唯一原因。预加载在 sceneLoaded 才隐藏根节点，晚于 EventSystem.OnEnable；战斗场景还序列化全角色演出强引用。正在分别核验输入所有权与内存峰值，不能通过压低质量或删演出宣称修复。

新增测试误用跨程序集不可见的 ArenaTower.Button 已改为公开 Root 的 BindingMap 查找，随后隔离 Unity 实际编译通过。帮助生成首轮因 LicenseClient IPC 等待 60 秒后 exit199 未执行成功，日志为 `.artifacts/entry-filter-review/HelpPanelFix/Green/Generate.log`；这是环境失败，不是生成或图验通过。

## 新增行为与画面清单

后续实际核验：正常本机许可上下文帮助生成成功，HelpPanelTests10/10、HelpLifetimeTests2/2；标题EntryPromptTests4/4、EntryFlowTests4/4；编队SquadUniqueTests4/4、ArenaTowerPageTests5/5。CombinedUi/PlayMode.xml共26项20过6败，其余为按钮与输入有效RED，不能写联合全绿。输入源修后BattleInputTests1/1验证合成两场景交接，真实资源入场待验。

按场次加载的测试历史须分开：首轮因Unity NUnit不含ThrowsAsync/CatchAsync编译失败；随后8个async Task测试又被该Unity NUnit判为NotRunnable，原RosterRed并非14项有效RED。改为UnityTest协程等待原异步断言后，在隔离镜像临时还原旧Host/Launch合同，CoroutineRed/EditMode.xml实际9/9失败、0跳过，finally将四候选文件按SHA完整恢复。现候选RosterGreen/EditMode.xml中的RosterTests9、RosterDeps5和ActorSourceCache7全部通过；实际场景8演员/HUD与隐藏预载取消测试也通过。轻索引、70个独立英雄包已严格采用，保留用户场景布局和GUID；纯来源重建、代表技能画面、重复进出内存和普通Editor/Native竞技场全链仍待验。

- 同队按配置 HeroId 去重；服务端专库最终实际22/22、0跳过，客户端Squad4/4、Tower页面5/5。非法预设保留，修复前禁止开战；历史回放不改。普通Editor与Native实际入口待验，见 `.artifacts/squad-unique-review/Report.md`。
- 标题提示：实际字形审计确认六字均由EpicSeven主字体提供，无Thin fallback；错误来自Bold、蓝Underlay和缺少独立椭圆。已使用只读原图对应椭圆并采用独立描边材质，EntryPrompt4/4、EntryFlow4/4。连续新实拍与普通登录链待验。1.9秒周期为录像拟合，不是已知源字段；原片城堡主题完整资产尚缺，当前Halloween背景不称相同。
- 帮助面板：原daum.ttf与项目EpicSeven.ttf字节一致。A方案即使行为绿，实图仍偏肥，已自行否决并实拍A–F候选。最终F白字FaceDilate0、OutlineWidth0.14，暗字保留独立灰芯；Help10/10、Lifetime2/2、独立最终产品实拍1/1，12个区域与已选F候选逐像素一致，8个同词字符均核对主字体/GUID。两页最终PNG已实际查看；原片同词仍有1–3像素栅格化残差、翻译和背景差异，不称原版逐像素一致。见HelpPanelFix/InkProbe/Frames/FinalF/FinalPixels.json。
- 通用按钮自身业务禁用含底板、图标、文字一起变暗，保留alpha；父CanvasGroup临时禁用输入不压暗。实际Edit9/9、Play11/11，包括延后TMP子网格与生命周期，真实业务页面和Player仍待验。
- 英雄网格卡及运行时重写已修：四列整组按容器缩放，固定卡361×112、比例1.34，2464页可见牌面约481.69×131.91，间距497.728/157.614；焦点牌49图形、四比例角点最大差0.000244px、PNG相同。尾行回滚/遮挡实际3/3通过。Root已查看修后网格图，但该图为同模型零属性夹具，不能当玩家数据或完整页面验收；窄屏实页仍待验。
- 神器经验上限实际客户端5/5、服务端6/6及邻近14/14。达到预览上限后禁止再加纯经验，最后不可拆素材允许一次自然溢出，同模板/瓶先开上限后结算。截图和普通玩家入口待验；宽屏装备栏仍在独立按原视频测量。

## 交付边界

最新采用时点：Set80严格采用Main，Edit20/20、SetLife1/1、补正确独立环境的Effects邻居1/1。36对图已逐张核验，六参考RGB0、24外层尺寸差0，其它比例保留预期内件伸缩修正差异；PostSet对Main77资产实际重读，6971→6491、480移除/0新增、节点身份无改。旧6971画廊保留为阶段快照，最新逐项差异在`anchor-review/PostSet/ActualDelta.json`。下文各数字对应各自当时基线，不预扣未采用项。

资源等待新增两条实际RED均失败后，最小修复只触发提供者清理，再由WaitForCleanupAsync按调用方deadline/父生命周期等待。GateReview/Green联合12/12、0跳过，独立复审未发现新增P1/P2；真实SDK原生卸载故障未注入，普通Main、Native和新包仍待验。缩略图V3真实三宽共六整图/九图标可见通过；早选已成功，但旧Popup仍active且alpha1，原V2图被兄弟弹板覆盖的时机问题得到实际状态证据，未把它当产品RED。11条target修复单独待采用，之后重新建立Stat基线。

运行时代码审查另发现EntryScreen提示/椭圆仍以(.5,125/720)表达竖向位置；虽已取得自然动画实拍，仍须改为有明确设计偏移的标准底部/中心锚点并做四比例前后核验。该项不在77份保存预制的6491统计内，尚未改，不能因静态资源扫描完成而遗漏动态生成控件。

2026-12-03续验：HeroAvatar与宽屏装备右列采用后重新读取Main77资产，非标准6971，另列标准全拉伸且sizeDelta非零118个语义候选。Avatar实际减少176、Gear4；没有预扣Set/Stat或其它待办。`anchor-review/report.html`现含17状态、68组真实前后图并已实际打开检查，不等于全项目还原通过。历史身份口径修正：Help曾更换21个Rect具体ID，本批Avatar/Gear新增20个有效节点、415条原路径调整，GUID保留与具体ID保留分别验收。

Avatar实际Edit15/15、Play5/5，28组After已逐张查看；8436个图形角点/960字形最大差0.0002517/0.0001221px，21对PNG相同、7对有极微GPU舍入差。Gear实际Edit15/15、Play1/1，8对帧与7组保留控件区域核对；原比例和窄比例四帧RGB零差，宽比例右列按原图改到按底栏居中。1280旧底部文字重叠尚存，完整实页不作通过。

标题提示连续离屏实拍1/1通过：6.1秒保留147帧、32组分层图和实际播放视频，周期约1.9秒；原片主题/栅格残差仍单列。首次采集同步保存大图干扰自然周期，失败记录保留，改为取帧后再写盘与统计，未放松周期断言。连续视频尚待最终报告播放器复看，不能把静态图查看写为实际连续观看。

属性行迁移前发现主工程SingleSlotEquipment为HEAD原文件，镜像却有196个旧ID被重建；原15张Before来自镜像，不能当Main基线。已保全两份YAML、meta、HEAD和精确diff，主工程未被该镜像覆盖。另发现HeroInventory对SingleSlot三个缩略图Rect有7条陈旧target.fileID，须单独最小修复和缩略图核验后再取得属性行新基线。未把有效行几何测试推广为缩略图视觉通过。

套装Red6已取得24个真实父层状态、36张控件截图和最终几何RED。Red4空图、Red5被宿主未初始化弹层遮挡均保留且不作视觉Before。Red6仅采图时临时隐藏filter外Graphic、拍后复原，真实父级尺寸和实际可用入口回调未变；它是隔离控件核验，不是完整页面验收。Root实际打开Tower3440及Home2464，All占位图块和原有滚动首行裁切另列遗留，不称原版效果相同。

资源收尾实际Cleanup7/7、随后Rollback10/10全绿，四场A/A/B/B在SDK、场景、模型租约释放后只剩共享TMP数字图集127688字节，不将纹理逻辑容量称为VRAM。独立复审又指出新场景主动触发cleanup的等待分支绕过可取消/父关闭终检，正在补两条实际RED并修复；旧10项绿灯不覆盖此新时序。普通Editor全链、Native、发布包和实际技能画面仍待验。

帮助实图自行审查曾追加失败：PanelAfter/help-source-hero.png、help-source-imprint.png和AfterHeroNormalized.png保留为A方案修前证据，不可重新标为最终修后。最终采用F，来源见上节；原DAUM直接字形对照SourceFonts.png仅分析图，不是产品资源。未修改用户已有的两个字体资产或全局字体设置。

场景绑定异常的资源所有权另取得StageRed实际2项失败，再修为保留有效scene handle、明确异步失败、显式重试清理；StageGreen/PlayMode.xml3/3、0跳过。该修订防止异常时泄露句柄，不作为GPU内存释放量测结论。

通用按钮随后完成修订，Green/EditMode.xml实际9/9（新增4及邻近5）、Green/PlayMode.xml11/11（新增7及反馈4）、0跳过，包含延后创建的真实TMP子网格、池化、异步忙态和输入门禁；真实页面/Player待验。状态小文件替换续验确认先前实现已完整：StateFreshGreen15/15，完整Tests/Content三轮exit0；持久锁分支按预期约1秒有界失败。证据在 `.artifacts/battle-record-review/StateReplace/`，不将静态或.NET通过外推为Unity/IL2CPP/Native。

已分发仍为 R59/App0.1.28。失败 App0.2.0 种子59和Hot60未分发，大文件已按精确清单退役；下一轮须重建新身份候选，不能称退役目录为完整包。本轮原生、截图报告、签名包与提交/推送未完成。音画改动最终保留原版/修前/修后对应来源；纯锚点修订不新增音频，原有音效任务仍单列实际试听结果。


## Trait35、装备引用与启动提示的追加核验（2026-12-03）

Root实际审图后严格采用Trait35：原35个Rect仅五类布局字段变化，候选56fe071c…、既有GUID/meta保持；26项Edit、7项Play均通过，24个真实owner/48图/840内件有前后测量，4个Home/Tower参考图RGB差0。窄比例固定图形取消旧比例压缩，父层和19槽位尺寸不变；原有白底职业图标低对比未混入本批修改。PostTrait正式重扫得到6281非标准候选、118独立语义待审；相对PostSet恰好移除210、0新增、节点身份集合一致。

11条陈旧装备缩略图引用已target-only采用Main HeroInventory06f9…，没有覆盖来源预制或.meta。主工程来源的16项引用测试在Green2/Red和Green2/EditMode各通过16项；15帧修前后RGB差0。正式PostTrait的unresolved由11变0；这表示序列化目标已解析，不代替所有玩法页面验收。准确采用回执为ThumbnailRefs/Repair/Adoption/Receipt.json。

启动提示两节点改为标准底部中心锚点、187.5设计单位底距。实际11/11，四个全安全区比例全帧/ROI/角点差0；合成Inset为预期上移20.833344px，单列变化。新ActualCapture3自然147帧与原片对照保留；原ActualCapture2不改写。捕获字体与镜像相同、当前Main两字体缓存字节不同，未覆盖用户字体，不能外推普通Main/Native。可打开[启动提示对照](../../.artifacts/entry-anchor-review/EntryReview.html)。

属性行候选暂不采用。Green2虽Edit27/Play1通过，独立300行/15图比对实际发现120行高度差，最大15.4019165设计单位；12图非零。已定位新HLayout向既有VerticalLayoutGroup暴露额外flexibleHeight，另两TMP样式缓存字段变化待核；主工程四预制仍为冻结Before，修订必须新增实际失败回归并重新生成/比较，不能放宽.003几何阈值。所有失败证据保留在stat-row-anchor-review/Green2。


### 属性行Green3实际修复与采用

Green2的40行/宽额外高度不是原作差异，而是新HLayout向上层暴露flexibleHeight=1。新增两条实际RED（300而非36、TMP持久hash变化）后，源给行LayoutElement仅明确flexibleHeight=0，保留原preferred/min高度及内部垂直填满；布局测量后恢复原两文本style hash0。Green3实际Edit29/29、Play1/1，300条最大角点差0.000122小于原.003，15图12张RGB0、其余合计97像素最大RGB3；逐图复核后Root采用Common源00b74487…与HeroInventory b97ef590…，Single/Review完全不变，meta复制0。独立Main严格审计0未知、0别名变号，原身份/Map/样式/17图标保持。

PostStat正式读取16088有效节点、6653保存Rect，6281→6079、202移除/0新增、未解析引用0。新增布局节点使全集不再相同；不声称节点数或所有层级完全不变，旧具体身份由严格审计另证。独立标准stretch语义118及剩余6079继续待审，普通Main完整页面、Native、音频和新包不以离屏画廊替代。见`.artifacts/stat-row-anchor-review/Green3/Adoption.json`、`StatAudit/Adopted/Audit.json`与PostStat/ActualDelta.json。


统计口径补充：PostStat按展开Rect引用由9130降至6079，实际减少3051（33.4173%）；当前6079对应3477个独立originAsset+fileID来源节点，含容器而非独立页面。共享预制多入口会重复计数，未采用Player及新Caption/Sort测试不预扣。逐项计算与输入SHA见`.artifacts/anchor-review/ProgressCount.json`。


### 通用玩家头像内件已采用（PostPlayer）

新Run02按Stat/Refs采用后的12源基线重拍，原30Before与此前逐图RGB/角点/110owner均差0。实际Edit5/Play3全过、30After逐张复核；27对RGB0，其余合计484像素变化，最大通道4/255、最大整图均差0.00011471994，120个样式ROI全0，角点最大.000244140625px，110owner外层几何0。Root采用Player16c85cac、Draftc49aca62、HeroInventory2cb47200、Home302cabc6，0meta复制；原28身份/Mask/图形/扁平BindingMap保持，独立Main严格复核通过。

正式PostPlayer为16158有效节点、6654保存Rect、5795非标准、未解析引用0；从6079恰好移除284，0新增非标准。新增Artwork使有效节点增加70，不把身份全集称为不变；原具体身份由strict另证。累计9130→5795、3335处（36.5279%展开口径），剩余独立来源节点3471。外层63槽位、蓝底未绑头像限制、完整页面/普通Main/Native及声音继续待验；37态主报告新增此批对照，不把离屏网格当原作整页。
