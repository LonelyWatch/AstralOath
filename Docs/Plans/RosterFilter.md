# 录像英雄筛选共用方案

2026-12-02，本项为实施前方案与真实回归入口，尚未生成或验收新UI。参考为 `.artifacts/entry-filter-review/Reference.md`，本代理已实际打开原尺寸 `Native/Key072_700.jpg` 与 `Key076_600.jpg`。原片App1.0.1023/R23，未发现可见倍速指示，不能推定剪辑前未经变速；元数据不是已确认发布日期。

主页英雄主筛选、模拟战、竞技场编队继续嵌套同一HeroRosterFilter，保留GUID `35a816b11720e7641839f3379fefda41` 与稳定地址 `arena/hero-roster-filter`。不扩大为整组素材迁移。Home只调用Common的RosterFilterControls；Common不依赖Home/Arena类型或业务资源地址。主页搜索仍使用现有共用搜索小板。

主面板保留录像的套装、强化/弱化/一般效果三组、属性、职业、级别6至2、四个复选项、缩小画面和右七项排序。能力值由独立小列表展开。Home真实支持星级、等级、名称、获得及OwnedHeroPower排序；可从BaseStats和装备算出的能力值同样支持。没有DTO数据的亲密度、刻印排序、只看锁定、隐藏亲密度15、相同组合保持位置但明确禁用。不能给无数据控件绑定假筛选。

Shared的EquipmentPiece目前只接受speed与critical，ActiveSets分别按4件/2件计算；这两项按当前英雄真实已穿装备筛选。原片/源CSB可确认的其余套装列出但禁用，不扩展共享战斗规则或伪造装备数据。套装与效果重置分开。HideMax按每个Home英雄的当前星级上限过滤（3星30、6星60）；Common Matches增加可选上限，省略仍按60，保持既有Arena语义。所有异步面板与监听随独立BindingScope打开、关闭、取消和释放，点面板内部不关闭，点外部才关闭。

回归先执行保存预制的GUID/形状合同，以及通过真实控件触发的满级、选择/排序、禁用和生命周期行为。测试不复制生产筛选算法。协调者集中跑红后才实施产品，统一生成后测绿；最后以实际截图与新包身份验收，现有R59结果不可替代。本代理不启动Unity、服务、DB或Git。

## 来源核对与首轮实际结果

已另行查看99.872套装和88.700能力排序原尺寸帧；只读解析4个CSB见 `.artifacts/entry-filter-review/FilterSources.json`。`sorting_filter_equip_set.csb` SHA `053f11729a4d59fc99a312735ad3635e00b3774006cefcfea7adfa7315f79b57`，20个原套装图标被逐项核实；该CSB后段文本是复用模板占位，不能拿多处“Scar Set”当原作名称。中文取已解码text.zhs的 `set_*_nm`，新增回击/逆袭也有真实key。录像99.872的“憎恨套装”与当前源 `set_revenge_nm` 的“复仇套装”存在版本文字差异，本轮采用可追溯的源文字，不声称逐字同一版本。解码文本与新增文案清单见 `FilterTextSource.json`、`LocaleAdditions.json`。

协调者实际首轮：`SharedUiRed.xml`5总2过3失败（Home未共用、缺sort_bond、缺showAbility）；`FilterRed.xml`3总1过2失败（缺实例cap入口、缺onlyLocked），板内点击已有通过；`HomeFilterRed.xml`1总0过1失败（主英雄入口未消费共用预制）。共9项均已实际执行，3过6失败，不把尚未跑的补充断言称真红。之后追加20套图标/禁用形状用例，以及能力/效果/套装子窗真实打开阶段，待协调者再跑。

## 本轮实施与验收边界

`ArenaUiBuilder.DraftFilters.cs`负责共享源；拆出的 `ArenaUiBuilder.RosterFilter.cs`负责20套选项和既有战斗状态原图复用。主页 `HeroRosterControls`不再拼另一份简化筛选；`HeroInventoryBinder.RosterTools`消费Common控件和真实OwnedHeroStats/穿戴，保留搜索和返回焦点。`ArenaDraftRosterFilter.OrderOwned`改用 `AcceptSets`，避免多选通过旧单选getter回退成不筛选。`GrowthBag.cs`只适配两药同源实例：能力子列表在该实例以内联透明容器显示，保留原坐标和既有两药排序，不修改道具业务。

