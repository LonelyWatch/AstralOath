# CharacterPresentation

## 演出动作索引

动作索引修正维护在 `Tools/CharacterAssets/ImportCharacters.py` 的 `GRAPH_ANIMATION_INDEX`。例如 C2003 的 `c_rose_m_skill_01` 使用一技能动作索引 1。再次导入时一并核对对应的 Stagept 图、导入清单中的输出摘要与左右站位播放结果。

## 配队预览索引

模型导入后用 `node Tools/CharacterAssets/IndexFormation.mjs` 更新 [FormationRanges.cs](Scripts/FormationRanges.cs)。索引只含字节长度、导出标识和区间。预览时先确认 JSON 导出标识、前缀与边界，再取模型头部与 idle 或 b_idle。未识别的导出继续走完整读取及待机提取。自定义解码默认获取完整文档，战斗、立绘不走这条截取路径。该优化减少托管复制和解析，资源提供者仍可能读取整个 TextAsset。

页内 ModelPreviewCache 最多保留十二个模型，文档合计最多 24 × 1024 × 1024 个字符。相同资源的并发解析合并，取消后其他请求可接手，命中也必须重新取得自己的图集与模型租约。更换图集、文档或贴图会重新验证。对照同一导出的完整待机几何、颜色和混合模式见 [FormationModelTests](../../Tests/PlayMode/FormationModelTests.cs)。

## 待机源与资源生命周期

配队按页创建 `CharacterUiArt.ModelPreviewCache`。每次都先取得独立资源租约，再用弱键查找相同导入对象，并核验骨骼、图集、贴图、材质及缩放。仅复用裁剪后的待机解析结果，最多 12 份，正文合计上限 25,165,824 个 UTF-16 代码单元（48 MiB）。该上限单独计算正文，解析对象、当前角色、渲染纹理各有自己的生命周期。原资源释放、变更或页面关闭后按需重新准备。

2.1.27 导出中技能事件的换行、回车、制表转义可以安全跳过。未知结构、Unicode 转义及 3.8 导出继续完整解码。裁剪只操作独立字节副本，其他调用方仍能使用原始动作。立绘和正式战斗继续保留完整动作。

## 2026-12-19 待机预览的主线程开销

角色预览在主线程取 `TextAsset.bytes` 的独立副本。后台任务只读取该副本，在确认导出结构后提取待机片段并解码，未知格式保留完整内容。返回时校验取消状态，纹理和材质仍在主线程访问。战斗使用完整动画。回归见 `CharacterUiArtTests`。涉及稳定层的改动需随新母包发布。

怪物行动者半身横图与小头像分别登记在 Res/Monsters/MonsterArt.json，复用同一来源的变体共享纹理。导入及引用校验见[怪物工具](../../../../Tools/Monsters/README.md)。

角色专属界面素材按 ID 和用途读取，小头像分组按 `(角色数字 ID - 1) / 32` 向下取整。增量接入时保留既有 GUID 和分组，检查 `HeroUiYooLoadTests` 的逐角色释放记录。

肖像源名与英雄 ID 不同时，按源表的 `face_id` 查找肖像文件。用 `TestPortraitSource.py` 检查原始文件名和英雄目录映射，头像仍按英雄 ID 查找。

遇到同一骨骼有多条旋转轨时，保留源顺序并检查母包是否支持 `astraloath-scsp/6`。如果特效包装文件缺失，先核对同帧父节点是否已包含该发射器。仅在源文件哈希、节点和时序均吻合时用 `reviewed_stage` 排除重复引用，换包后重验。演出清单内的 PNG 使用角色纹理导入规则，界面小头像仍使用 Sprite 导入规则。

编队通过 `CharacterUiArt.AcquireModelPreviewAsync` 在资源租约内准备待机模型。召唤切换卡池使用 `AcquirePortraitPreviewAsync`，保留立绘全部动作并提前完成骨骼解析。两者共用有限的工作线程名额，保留图集句柄，支持取消并遵循同一加载期限。只需获取完整数据的场景仍可用 `AcquireSkeletonAsync`。

