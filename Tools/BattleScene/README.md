# 战斗资源工具

`ImportDungeonWaves.py` 选择性转换录像中实际可见的 `uieff_boss_encounter`、`uieff_warning_mark` 与 `uieff_stageclear`，以及原Boss生命条三张框图，输出独立 `BattleScene/Res/DungeonWaves`。`--source` 接收外部总根；省略时沿 `ASTRAL_SOURCE_ROOT`，`--check` 重新解码并比对源SHA、生成字节和必要导入字段；沿用既有meta，不重新分配其GUID，也不修改只读原包。原蓝色行进箭头复用已有HUD精灵，入口核对其原PNG字节而不再复制。`Source.json` 保留原CFX scale、动画身份、两个CSB来源哈希及录像时间段；跑步时长和CLEAR循环的有界停留是项目表现配置，不宣称已取得原镜头或页面退出公式。骨骼PMA页不作为Sprite导入，关闭直alpha扩边，保留已有PNG／GUID。旧版 `boss_encounter` 的粗字体与 `stageclear` 的星数版都与本片不符，未混入该闭包。

`ImportDungeonAudio.py` 复用当前 `Tools/BattleScene/AudioProbe --record-ui-event` 将六个原事件 `ui_warning_mark/ui_boss_encounter/stageclear_base/ui_encounter_baner/battle/die/stageclear_fail` 渲染为独立PCM。普通 BATTLE 横幅使用 ui_encounter_baner，不借用首领提示声。先构建当前探针，使用必填 `--probe <该次AudioProbe.dll>` 与 `--dotnet <选定SDK>`，不自动选择旧任务目录中的过期二进制。入口先核原events.yml中的GUID和ui1归属，读取只读master/master.strings/ui1，去除既有探针5120启动帧并保留实际音尾；`AudioSource.json` 记录源SHA、探针SHA、帧数及输出SHA。`--clip EntryEncounter` 只追加或重生成指定声音，先要求原bank来源未变化，保留其他声音、meta和历史来源字段，新声音独立记录本次探针SHA。`--check` 实际重渲染并比较PCM与来源，保留资产原来记录的历史探针身份；检查所用fresh探针由本次命令明确。临时WAV留在仓库D盘 `.artifacts`，不向C盘添加资料。该工具生成声音资产，不安装UI1整库或新建游戏中的FMOD服务，单次播放由场景表现作用域持有；人工听感另验。

`ImportOnlineHud.py` 与通用PNG导入入口复用 `Common/Res/Textures/Formation/Controls` 下的原HP条／分段纹理；原GUID、PNG和meta保持，来源仍是原始 `img/game_hud_bar_*`。迁移后的物理路径经NameMap集中解析，导入时核对原图内容，不重复生成第二份HP资源。

被通用筛选同时使用的原状态图按明确资源清单移入Common `Formation/Controls`，原状态清单的kind、文件叶名与Sprite引用不改，`ImportStatusHud.py` 仍从原逻辑HUD路径经NameMap写到唯一物理资源。不得按这次部分图标迁移擅自移走整套战斗专用图。

头像、状态和护盾纹理导入器按 Unity 2022.3 写入 `TextureImporter` 的五个空值字段，仅补齐缺少的冒号后空格。已有 GUID 和其他导入值沿用各入口原有规则。状态工具的 `--check` 同时接受已有的两种空值拼写，继续检查图标采样、压缩和原图哈希。

`ImportGardenStage.py` 按 `Config/BattleScene/GardenStage.json` 生成模拟战花园静态参考背景。先初始化 `Tools/ProjectEnvironment.ps1`，再用项目既有 Python 环境执行；只使用既有 NumPy、Pillow 与 SCT 解码器，不新增 OpenCV 依赖。`--check` 实际重新合成并检查 PNG/GUID，不改文件。读取11个已固定 SHA 的原文件；外部配置来源不写入，已有 meta 不重建。

4096×2048输出中间保留2464×1200核心原像素，PNG SHA256为 `ba3f25effe170ac8d1279c2b05c2fe3b755dcbd129260c77f0455f39d5127fa3`。正式入口已实际重算到同一 SHA；新建 meta 工厂与已采用源身份一致，既有 meta 仅核 GUID 后保留原文。入场/不同宽高比的参考区域由所属战斗表现配置管理，不改其它模式的镜头。

