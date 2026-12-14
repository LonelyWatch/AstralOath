# CharacterLab

实验室的独立屏幕输出相机在画面尚未就绪时清为黑场。预览相机仍按实验室背景选项渲染到纹理。

追加角色后用 `AstralOath.Editor.CharacterLabAssets.SynchronizeCollectors` 同步实验室采集地址；它保留既有采集地址和 GUID，只为演出清单中未设专用导入标记的 PNG 补齐纹理设置。已标记但配置不符时会报错。再运行 `CharacterLabAssets.Validate` 校验资源哈希、依赖、皮肤与采集地址。

用魔勒或佛里蒂丝分别验证二技能的被动说明和第四槽的触发演出。

技能预览请分别抽查主动技能和隐藏追加动作。隐藏动作复用普攻图时，检查两个槽位的调用记录，避免把同一动作递归触发。遇到 `presentation_from_slot` 时，保留 `publicPrimaryGraphs` 的原槽号，分别播放触发和未触发分支。只有动作引用的被动槽应核对触发路径，不能计作独立播放。完整生成顺序和原始资源边界见[导入说明](../../../../Docs/Development/CharacterAssetImport.md#角色索引与收集配置)。

角色切换时立即开始骨骼读取，只有等待超过 350 ms 才显示 `lab.loading`；提示由本次选择作用域持有，旧选择或关闭后不会覆盖新角色状态。该共享实现位于热更 UI 程序集，因此角色实验室 asmdef 与热更程序集清单同时包含 `AstralOath.Client.UI`。稳定启动页使用独立 AOT 提示设施，不反向引用业务或热更 UI。

命名的直连 `.particle` 收到 STOP 后停止发射并等待活粒子消散，关闭窗口或取消作用域仍立即释放。普通 CFX 的既有 STOP 处理保持各自生命周期。预览对未证明的无限发射完成时间明确报错，不以零或固定兜底时长推进后继；原粒子解释能力的限制见下方「演出边界」。

## 角色目录更新

可选角色与技能来自 `Configs/Catalog.json`，名称来自 `Configs/Localization.json`；两者由角色源表和导入目录经统一导表生成，不在 Binder 或 README 维护固定角色总数。独立转职形态按自己的英雄 ID、`battleSkin`、`portraitSkin` 和技能图登记，不能用普通形态或相似源文件名替代。[导入规则](../../../../Docs/Development/CharacterAssetImport.md)

新增角色仍走原实验室播放器。源 STG ID、模型名、音频事件与资源地址分别保留；查看 `diagnostics` 和播放时诊断定位缺失或不支持的语义，不能用资源闭包可加载推断实机音画已还原。

本轮命名与共用UI同步：节点规范名与源资源/服务端身份分离，绑定key和稳定地址保持；相关资源读取改用公共source key，Editor物理路径经NameMap边界。人物亮度、共享徽章、通用提示、实际红绿回执及未完成的文件迁移/Player验收见[实施记录](../../../../Docs/Plans/UiNameRepair.md)。当前已分发仍为R59，不能用历史Player结果验收新源。

角色实验室窗口预制的 `cutinTemplate` 是实际播放时复制的网格渲染器。预制通过渲染器材质带入 shader，播放全黑不透明幕时使用原作 sRGB 混合。窗口从 YooAsset 载入时同时获得此依赖。素材与原视频时间点见[三技能核对](../../../../Docs/Delivery/S3VideoReview.md)。

角色实验室业务程序集是 `AstralOath.Client.CharacterLab`，`autoReferenced: false`。稳定启动层经 Common 的 `ICharacterLabEntry` 创建入口并调用 `Tick`，不静态引用业务类型。

`CharacterLabWindow.prefab` 由 `AstralOath.Editor.CharacterLabSceneBuilder.CreateScene` 生成；窗口是普通 C# `CharacterLabWindow : UIBaseView`，业务集中在 `CharacterLabWindowBinder`，预制体只使用 BindingMap 与通用显示组件。场景路径为 `Scenes/CharacterLab.unity`，稳定地址为 `characterlab/character-lab-window`。

## 浏览与控制

- 按生成目录的显示顺序展示已接入角色，可按角色名或编号搜索。
- 战斗骨骼 / 动态立绘、实际动画及皮肤枚举，播放、暂停、停止、循环、调速、逐帧、前后定位、缩放、朝向、背景和复位。 动画列表保留原始名称；源时长为 0 的单帧条目显示“静态姿势”，不补造播放时长。
- 独立日语语音条目由 AOT 音频服务播放；不可用时显示具体诊断。
- 调速、seek 和逐帧进入静音检查；切回 1x 不恢复旧声音。“复位 / 有声重播”重新从零启动视觉与声音。纯骨骼支持 seek；STG 条件演出明确提示使用逐帧或复位。
- 关闭窗口、切换角色/模式/技能时取消加载，解绑回调，释放播放器、音频实例、动态 UI、特效、网格和材质。资产加载的取消/超时由注入的 IAssetService 执行。
- 单独预览动作会在网格移至边缘时调整取景。手动缩放后锁定用户选定的镜头，复位与换角色恢复自动取景。播放技能图时，STG 接管镜头。图形采样和复现见[新角色取景核验](../../../../Docs/Delivery/Roster3140Assets.md#实验室取景复现)。

## 数据接口

`characterlab/catalog` 是 CharacterLabCatalog JSON。角色记录包含 id、name、displayNameKey、battleSkeletonAddress、portraitSkeletonAddress、battleSkin、portraitSkin、timelineAddress、voices 和 skills。完整字段以 `Scripts/CharacterLabCatalog.cs` 为准。初始皮肤必须由源表显式配置并存在于对应骨骼：十名角色的 battleSkin=default、portraitSkin=normal；default 立绘皮肤只含共享附件，不能代替正常表情。Binder 应用配置后再计算预览范围，用户仍可切换皮肤。角色、语音和技能名称优先解析各自 displayNameKey，缺失时回退配置名或原始 id。

骨骼地址指向描述 JSON，包含 jsonAddress、atlasAddress、pages（name/address）、premultipliedAlpha 和 scale。pages.name 严格等于原图集页名，资源地址可以指向转换后的 PNG。镜头与只含骨骼轨道的 `spani` 节点可有空图集。SHAKE 通过只读骨骼姿态接口读取原 camera 骨骼的局部位移曲线，并按 timeScale 驱动相机偏移；CAM/MOVE/ZOOM 仍采用下文所述的实验室映射。

技能 graph 保留原始 STG source 和 assets 全路径映射，不摊平条件图。解析见 CharacterPresentation 模块。CFX 的 spine/particle 原始相对路径固定为 effect/<name>.scsp / .particle；CUTIN 固定为 cut/fhd/<args>.webp。

## 演出边界

默认严格模式报告未验证的 when/location，不冒充原作还原。用户打开“条件映射预览”后，显式采用 when=1 起始、缺省或显式 when=0 连接完成，以及实验室目标位置；CAM/MOVE/ZOOM 使用线性插值，原曲线保留并提示未验证。

预览会消费 timeline 帧、CFX 骨骼特效、部分手动粒子字段和按 durationSeconds 播放的 CUTIN 帧。粒子的 colorBlends、burningType、positionType、repeat 仍有明确诊断；SHAKE 使用原 camera 骨骼的位移曲线和 timeScale，powerX/powerY/type 的振幅含义仍未应用；DARK/STOP 支持颜色、透明度与按 id 停止，持续时间/淡出重叠和深度语义仍属于明示实验映射。LAYOUT 和 SINE_VALUE 驱动仍未重现。PPEFFECT 的 sprite_blur 已按只读原始 shader 移植加权方向采样，仅读取原 STG 触发的 uniform 和时长；缺省 u_ratio=0 明确提示为实验选择。整个角色相机画面经过 RawImage 后处理，这只是实验室预览路径，不证明与原作 sprite 应用范围相同。CFX Fire 没有足够语义证据，相关原语明确不播放，不擅自启动默认动画。

拉斯 S2 的实验协攻同伴明确为梅赛德丝，只播放动作、不结算战斗。安洁莉卡 S2 选己方两个试验角色，S3 显示四个己方试验角色。梅赛德丝 S2 保留 ANI=skill1 与 ONEVENT ani=skill2 的源不一致，不擅自改写；梅赛德丝基础皮肤 S3 从导入器生成的 `graph.additions` 读取原骨骼 `skill3/cutin` 事件与基础皮肤的立绘序列。

界面文案经 characterlab/localization 读取 Luban 生成资源，key 使用点分命名，各段统一小写 snake_case，BindingMap 组件 key 保持原名。界面中文与语音 ja 分开。资源导入器/生成目录不作为手工编辑入口。

## 检查

独立播放时钟/调度断言：

```powershell
& ./.tools/dotnet/dotnet.exe run --project Assets/Game/Modules/CharacterPresentation/Tests~/CharacterPresentation.Tests.csproj
```

Unity 回归位于 `Assets/Game/Tests/EditMode/CharacterPresentationGraphTests.cs`。测试、实际 Editor/Player 播放与原作对照分别记账；单独编译或调度测试不能替代演出一致性验收。



PPEFFECT 材质由场景生成器创建或更新并保留现有 GUID：Assets/Game/Modules/CharacterPresentation/Res/Materials/CharacterSpriteBlur.mat，地址 characterlab/sprite-blur-material；Shader 为同目录 CharacterSpriteBlur.shader。相机 RenderTexture 与实例材质随窗口释放，UI 面板不参与模糊。

实验表现模式按 STG 实际连线处理 `PPEFFECT.program=sprite_invert`。肯恩 S3 #26 在源时间 4.557–5.557 秒反转角色相机图像的显示 RGB 并保留 alpha。Linear 工程先转换为 sRGB，再执行原作的 `1-rgb` 并转回线性。反色和方向模糊各自按节点的 duration 和 STOP id 结束，停止整段演出会一并清除。严格模式仍保留对原作 sprite 作用范围的诊断。D3D11 像素、实际按钮的三处采样见[资源验收](../../../../Docs/Delivery/Roster4150Assets.md)。
CFX 的 scale/rotate 等字段包含 "~" 范围时，当前不会推测抽样分布；在调度前诊断并跳过该原语，继续处理合法兄弟原语。真实 hit_new_blunt_normal.cfx.json 已用于回归，避免 FormatException 终止实验室。

十角色接入时，命名 timeline 事件沿源动画及毫秒时刻进入 ONEVENT；亚敏 `skill2/eff_on` 为 1130ms。EFFECT 的 41/42 在实验模式只生成一次群体效果，位置取试验目标中心。DELAY 与空 source 的 SHOT 按节点 time 推进。绮世 `NODE_ANI` 骨骼及裁剪资源已收齐，其节点约束、原版精确全屏层级、条件位置与镜头在实验室仍属诊断范围。BattleScene 另有自身演出验收。

日语音频使用资源目录明确列出的银行。源事件请求的无日语版本的片段列在 `missingJapaneseProgrammerKeys`，片段播放静音并按原事件继续。Windows 音频服务对每个缺失键记录一次诊断。

共享技能目录还包含 `dualCallVoiceEventPath` 和 `dualAnswerVoiceEventPath`，由原 FMOD 目录生成，供 BattleScene 根据已接受的夹攻事件播放呼叫和应答。实验室直接预览技能时仍使用该技能的一条原生语音事件，FMOD 内部选择日语变体并维持多句对白的时序。见[战斗日语语音复核](../../../../Docs/Delivery/BattleVoiceVariants.md)。

杰拉图 c1010 已纳入角色目录、日语音频和三个演出入口。扩充顺序及验证证据见[角色扩充手册](../../../../Docs/Development/BattlRostExpansi6365.md)。

卡琳 c1011 已接入角色内容；三技能、音频及已知缺项见[角色扩充手册](../../../../Docs/Development/BattlRostExpansi6365.md)。

萝菲 c1019 已接入三张演出图及原版日语。新增原版 voc3 银行，战斗按阵容选择；裂伤有效生命独立于基础面板。规则、表现诊断与音频来源见[角色扩充手册](../../../../Docs/Development/BattlRostExpansi6365.md)。

光之瑞儿、伊赛丽亚额外显示 S1 燃魂演出，法济斯额外显示 S2 被动反击图。技能列表通过每张图的显示键区分这些入口。FMOD 取样键保留原值，界面文案键单独规范化。 [第 21–30 名角色验收](../../../../Docs/Delivery/Roster2130.md) · [第 31–40 名角色资源与验证](../../../../Docs/Delivery/Roster3140Assets.md)

角色实验室已覆盖 50 名普通英雄、154 个动作图、4836 个资源地址。第 41–50 位含肯恩两张天极拳图及济纽亚的主动／被动交叉编号，实验室按实际动作和槽位加载。[第 41–50 名角色验收](../../../../Docs/Delivery/Roster4150Assets.md)

目录扩展至 60 位普通英雄和 188 个技能演出。普通塔玛林尔在 S3 的两个源 CFX 先后结束时触发偶像变身；实验室暂停图时钟播放 CUTIN，随后切到已加载的偶像模型。单击偶像技能可直接预览其真实模型、技能片段和 timeline，停止时释放额外身体并恢复普通模型。 [第 51–60 名角色资源与验收](../../../../Docs/Delivery/Roster5160Assets.md)

## 第 61–70 名普通角色

第 61–70 位沿固定索引从迪埃妮到薇薇安，正式实验室共 70 人、217 张演出图、7,288 个表现资源。杰诺的演出列表从 S1 直接排到保留原始编号的 S3。十名普通角色共 314 项日语录音。测试组 `roster61-70` 在每位英雄真实 S1 边界前一帧、当帧、后一帧检查网格可见范围，也会切换立绘和战斗模式。 [本批来源与验收](../../../../Docs/Delivery/Roster6170Assets.md)

## 国际服缺失英雄首批十人接入

实验室编号71–80按国际服缺失名单首批十人显示，累计80人。新批30张真实动作图、270个日语样本键；被动源图可检视，权威入口拒绝主动使用被动。两条原日语缺键保留诊断。见[接入记录](../../../../Docs/Delivery/HeroReleaseBatch1.md)。

## 第二批十人实验室接入

实验室目录扩为90人，本批编号81–90与旧80记录保持。真实两段Spine CFX、pending分段时钟和STG STOP/取消生命周期有专项回归；单clip loop和第二attached particle的完整语义仍未据此验收。最终相关EditMode62/62通过，技能直接源图播放与实际控制器命令分别记账；音频NOSOUND不是人工试听。


## 2026-12-04 第三批十人接入（Rules20）

普通形态由90扩为100人。首五人按原表使用fire/ice/wind/light/dark战斗skin；已有meta/GUID保留。主技能栏仍三槽，内部追击与保留的被动取证图不变成可手动选择的主动技能。 采用、提交和发布状态及完整证据见[第三批记录](../../../../Docs/Delivery/HeroReleaseBatch3.md)。本批源码接入与现用试玩分开记录；未打包或切服。


## 2026-12-04 第四批十人接入（Rules22）

目录由100人扩为110人。SynchronizeCollectors以路径与GUID校验只补遗漏，实际补1682项（历史1410、本批272），再次执行零新增；不清空旧收集项或批量重置旧贴图设置。 完整分项验证与未执行边界见[第四批记录](../../../../Docs/Delivery/HeroReleaseBatch4.md)。本批未打包或切换现用服务。
## 2026-12-05 第五批十名英雄（源码与验收）

第五批已将主干目录由110扩至120，编号111–120按原普通形态与publicPrimaryGraphs公开入口读取。海兹S2/S3共用原02图，卡萝02只供检查。新增243项表现资源与10份Roster，collector只追加对应253条；Home/Arena/Roster只增加新十人，旧字段和GUID保持。

最终N同步本次合并源码后编译、EditMode1/1、PlayMode2/2通过。完整源码验收的实际范围见[第五批记录](../../../../Docs/Delivery/HeroReleaseBatch5.md)，未发布Player。

## 2026-12-05 第六批十名英雄（Rules25）

普通形态目录扩为130，同步原技能入口与语音ID。汪达S2、雷奎姆洛S2残留图仅供检查，不作为主动技能。 [完整验收与边界](../../../../Docs/Delivery/HeroReleaseBatch6.md)。


## 复用动作图的展示名称

同一原生动作图可被公开技能或隐藏攻击复用。实验室额外动作的显示文本应取实际执行攻击的真实名称，保持既有 displayNameKey 和资源地址；公开被动的正式名称仍由其战斗槽维护。文案在 `Config/Tables/characterlab_messages.csv` 修改后通过正常导表同步，不能直接编辑生成本地化快照。