套装仍只有速度与暴击两项真实可筛。原视频可见一般效果条目补入；源项目未对应的机制显示置灰，不给其绑定假筛选；其余可用效果按实际battle-catalog效果标签筛选。强化/弱化选择使用已有状态原图。Root统一生成入口为 `AstralOath.Editor.ArenaUiBuilder.GenerateRosterFilterViews`，它同时重建Home效果标签，避免只生成界面后保留旧筛选元数据。

`Tools/Arena/ImportFilterSets.py`仅只读20张原PNG，复用现有速度/暴击两图及meta，新增18张PascalCase PNG和新GUID。来源清单 `Assets/Game/Modules/Arena/Res/Textures/Draft/Filters/FilterSetsSource.json`；仅追加18条PathMoves、SourceNames和SourceKeys，未重建持久注册表。实际 `--check` 先因缺SetAttack失败，导入后再次 `--check` 通过20项，见 `SetImportRed.log`/`SetImportGreen.log`。这只证明所列图像和身份，不替代Unity生成/像素/Player验收。

另按授权将 `home.growth.imprintSummary`恢复为原 `unit_config_dedication_desc`：“献身技能默认为开放型刻印，通过潜能开发碎片即可解锁自我刻印。”仅恢复说明，不新增解锁业务。UI沿用原GameButton与弹板声效，本代理未试听新录像或验证音轨，不把绑定当听感还原通过。

当前状态：源码和最小素材已改；本代理未启动Unity、未生成预制，集中编译/生成/绿灯、两药相邻回归、10项当前用例、实际多选/滚动截图及新包待协调者执行。实际完成范围及包身份持续由R60交付记录维护。总ChangeLog归Root同批更新。

## 实际Home实例与九宫格复核（2026-12-02）

再查看原Native/Key076_600、Key099_872与PanelAfter/filter-default、filter-sets，确认先前Surface只实例化默认draft预制，不是Home英雄页的已绑定实例：draft.sets仍开着、主panel坐标未用formation嵌套变体，不能拿此图对照Home。新用例HomeFilterUsesSourceFrameAndTransparentDisabledSorts通过HeroInventoryBinder.OpenAsync(true)打开实际HeroInventory、真实ArenaLabels返回的LocaleService，并核共享源GUID35a816b11720e7641839f3379fefda41，保留原Alpha/Beta文化稳定用例不改。截图四态独立命名home-filter-default/ability/sets/effects，输出环境变量ASTRAL_HOME_FILTER_CAPTURE_DIR；红图与绿图用不同目录，原standalone证据不覆盖。

灰条另有产品根因：Common RosterFilterControls为不支持sort的全部Image设不透明muted，连Color.clear点击面也改成opaque；实际Home的bond/imprint同样受影响。这与draft变体错误分别处理，修复将保留每张Image原alpha与enabled，仅调整RGB，不扩散改变其它透明控件。