该背景目前为静态参考相位；原引擎镜头公式、前景/idle和CFX的未还原边界见 [表现源说明](../../Config/BattleScene/README.md) 与 [实施计划](../../Docs/Plans/CommerceSpectate.md)。工具通过不代表 Player、完整动画、音效或包已验收。

## V2 图集目录输入

`ImportReplayArt.py` 的图集同步只写原 Replay 目录的 GUID 引用，不再写固定的逐 Sprite 列表；`--check` 同时核对原图、来源记录及这个目录输入。脸、技能、状态与 HUD 一般小图也使用各自独占目录，HUD 一般图在 General。完整骨骼 atlas、字表源和逐帧采样页不按 UI 图集机械迁移。导入器仍通过 NameMap 解析原逻辑路径，文件与 `.meta` 移动必须成对并保留原 GUID。

## 可配置来源与 ASCII 清单

来源清单使用 `Config/SourceOrigins.json` 中的 `SevenEpicRaw` 等逻辑 ID；实际文件由 `Tools/SourceOrigins.py` 以显式参数或 `ASTRAL_SOURCE_ROOT` 总根解析。原始目录身份可逆，源 SHA、目标文件、GUID、稳定 Yoo/FMOD 地址与图像转换规则不变。来源记录转换不等同于重导入媒体。

HUD、反馈、状态、音效、入场及花园工具的 `--source` 总根／raw 目录语义沿用各入口：原先接受总根的入口仍接受总根，原先接受 raw 目录的 Damage、Readiness、Replay、OnlineHud 仍接受 raw 目录；省略时由共享配置解析，保留显式相对参数的工作目录语义。`ImportGardenStage.py` 的 `sourceDirectory` 由来源 ID 指定。

`ImportActionFeedback.py` 按逻辑来源 ID 验证旧源与旧输出哈希，仍只增量转换新依赖；`PreparePreviewArt.py` 在验源 SHA 前把逻辑 ID 解析为只读物理输入，不把 ID 当文件路径。不要改写原始 CFX／STG／Spine 内部的相对引用，也不要将源身份与运行时资源地址混用。

## 原暗精灵祭坛动态场景

`ImportDungeonStage.py` 从 `SourceOrigins` 的 SevenEpicRaw 和显式 `--source`／本机来源环境读取，选择性导入精确 damed：25个原层、11个背景Spine、3个原火星CFX及6子Spine，运行34来源；SCA仅保逻辑身份与SHA，不复制为伪运行场景。源表、原atlas/页/所有attachment与依赖严格核验，atlas别名沿既有resolve_atlas实际解引用；不生成一张合成平图。输出独占 `BattleScene/Res/DungeonStages/Damed`，PMA页不走UI小图Atlas；保留既有meta的完整字节和GUID。`--check` 重新生成并核对，`TestDungeonStage.py` 仅Python验证，不启动Unity/数据库。

配置入口 `Config/Dungeons/Presentation.json` 明确49关到damed的项目映射，地址与资产相对路径只写一次。`cameraOrigin` 按原per_x/per_y归一；当前战斗profile为(0,430)、`projectionScale=1.942`，来自原12:00／12:40不同岩纹的实际配准（1320高原帧约3.55–3.58屏幕像素／源像素），替代先前仅为覆盖脚位而猜的600。14:00结算的3.10是不同视角，不作为战斗默认。`sourceProjections` 集中列出保原负骨骼坐标的fog／前景枝条及远雷电例外，不在作者散落按source判断；内部骨架、alpha、CFX相对布局不变。cameraOffset另用于世界偏移。所有参数是项目实测重建，不是原引擎公式。原25行zoom/per_y/width/scroll及空字段完整保在Layers.json，完整Native画面仍须对照验收。

`DungeonStageAuthor.Build()` 只生成独立DamedStageArt容器、25层世界预制、共图集Sprite子资产与材质；返回stages由协调者按字段接入既有WaveArt，不写场景或其他作者结果。静态层按原width优先、否则区域宽×scale作有限视野平铺；Spine与CFX由所属Runtime按原idle／primitive播放，不依赖CharacterPresentation。Build和Python通过不代表相机、动画、音效或Player视觉已验收。

静态SpriteRenderer使用独立的单色PMA `DamedSprite.shader`，不能套用读取Spine第二染色流的Skeleton shader；两者仍共用同一原atlas页，不复制图片。前景保持原相对次序，映射到Actor55与普通HUD100之间的79–85；背景/地面仍在Actor后。首次Native已真实暴露错误颜色与悬空地面，GPU颜色回归已从失败转为通过，显式相机归一后的完整视觉仍须对照原帧验收，不因生成成功就称还原通过。