怪物的轻量头像／技能图索引由 `MonsterUiAuthor` 投影到 `Prepared/Ui`，公开地址 `monster/ui` 用于副本列表及入场前敌情；模型、粒子、骨骼肖像和音频继续通过原 `monster/art` 按需持有。两份投影引用既有原资源 GUID，不为显示图标提前加载整份怪物演出。

火焰、寒气、自然、光明精灵王与暗之雷切尔同时登记到两份索引。更新 [怪物配置](../../../../Config/Monsters/README.md) 后依次执行 `MonsterAssets.Build`、`MonsterUiAuthor.Synchronize` 和 `MonsterBattleAuthor.Generate`，同步备战头像、详情、战斗行动条与技能演出。立绘使用一次性渲染的静态表面，拍摄详情时只需重绘界面相机。

第二名角色复用已有技能图时，连同原 `.meta` 迁入共享 HUD 目录，更新路径映射和来源清单，再核对旧角色的图标。新增角色沿用ID／用途目录与原GUID，由 `AstralOath.Editor.HeroUiAuthor.Generate` 生成字符串索引、固定分组缩略图和骨骼描述；战斗与实验室采集器随后分别同步。不要从已瘦身的名册反推所有原始图片，也不复制旧镜像的meta。[生成顺序](../../../../Docs/Development/CharacterAssetImport.md#角色索引与收集配置)

角色 UI 美术按 ID 和用途加载，列表小头像固定分组，窗口与显示项持有租约。生成入口、GUID 搬迁、显示清理顺序与 Foundation AOT 母包边界见[角色美术维护](../../../../Docs/Development/HeroArt.md)。

## 动态立绘采样

英雄立绘由原始骨骼和图集实时绘制到独立 RenderTexture，再交给 UGUI RawImage 显示；离屏尺寸至少覆盖实际屏幕像素，随视口调整，最大边受 4096 与设备纹理上限约束。它不是视频或逐帧截图。Windows 立绘图集统一保留 RGBA32，避免 DXT5 对细线和透明边缘的额外损失；`GameAssetImportRules` 同时识别原路径与规范化路径，新资源导入沿用这条规则。其他平台编码保持原策略，源图、图集坐标与骨骼不因清晰度修订改变。源分辨率仍限制放大后的细节。

## 新角色演出的维护边界

角色使用导入目录登记的源模型、STG 图和依赖，英雄 ID、源文件名与演出 ID 分别保存。扩充角色时继续复用 `StgPlaybackSession` 与既有播放时钟，不添加按角色名称猜测资源或补偿画面的分支。图中的 `source`、补充节点和 `diagnostics` 保留来源与诊断含义；未支持的条件或原语应显式报告。[资源转换规则](../../../../Docs/Development/CharacterAssetImport.md)

新增 CFX 语义必须先核源字段、调用位置和时间关系，再在共享演出路径实现。资源导入、调度执行、真实声音和原作画面对照分别验证；资源齐全或调度测试通过不能代替后两项。

萝季、席可、维德瑞和亚敏的三技能从普通身体的 `skill3/cutin` 标记触发各自的 WebP，并沿用源帧时长。角色索引、形态辨认和可复查的录像时码见[三技能逐人核对](../../../../Docs/Delivery/S3VideoReview.md)。

`AstralOath.Client.CharacterPresentation` 不结算战斗和奖励。Foundation 将其编入 AOT；独立 CharacterLab profile 使用自己的热更清单。新增类型按各 profile 的实际母包和裁剪归档验证，不能仅凭程序集名称判定热更兼容。

`PresentationClock` 统一管理播放时间、速度和有声资格。暂停不推进时间；seek、逐帧和速度变化会锁定静音，只有从零 reset 恢复正常 1x 声画播放。`PresentationGraphScheduler` 是已验证时序数据的独立纯 C# 调度器，支持并行、延迟和按 actor/name 匹配的事件相对时序；未验证节点不会执行。

`StgPlaybackSession` 直接保留和遍历导入 graph.source 的 entities/connections/entrypoint/eventlisteners。ANI 完成和 ONEVENT 匹配分开处理，ONEVENT 保留源动画名；不把未知 when/location 改写成绝对时间。

若原始 STG 缺少已被原骨骼事件和实机共同确认的演出节点，导入工具可以生成独立的 `graph.additions`。战斗与角色实验室以相同规则读取追加的实体与连接。原始 `graph.source` 保留不动。当前仅登记梅赛德丝基础皮肤 S3。Foundation 发布时把支持 `additions` 的 BattleScene 代码与新资源放入同一热更包，并按选定母包执行兼容检查。角色实验室随现有离线 Windows 测试包一起构建。此立绘补充不涉及 AOT、原生库或网络协议。参见[演出排查记录](../../../../Docs/Delivery/MercedesS3Cutin.md)。

默认严格模式对编码条件给出诊断；实验模式明确提示 when=1 起始、缺省连接完成，以及外部显式注入的试验目标锚点。实验 CAM/MOVE/ZOOM 不声称原始曲线一致。CFX/timeline/粒子/CUTIN 的资源预加载与视觉执行位于 CharacterLab 的 CharacterEffectStage，与本调度器消费相同 Tick。

`Tests~/CharacterPresentationClockTests.cs` 是 .NET 10 无 Unity 依赖的实际行为断言；最初空实现已观察到播放时钟断言失败，再实现后通过。Unity 图回归在 `Assets/Game/Tests/EditMode/CharacterPresentationGraphTests.cs`，由协调者统一执行。

本模块的验证区分导入、播放及原作逐帧对照。运行库兼容性、目标 Player 资源加载、正常速度音画和用户监督的原作对照需要分别记录结果。


回归包括 PresentationFade 的纯 C# 预览包络断言，以及 SHAKE 不累积漂移、STOP 按 ID 清理的 Unity 图回归；具体数量与结果以当次测试输出为准。DARK的总时长包含淡出是实验室明确选择，不作为原作时序已验证。


SpriteBlurSettings 校验原始 PPEFFECT uniform 并保留 shader 的样本上限与 ratio clamp；PresentationScalar 在入队前识别未知范围语法与非有限值。新增真实 CFX 范围回归和 PPEFFECT 仅按源连接触发的回归。后处理 shader 数学移植有源码证据，整体 sprite 作用范围和 SINE_VALUE 参数驱动仍保留差异。

肯恩 S3 的 PPEFFECT #26 使用 `system/program/sprite_invert.frag` 与 `system/program_v4/sprite_invert.frag` 的相同反色公式。实验室的 `CharacterSpriteBlur.shader` 在显示色域反转三色通道，保留 alpha，在已触发的方向模糊处理后再反色。原片与节点时间、关闭恢复及 GPU 读回证据见[角色资源记录](../../../../Docs/Delivery/Roster4150Assets.md)。

SCT1 的中性白光遮罩按源 atlas 区域审计和登记，RGB 由未量化的 alpha 恢复，其他区块按原解码输出。新增角色及转换器修改必须执行 `Docs/Development/CharacterAssetImport.md`；SCSP 曲线类型、局部翻转和继承语义在转换层保留，不由演出层添加逐角色偏移补偿。

2026-11-13 已将十名角色及三十个技能槽演出导入资源清单，按 E7 ID 顺序供实验室和战斗使用。原资源名和技能图名不一致时按源数据记录映射。`NODE_ANI` 读取 `spani/` 原骨骼轨道，无渲染附件时可使用空图集。命名 timeline 事件、DELAY、空 SHOT 与完成连接按源时刻调度。十名角色的模型、立绘、资源地址、音频表及源闭包边界见[角色资源进入 Unity](../../../../Docs/Development/CharacterAssetImport.md)。

杰拉图的原骨骼使用 zerato 拼写，技能演出图使用 jerato。第三技能的立绘由本形态骨骼命名事件定位，作为导入图的附加节点登记。见[角色扩充手册](../../../../Docs/Development/BattlRostExpansi6365.md)。

卡琳 c1011 已接入角色内容；三技能、音频及已知缺项见[角色扩充手册](../../../../Docs/Development/BattlRostExpansi6365.md)。

萝菲 c1019 已接入三张演出图及原版日语。新增原版 voc3 银行，战斗按阵容选择；裂伤有效生命独立于基础面板。规则、表现诊断与音频来源见[角色扩充手册](../../../../Docs/Development/BattlRostExpansi6365.md)。

新增 32 张源演出图。导入闭包保留 10 个模型、立绘与依赖的源版本；克莱莉莎补入骨骼事件驱动的原版立绘。 [第 21–30 名角色验收](../../../../Docs/Delivery/Roster2130.md)

本批十名英雄增加 31 张技能图。CFX 原语的局部时钟读取源倍速，镜头采样保留父骨旋转及缩放。检查同一原语在不同倍速下的实际网格，镜头检查带符号的峰值与归位。[第 31–40 名角色与实测记录](../../../../Docs/Delivery/Roster3140.md)

第 41–50 名新增 31 张 STG。丽迪卡立绘和洛曼特效包含 Spine 2.1 重复颜色或缩放轨，转换与 AOT 读取按源顺序保留多轨，避免网格或特效采样失真。肯恩的两个 S1 动作与济纽亚的被动和主动图按技能关系选取。[角色规则与实测](../../../../Docs/Delivery/Roster4150.md)

第 51–60 位增加露娜三个 S1 分支、塔玛林尔偶像双技及克劳乌燃魂 S3。实验室 STG 对有完成边的有限 Spine CFX 依据实际动画最后一帧、速度、显式生命周期与延迟动作求值。CUTIN 有独立墙钟；同一图时刻的后继节点等待其完整播放。两段 CFX 之后的 MODEL_BODY 保留原施法者时钟，切换屏幕可见形态。 [第 51–60 名角色资源与验收](../../../../Docs/Delivery/Roster5160Assets.md)

## 第 61–70 名普通角色

第 61–70 位包含 29 张普通技能图和 244 帧过场。所有 S3 均有源 STG 的显式 CUTIN；除薇薇安每帧 60 毫秒，其余九段保留 WebP 的逐帧时长。10 名战斗角色均为 Spine 2.1.27，卡瓦娜立绘使用单独的 3.8.99 数据。新导入 1,199 个地址和 1,426 个元文件，旧 6,089 项逐字段一致。 [本批来源与验收](../../../../Docs/Delivery/Roster6170Assets.md)

## 国际服缺失英雄首批十人接入

白名单80人、247张原图，新增580地址。原7370条资源、地址和meta字节保持。审判者绮世使用skill3_2的4.3秒cutin原事件，戴丝蒂娜保留燃魂S1。普通形态录像与逐帧核验见[接入记录](../../../../Docs/Delivery/HeroReleaseBatch1.md)。

## 第二批十人来源与表现证据

本批十人模型、原生STG/特写和日语银行沿固定源导入。原片关键帧及0.5秒采样可复查；默认形态与皮肤窗口分开。最终有图形Native记录10人实际S1命令和27源图播放/复位，不覆盖全部S2/S3控制器或60fps逐帧一致。voc2与皮肤voc4分开，c2018源缺键及场景音频银行不匹配提示保留；201次NOSOUND样本探测不等于人工试听或全部音效完成。


## 2026-12-04 第三批十人接入（Rules20）

按固定r4262追加十人的模型、原skin和依赖，保留旧90人资源身份。可达演出图为22张公开动作图加史宾额外图；雅莉莎S4复用S2。王宫士兵S2只保留inspection原图，原反伤链未声明动画触发；本轮普通录像及人工试听未验证。 采用、提交和发布状态及完整证据见[第三批记录](../../../../Docs/Delivery/HeroReleaseBatch3.md)。本批源码接入与现用试玩分开记录；未打包或切服。


## 2026-12-04 第四批十人接入（Rules22）

固定pack15 r4262追加272项表现资源及依赖，目录9052地址；旧8780项路径、地址与原内容保持。25张主图和一张禁卫被动取证图分开计数；斧兵使用原五元素battle skin，禁卫使用default。 完整分项验证与未执行边界见[第四批记录](../../../../Docs/Delivery/HeroReleaseBatch4.md)。本批未打包或切换现用服务。

## 2026-12-05 第五批十名英雄（源码接入）

第五批新增十人原生模型及对应依赖。publicPrimaryGraphs 按原技能槽保存公开入口：海兹 S2/S3 共用原02图，卡萝02仅供检查，不作为 S3 入口。

本次为源码接入，未发布 Player。分项证据与边界见[第五批记录](../../../../Docs/Delivery/HeroReleaseBatch5.md)。

## 2026-12-05 第六批十名英雄（Rules25）

本批普通形态包含27个主动公开技能图和两张仅检查图，表现目录9515地址；尼姆拉斯缺字CFX引用以指定原图及双哈希保护映射至原包pierce文件。 [完整验收与边界](../../../../Docs/Delivery/HeroReleaseBatch6.md)。


## ASCII 来源身份

来源清单使用 [SourceOrigins.json](../../../../Config/SourceOrigins.json) 登记的 ASCII 来源 ID 表达外部原始目录，仅 Editor／离线作者在恢复、重导入和审计时结合显式参数或 `ASTRAL_SOURCE_ROOT` 解析物理根。该来源字段不是运行时加载地址；资源的稳定地址、原生内部标识及 GUID 保持原有含义。请通过所属作者更新来源记录，不把本机完整目录或中文原目录重新写入清单。


## 英雄资源维护

独立原怪物表现由 `MonsterArtIndex` 与 `MonsterArt` 提供，不进入英雄目录。模型、头像、技能图、免疫图标和同源音效事件使用同一索引；`MonsterSourceAsset` 为战斗模块提供中立依赖，不让 CharacterPresentation 反向引用 BattleScene。离线入口见 [Monsters 工具](../../../../Tools/Monsters/README.md)，Unity 作者为 `MonsterAssets.Build`。原候选素材与可玩程序分开登记，准备界面和战斗应复用同一资产。

`MonsterArt` 保存原职业、星座、简介与故事键；`MonsterSkillArt` 保存原槽位、冷却、被动标记和相关状态 ID。`relatedStatuses` 提供这些 ID 对应的名称键、描述键、原图与 debuff 类型，详情界面按选中技能的 ID 列表查表，不能套入假英雄或自行猜测资源名。状态图为 Canvas 原图用途，区别于战斗头顶经过颜色传递处理的世界投影版本。

公开技能入口、被动触发的隐藏动作与仅供检查的源图分别维护。新增角色资源须收齐实际可达的模型、特效与音频依赖；公共效果按原来源身份复用，不能把 inspection 图自动接为主动技能。

`CharacterSkeletonArt.materialTemplate` 与中立 `MonsterSourceAsset` 可借入来源明确的材质模板；`CreateSource` 转发Core六参接口，由每player的page/blend克隆实际材质，调用方持有模板／纹理租约至Dispose。缺省null沿旧普通骨骼路径，不改既有资源或GUID。原 `dreamer_base` 的白色weapon区是屏幕星空蒙版，由原opt、原L8 mask及原星空解释；`Dreamer.shader` 保留普通PMA、Light/Dark tint、展示透明与亮度合同，不能直接删白片或改原像素。

怪物的 `idleAnimations` 明确实际待机clip，`idleEffects` 保原timeline持续效果声明。原b_idle空而idle有特效时不能靠选择第一个动画假装已还原；战斗只有一个ModelEffects owner执行原CFX／粒子，避免重复生成，所有退出路径释放。