套装框只读原CSB二进制：sorting_filter_equip_set及renewal的Node/n_set_box/bg是ImageView，capInsets=(44,44,24,24)、scale9Enabled=1，PNG116×116，所以Unity L/B/R/T=(44,48,48,44)。这与Record框的54不同，不直接套用Record资源。FilterFrameSource.json记录原字节偏移/原SHA；字段按[官方Cocos ImageViewOptions](https://raw.githubusercontent.com/cocos2d/cocos2d-x/v3/cocos/editor-support/cocostudio/CSParseBinary_generated.h)核实（cap字段2、scale9Size字段3、enabled字段4）。现全局Common BoxBlackWhite.meta的40边界把圆角白线拖入拉伸区，导致右下白色锯齿；只为套装实例建局部Sprite wrapper，不改全局meta或GUID。新测试将核真实Home状态、透明禁用点击面及44/48切片；此段记录调查，产品暂未改，等待协调者实际运行红测。

### 实际Home红与修订收口

Root实际执行HomeVariantActualRed：先完成真实Home四态截图，再聚合10条失败（cap/ppu、bond/imprint透明面、All底、五个白星）。此前NUnit不支持Assert.Multiple与runtimeClone不保Prefab编辑器链接的两次夹具错误分别修正，未当作产品失败；GUID改查保存HeroInventory的依赖闭包。原Alpha/Beta跨平台文化断言完全保留。

已修：禁用色只改原Image RGB，alpha/enable不变；All用原_btn_small_white的31/70/26全行选中底和cm_checkbg、icon_menu_all；选set后移除All底，回All恢复。套装新RosterSetFrame复用原Common texture并以44/48局部边界保GUID更新，PPU2/3。116px原图32px外影另以48设计单位outset呈现，内部布局仍对齐可见白框，避免把透明外影误当正文边距。没有全局修改BoxBlackWhite.meta。

行距对原图做了实查：Key099_872同一y处两列checkbox左缘约1238/1738（去144黑边后1094/1594），每行约89px；原Home红的固定360×60网格步距约75px且列宽偏窄。改为Vertical+Horizontal布局的两列弹性等分，每行72设计单位、间隔8，1200高时约89px；原CSB按钮48高乘1.5设计比例得到72。套装checkbox改用原cm_checkbg并保持34:35比例，图标按原比例不切裁。All补白方All符号；套装文字随原约31px大小调整。Home的formation主panel从x.175修至.185（原白框x约455/2464），两药其后已有各自显式位置覆盖，不受该偏移影响。

白星另做来源区分：旧sorting_filter_unit CSB仍是金cm_icon_star，不冒称它等于视频白星。仅定向原字节导入profile/shape/custom_shape_star_s.png到FilterWhiteStar，来源SHA/用途见FilterStarSource.json；这是同源原白星复用，未证实视频就引用此profile图。ImportFilterStar --check先缺图红，再原字节导入/check绿。按钮仅Image，不用字符★，角色金/觉醒星保持；以原片白星连通域16×18、数字16×27的实测收小图标区域，选择白底时改用深色图标。UI新生成、Home四态截图和视觉/相邻回归仍由Root进行；源码完成和图片字节check不能写成画面相符。

### 能力与效果子板继续实查

已重新逐张打开Native/Key088_700、Key101_928、Key102_956、Key104_800、Key108_900。能力是独立黑框九行，当前战斗力白底；一般效果是两列复选、蓝/红效果是四列“复选框+原图”，没有额外标题或All格；108.900可见选中项31/70/26绿底与绿色勾，原蓝色图标保持。现实现的8列裸图、额外标题/All和白色选中底不符，不能由首轮10项通过来判整体相符。

只读解析原sorting_filter_stat_list、sorting_filter_unit_add、add_item、special_item，记录FilterExtraSource.json/FilterExtraCaps.json。两板原黑框同为116px图、cap XYWH(44,44,24,24)，不能继续用全局40。能力原按钮48高、字体24×0.9；普通图标项根101×56、一般项根200×55，对应本项目1.5设计比例为151.5×84和300×82.5；1200高时一般行距约91.7px，与录像约92px一致。CSB旧模板add仍留有标题，而当前录像无标题，按已见实机状态移除显示，不以旧模板覆盖新录像。

追加同一真实Home测试的cap、字高、列数/行距、无额外标题/All、原checkbox与绿底断言，先拍四态再聚合失败；待Root实际红后才改产品。两药inlineAbility不能因黑框outset容器引入32px额外内容缩进，将保留各实例原布局覆盖；选禁/编队复用形状改动须与两药相邻回归一起核验。

Root已实际跑`HomeExtraAndFractionalRed/PlayMode.xml`：能力4条、effects多条聚合失败；旧10项无失败，另一个非本模块的fractional shader红不归此UI结论。已据此修能力/效果局部cap及原图不对称外影（中线白线L32/33、R78/79、T31/32、B77/78；外边距L32/R36/T31/B37），套装底边不再按对称32推算。能力frame作为独立子图，inline两药只隐藏frame，按钮父层和实例Fit覆盖不变。效果窗去额外标题/可见All，普通四列和一般两列使用原cell根尺寸；每项为原cm_checkbg、绿色勾、31/70/26全项cursor及原图/文本。Common只据effect组绘制这两个选中图，不引用业务或改变筛选算法。测试新增蓝、红状态截图，以及选择/反选同时切换勾和底的检查；新生成与绿图仍待Root。

本轮实看`HomeVariantRound1`四图确认：套装列距/行距已接近源，灰条已消失；但能力/效果的旧40切片仍出现白锯齿，能力首行与末行越框，一般效果8/44布局太密，均未验成相符。该目录与新修后六态分开，保留修改前证据。字符、数据与角色差异按真实持有账号解释，不能据此豁免几何/资源/亮暗差异。

同轮主板微调：录像076的“级别”替代不符真实持有星级语义的“初始星级”；104.800的四个一般效果文字替代旧短名（强化效果解除、弱化效果解除、速攻值提升/降低）。这些是已见录像文字覆盖，FilterTextSource中的较早源文本证据不重写。套装未选时显示原icon_menu_all精灵及“点击筛选”，不把All写进普通文本；选中实际套装时隐藏该精灵。新增setBadge绑定随共享预制生成，HeroRosterFilter.Validate强制检查，避免新Binder配旧预制静默错图。

### 完整条目、顺序与原始图来源闭包

使用现Tools/Help/ImportHelp.py严格CDBM读取器（derive_key/read_table；不修改外部来源）解出原db/skill_effectfilter、skill_effectexplain、filter_main、filter_sort。FilterOrderSource.json保存原表和SHA，FilterListCandidate.json为未写产品的候选：明确按原sort整数排序，28强化、27弱化、27一般共82条，55张实际格子用图共54,303字节；不是按DB物理顺序或英文枚举名排序。82项中文从现已解码text.zhs.json按原effect_description/name精确key读取，均已核有中文、无内部key直接显示，82组内key唯一。

只按现已实现条目排序会让未实装格子消失、位置跳动；原55槽须保留，未知机制以native_前缀稳定key禁用，不新增任何战斗机制。世界HUD的SticAttUp已实际比较原PNG hash不同，来源清单也明确世界gamma transfer，因此筛选将定向导入原始UI PNG，不改世界图的任何字节或meta；不以世界图冒充原始UI资源。既有“治疗”等项目筛选若不在原82条里，保留在源条目之后的项目扩展，不能为保持旧测试把它暗藏或假称原版条目；正文与报告须区分这部分。

协调者将先运行独立SourceEffectChoicesKeepNativeOrderAndDisabledGaps真红，再准许数据/产品实施；该用例不妨碍两块布局的独立绿测。后续验证必须覆盖全部55原PNG SHA、82个中文/顺序/分组、禁用占位及真实Home三类效果窗截图，不只核当前第一屏或少数字段。

该独立用例已实际缺数据失败：FilterSourceOrderRed/PlayMode.xml，1/1失败；产品据此改为读取FilterChoices.json并按显式group/order生成，原82全部保槽。ImportFilterList.py严格重解原两表、逐key读中文并验证55 PNG/meta原字节，先check缺数据失败(FilterListImportRed)，实施后check通过(FilterListImportGreen)。55张共54,303字节，没有导入整个buff目录，也不编辑世界图。未知源机制是native_稳定key、禁用原图使用既有DraftPortrait直alpha/裁切/去色shader的专用FilterDisabled材质，原中文保留。既有源82之外的已实现项目选项仍在各组原槽之后，未声称它们来自此表。

命名闭包另实际发现33个稳定过滤key没有反向节点映射（也包含较早已存在的effect_counter等）。只向持久NameMap.Nodes追加33条；通过原Tools/Naming/MoveNames.mjs的buildNodeLabels完整保全旧源覆盖再派生Core/Resources/NodeLabels，未手改派生结果。FilterNodeProof.json列全33条、原3579→3612、零删除/重名和meta SHA；生成命令`node Tools/Arena/FilterNodeMap.mjs`，只读复验`node Tools/Arena/FilterNodeMap.mjs --check`，结果FilterNodesGreen。节点Pascal显示名与原稳定key分离，未知条目不会因格式化失去业务身份。新图/文件名均Pascal≤20，既有meta未重建。

最终顺序：`python -I Tools/Arena/ImportFilterList.py --check`、`node Tools/Arena/FilterNodeMap.mjs --check`，随后Unity `AstralOath.Editor.ArenaUiBuilder.GenerateRosterFilterViews`。Root再跑SourceEffectChoicesKeepNativeOrderAndDisabledGaps、HomeFilterUsesSourceFrameAndTransparentDisabledSorts（六态）、原Alpha/Beta行为与两药/编队/选禁相邻验证，并打开真实生成后的图片核验。当前纯字节/数据/命名检查实际通过，不替代这些Unity和最终签名Player结果。

### 最终六态人眼复核发现的状态与标题问题

协调者FinalFilterRun记录8通过、1跳过（两药专用参考环境缺失）；本代理随后独立打开FinalHomeFilter六张及Native076/088/099/101/102/104。截图是本项目拉斯和三名测试持有英雄，不是原片同一账号；禁用功能、等级、装备与文字版本差异不能抹掉。套装原帽边、绿色All、行距和82原序已可见；未据此把整页宣称完全相符。

发现能力窗仍保留主筛选，并让底层“缩小画面”穿过其底部。重新解码原片78–90秒、每0.25秒抽样，FilterMotion/MotionContact.jpg已实际查看：约84.75秒点击能力项后，主筛选消失，仅保留黑色能力窗，88.724帧确认同态。接触图的时间是请求抽样时刻，不假称逐帧精确PTS。新Home用例增加主背景/Compact隐藏、相同位置的真实Raycast归能力窗、选择后整个overlay关闭、重新开窗后套装按钮仍有效；两药inline能力不是此模式。此段为新红测准备，尚待协调者运行及产品修复，不以旧8通过覆盖新发现。

标题底条也有可量化错误。只读原filter_group_item、filter_list_main_select_item、filter_multi_list_item等CSB，FilterHeadings.json保存源SHA与节点：filter_img_deco原高17、Image opacity25；组/套装标题中心比底条高6原像素，技能效果组高8，RGB均180/180/180。项目1.5设计比例对应底条25.5、高差9/12。当前比例高度和Midline矩形使文字反在条下方；普通Linear混合又把弱白条显著抬亮。FilterHeadingMeasure.json中，空条区域原片RGB中位数29/44/52、相邻底18/34/47；当前58/64/72、底20/35/48。原PNG中被拉伸的不透明度约85/255，还须与节点25/255相乘，不能看中央透明像素或直接换纯色。拟保原纹理、边框及节点alpha，按原中心关系排放，并复用既有SourceOverlay处理Gamma创作的弱覆盖；不新绘替代或全局改材质。对应几何、颜色和实际材质断言加入同一Home失败用例，产品尚未修改。

三种效果窗的原片101/102/104还显示：打开某组时，其主行保持白底、黑字、黑色All徽章配白字；套装窗099主行仍黑，不能对所有弹窗触发按钮套同一选中皮肤。当前六态三个主效果行均黑，属于可见选中状态缺失，已同轮增加打开/切换组和套装边界断言，等实际红后修复。55原图确系当前D7数据引用，但弱化页部分毒/伤口图形与录像不同；继续保留可追溯原图并标明版本边界，不擅自绘制或凭外形猜换机制图标。

上述真实Home用例已执行为AbilityStateRed：1例聚合33条失败，先保存六态再断言，旧原序/切片等断言不失败。产品据此修复：Common只隐藏能力祖先路径之外的主分支并关闭其透明拦截Graphic，保留外侧关闭和原锚点；非inline选择属性关闭整个overlay，下次开窗先恢复既有active/Graphic。plain Listen事件仍属于开窗scope，不改变GameButton基础OnDisable合同。三种效果行通过保存的原黑/白精灵和新增名称/徽章BindingMap引用显示开启状态；切组、关闭、套装、能力均恢复，套装不染白。生成器弱条使用原图、25节点alpha及SourceOverlay，固定高25.5；标题固定源尺寸和上方9/12设计像素、neutral180，不按比例拉高字框。待协调者统一生成并运行实际绿测/截图；本段源码完成不等于修后视觉通过。

图标独立核验见FilterIconAudit.md/json：55 PNG源/目标/回执/meta逐字节一致，55条filter→explain→PNG引用正确；当前D7的debuff_12→effect210→stic_dot确为中毒骷髅，debuff_14→225→stic_blood确为出血血滴。原片无tooltip，不能把胶布轮廓直接称为已确认“伤口”；关联keep/aura没有显式同机制旧轮廓，另bloodaura是不同buff不能挪用。原包精确版本及尚未展开的旧资源未知，颜色差也未隔离，不能把原因断言为版本或色彩空间之一，更不能盖原片完全相符。
GenerateFilterFinal8实际编译失败于WornBagFilters仍调用旧五参PaintFilterHeadingShade。首次修订只搜了英雄分部，漏了同一生成器的装备分部调用；现已全Editor检索，恢复原五参函数的既有比例/alpha/材质语义，英雄五标题单用新PaintRosterHeading固定源几何与SourceOverlay。WornBagFilters源码未改、调用仍原样，HomeFixReady将其作为已审依赖纳入指纹。此处只修编译兼容，不用英雄条样式静默覆盖未重新查参考的装备筛选。编译和生成仍待协调者重跑，不把前次失败作绿。

Run2已保留在FinalFilterRun2，7项中4过3失败。五个标题断言错误地把pivot为顶部的局部坐标零点当作矩形中心；修为减去rect.center.y，仍严格比较9/12设计像素。另两项沿用旧脚本，在能力选择已关闭整窗后点击已解绑按钮；改为实际toolbar重开并断言关闭/重开，保留原Alpha/Beta、数量、排序和监听释放检查。Root随后实际执行FinalFilterRun3为7/7，不能把Run2失败删除或拿测试修订代替产品修复。FinalHomeFilter2六图已逐张实际看：能力窗已不露主板和compact；三效果开启行白底黑字、套装保持黑底；原图弱条patch中位数29/44/52，旧候选58/64/72，修后25/38/50（相邻底分别18/34/47和20/35/48）。不同背景、角色、账号数据仍有实际差别，不称同账号或像素一致。

六态再次独审发现正文与CP遗漏，追加FilterInkRed：2026-12-02 12:39:12Z实际1例失败、聚合9个差异，截图先保存后断言。原filter_list_main_select_item与filter_multi_list_item主按钮label均为白色alpha127，选中黑色alpha255；原字体为常规，未核实为Bold的问题不按主观加粗处理。修复仅把套装和三效果主行的闲置字恢复127/255，显式常规字形，开启行保留黑255；未实现项仍按用户要求灰显。

CP依据为sorting_filter_stat_list.csb（SHA d4161946e3e049145ad335cbc050122cfe39945a6b065e72588fdf42a7f0cb84）Node/n_stat_box/btn_sort1/icon引用40×40的cm_icon_etcbattle.png，区别于旧28×28的cm_icon_etcbp.png。最小导入一张原PNG为FilterCombat，ImportFilterList.py同时校验其独立FilterCombatSrc来源回执，不改55效果原图及其白名单/顺序。主能力行和真实Home toolbar使用该原图；Home向既有Common可选toolbarPower参数透传，不以“战斗力”文字替代图标。filter_sorting.csb（SHA 1d20e6ab02daeea24ef2f15fa607227845b5a755c9b931eeb39779aff11ffb18）icon_cp原40×40、scale.65，项目设计边长39；Common在实际文字尾部排放并限制在按钮内，非power关闭图标并恢复原对齐。此增量为热更代码/预制生成，不新增AOT合同；源码及导入check通过，新的Unity图验仍待Root执行。
同一原合同也适用于右列普通排序：filter_list_select_item.csb（SHA 0a118ea6cd35767426499e788451a3ea72945f43f93cc3440423e5f907e44f0d）Layer/btn/label为白127，btn_done/label黑255。普通stars/level/name/acquired与未选中能力主行复用127，独立能力九行依其另一个源CSB保留白255，禁用项保留授权灰色，不把所有弹窗正文无差别减半。源录像右下缩小画面是带×胶囊，当前仍是复选框，这是另一个已知可见残差，不能盖整体完全相符。

最后compact闭包先遇Gen10编译失败：测试引用了业务View的internal属性，改从既有page BindingMap读取rosterExpandedHint，不改访问级别，也不把编译失败记为行为红。Root再生成Ink/CP后，CompactRed在2026-12-02 13:13:34Z实际1例失败且只剩4个compact断言，新增Ink/CP及原33项均未失败。该XML/log已独立保留，未覆盖FilterInkRed和FinalFilterRun3。

原filter_toggle_item.csb SHA c8fa1d8436c865a38a7ae36e6025b616cb31c6d08e21544639ecf25345aff453给出266×62整体、灰色136/136/136/127关闭底与×、绿色107/193/27/255开启底与圆勾。只读来源FilterInkSource.json保留19节点，三张PNG已实际查看并按原字节最小导入FilterToggle/FilterToggleOff/FilterToggleOn，FilterToggleSrc记录各SHA和源布局；未改原包或55效果图。共享筛选中胶囊右下对齐，整体399×93设计单位，源各图尺寸/锚点/位置按1.5转换，标题字体24×.75×1.5、RGB166/204/210及原弱底条保留。仅替换显示组件，Common继续原compact点击、Home实际缩小与重开持久状态，scope和两药边界不变；新增compactOff/compactOn绑定由View检查。源已配置on态，但原片on态完整过程未在当前参考卡确认，不能把源CSB配置与实测本项目on图写成原视频全过程相符。此处为本轮筛选最后产品范围，尚待Root生成、7项回归与七图逐张实看，未做Native或新签名包验收。
局部Source helper对有原border的标题弱条使用Sliced及2/3 pixels-per-unit保1.5设计边宽，三张无border的胶囊原PNG仍Simple；没有对30px弱条整图横向拉伸。该同轮源码自检与图形断言一并记录，不改全局meta或装备旧helper。

FinalUiRun在2026-12-02 13:36:12Z实际10/10，FinalHomeFilter4的default/ability/sets/effects/enhance/weaken/compact七张2464×1200实拍均已逐张打开。能力不露主板、主效果白选中与套装黑触发、半透明普通字、原灰叉/绿勾胶囊及真实缩小状态均可见；不是原片同账号，原片人物/装备/数量与三名显示夹具不同，55效果原图仍保留已记录的版本轮廓/颜色边界。后续实际查看发现toolbar的冒号被挤没、主能力行CP与正文相隔过大，见FinalToolbar裁片与FinalHomeFilter4，并没有因10/10便盖整体相符。

FilterCaptionRed在14:10:29Z实际1项聚合2条冒号/实际glyph间距失败，其余已实现断言均不失败；XML/log独立保存。仅改Common runtime：power显示能力值加ASCII冒号，去掉主行尾部空格；使用新字符串GetPreferredValues、rect左边与margin确定图标位置，避免在刚开窗/原inactive时读取旧textBounds。原图尺寸、透明度、资源、生成器与其它状态不变，无需重生成预制。这项待Root最终Filter1及新图片确认，未把旧10/10移用于新改动。

14:21:30Z的FinalUiCorrection为2例1过1失败：其它成长实际mesh通过，筛选只剩toolbar间距，主能力行已通过。已实际看FilterCaptionAfter与CaptionToolbarAfter：冒号可见但仍紧，不能凭“已有冒号”便关闭缺陷。随后FilterCaptionDiagnostic在14:30:40Z保留精确数据：text能力值:、rect宽100.36、高54.78、preferred78.67、colonVisible=true、xAdvance28.48853、glyphRight27.27648、icon39×39，gap=-12.49225。窄toolbar父框的Mathf.Min钳制把整个带透明边的CP quad左移，确实覆盖glyph间隔，不能用换字色或反复猜字号解决。最终局部修删除此钳制，按源caption-following图形在实际文字末尾+6排放，保留透明图的outset且父button不做Mask；不改button尺寸、预制、资源或颜色。这里明确替代早期“限制图标在按钮内”的实现，不把它当最终合同。最终Filter1及新图仍待Root确认。

最终FinalFilterCaption在14:52:02Z实际1/1通过，运行时源码为72500b6532c9930cb7203ecd2a3a95d1ca1d41b40af7445c0b8537808db6500b。FilterCaptionFinal七张最新图再次全部逐张实际打开，另看ToolbarCaptionFinal放大裁片：冒号完整，CP与文字分开，图标可见像素仍在外框内、没有碰到右侧容量；主行紧随文字，未再见旧大空白。胶囊两态、真实缩小、弱条、三效果白选中及套装黑触发保持正确。该源码范围最终冻结，不因无新图片的推断追加实现。

本轮结论限于真实Editor生成预制/显示数据夹具和已执行交互：原全局10/10覆盖成长/邮件/Help及7个筛选用例，最后两处CP runtime调整由该Home完整用例再验证。源文字、原图、选项顺序和禁用占位均有独立证据；不同账号/人物/数量与55图的已知版本轮廓/颜色边界继续保留。原片on态全过程、正常原生登录/声画、最终签名Hot60及Native历史资源加载不由这些图片或绿灯替代，仍按协调者另行回执交付。