`anchorMode=SetupBounds` 为默认固定视觉框锚；明确的 `SourceOrigin` 源profile保留原负骨骼原点，避免把雾机械抬到半身。作者通过Core读取setup mesh，CFX按所有primitive原范围的整体框只归一一次，保留内部相对位置和独立延时。雾profile依据实际idle .9上界校准，不能只看setup框。`viewportFillLayers=[1]` 只让原不透明小渐变填满参考视野，不伸展其它岩壁／骨骼或修改原像素。原运行端的完整anchor/fill实现尚未恢复；地面脚带、GPU小组和生成通过都不能替代完整Native场景验收。

`bg/damed6.png` 另是一张原静态前景雾，不属于上述Spine fog。其源profile明确cameraY700，源199×73及scale3.4不变；实际Sprite bounds回归约束在低地面，避免只校正Layer23而遗漏Layer20仍遮半身。透明度、原像素、其它层的全局投影不受此项影响。

Unity 的SpriteRenderer已将实例颜色转换到渲染色域；本目录Sprite shader不能再次对其GammaToLinear。非白色实际GPU对照官方Sprites/Default验证这一合同，原PMA纹理解码仍独立保留。该修复不等于给战场常驻加黑：原选目标时的场景暗化与非行动单位表现属于交互状态，须独立对照。

`combatBrightness` 是显式0..1的sRGB帧配准校准，当前.5，不是原background表值。作者严格校验后转发到中立StageArt；Sprite shader的`_PresentationBrightness`默认1，只乘RGB不改alpha。Runtime唯一负责阶段切换和Linear转换：原入场／跨波跑亮，Encounter／战斗至CLEAR暗，战后按钮亮。不加黑Quad、不改原纹理或layer颜色；作者只提供数据，不在生成器中做阶段业务。


### 副本首领与波次 HUD

`ImportDungeonWaves.py` 的有限闭包除 Warning/Boss/CLEAR 与首领装饰外，包含已对照原片的交叉剑、黑渐隐顶牌以及原 2–5 段充能条，正式输出共 30 文件（含来源记录）。界面小图在 `DungeonWaves/Hud` 独占 V2 packable 目录；Spine 原页不收进 UI 小图图集。Lv 标签、背包、HP 及分隔图借用已存在原精灵，不新增复制纹理。`DungeonWaveAuthor.Generate` 是正式生成入口，生成暂停嵌套预制、调用独立 `DungeonStageAuthor.Build`、绑定 WaveArt；不用 artifact 脚本补赋值来冒充产品链已接通。

`ImportHudEffects.collect(..., white_pma=True)` 是显式可选的中性白精度修复入口，仅DungeonWaves启用；默认其他HUD导入保持原输出。它读取central `WhitePmaRegions.json` 并复用既有严格RGB565/A8检查，不放宽阈值。CLEAR仅登记原atlas的flash／star_back_1／star_back_2三白区，金色仍来自原动画色轨；保原SCT、完整alpha、区外RGBA与所有既有meta/GUID。`TestWaveGlow.py` 用正式作者实际输出和未启用的默认路径分别回归。此项修复不改战斗时相或Runtime。

作者从 Boss 原 `animation` 的首个 Boss attachment 提取阶段边界；该动画已含 Warning，不重复拼其 standalone Warning 动画。Boss 装饰的子位置先从父126×126的左下域转换到中心域。暂停与确认只覆盖嵌套实例几何，保持Common按钮／SourceConfirmation GUID；细线采用原opacity127并按项目色彩空间合成。CLEAR上半屏位置是项目对照参数，必须在loop同相位完整截图确认，不把正式生成通过等同像素还原。

### 八类副本共用七组背景

神器强化石与饰品副本共用既有遗迹画面，按副本类型解析到已有资源，不复制背景图。

`ImportDungeonBg.py` 读取 `Config/Dungeons/Backdrops.json`，只复制已选七张原横图到Common独占 `Textures/DungeonBackdrops`；`--source`／`ASTRAL_SOURCE_ROOT` 与既有来源读取器一致，`--check` 实际检查原SHA、尺寸、原PNG字节、规范导入设置和当前49关映射。目录前缀集中保存，行内原叶名保留原身份；不合成、裁图、放大或改变alpha。七源均逐像素确认alpha255，静态战场复用原Damed单色Sprite shader但关闭PMA-sRGB修正，不新增近似shader。冰湖2370像素宽使用至少4096上限，原图以sRGB、RGBA32、无mip和无压缩导入。

七张用途独占meta显式登记既有 `AstralOath.ImportOverride`，使全局导入后处理不再把Standalone／Android重写为2048压缩策略。只写顶层或DefaultTexturePlatform上限不足以保持原尺寸；真实生成首次已被原尺寸guard拦下，须保原GUID规范重导入，不能绕过检查。作者仅在新输出目录尚未注册时经AssetDatabase建立／导入该目录，不为每个资产反复全局Refresh。

菜单按七typeId固定原图，各难度沿用；装备战场保留原动态Damed，另六 `DungeonBgAuthor.BuildStages()` 输出独立单Sprite世界预制与 `BackdropStages.asset`，designSize沿原图尺寸、coverViewport保持比例、runDistance为0、combatBrightness来自共用配置。正式 `DungeonWaveAuthor` 合并两作者结果，`DungeonUiAuthor` 在创建现Art后调用 `SynchronizeUi()`，不由导入器修改场景或手写现有WaveArt。Damed导出只收自己的七stageIds，验证器仍严格覆盖49关并拒绝未知、错类、重复或缺失。七张原图选择是用户允许的本项目主题设计，不能作为原巨树素材已定位或全部原战场已还原的证据。

`battleScale`（有限1..2）与 `battleAnchorY`（有限0..1）为显式战场构图校准，默认1／.5。作者对整张Sprite同比缩放，位置用 `(.5-anchorY)*(scale-1)*原图高*sourcePixel` 保持指定竖向锚点；原图、Sprite rect与人物站位不变，Runtime cover算法也不变，菜单不消费这两个战场字段。冰湖当前1.4／0、花园1.8／0以底部为锚放大，使实际三比例截图暴露的后排山体／花台前脚位回到地面；这不是原引擎参数，最终仍须复拍确认，不能用源验证通过替代脚线验收。

## 副本跑动与结算衔接

ImportDungeonWaves.py 从只读来源登记 ui_game_hud_go、ui_move_guide_arrow 和随箭头移动的粒子数据。用 --check 核对原始输入与项目文件。后续执行 DungeonWaveAuthor.InstallRunArrow 绑定效果，箭头图页由骨骼使用，不作为界面小图打入通用图集。

## 副本计数和行进路线

`ImportDungeonWaves.py --source <sourceRoot>` 读取 `SevenEpicRaw` 中的副本素材，按 `game_hud_minimap.csb`、`game_eff_skill.csb` 登记布局来源，把地图分片、事件标记、计数图和技能底图写入 `DungeonWaves/Hud` 供现有 V2 图集收集。附加 `--check` 只核对输出。更新后使用 `DungeonWaveAuthor.InstallCounters` 生成引用。

阵亡事件可用 ImportDungeonAudio.py 的 --clip UnitDeath 单独导入和检查，再执行 DungeonWaveAuthor.InstallDeathSound 绑定。完整首领音轨含警告前段，保留独立 BossWarning 的原始身份，首领过场只触发 BossEncounter。

### 2026-12-19 副本战败

`ImportDungeonWaves.py` 还会从只读 `SevenEpicRaw` 解析 `effect/uieff_stagefailed.cfx` 引用的 `uieff_stageclear_failed` 骨骼、图集及原页，保存完整来源说明。当前波次闭包为 57 文件。播放 CFX 指定的 `start`、`loop`，不混入其他变体。新录像未展示完整战败，套件选择依据是同组 CLEAR 的资源命名与原始 CFX。声音用 `ImportDungeonAudio.py --clip StageFail --probe <AudioProbe.dll>` 从已登记的 UI1 事件单独导入。两条导入命令可加 `--check`，去掉声音的 `--clip StageFail` 可比对全部六个原事件及来源。最后运行 `DungeonWaveAuthor.InstallOutcome`，只补失败动画和声音引用，不重建场景或替换其他波次数据。

## 组合召唤与入门关资源

入门关沿用已有战斗场景来源。ImportDungeonBg 与关卡验证脚本按入门关和原有关卡的稳定编号生成及核验引用。
