# 角色资源白名单导入

动作映射在 `ImportCharacters.py` 的 `GRAPH_ANIMATION_INDEX` 按源图单独配置。暗影萝季 C2003 的基础一技能图 `stagept/c_rose_m_skill_01.stg` 与动作索引 1 对齐。更新映射后重新生成对应的演出图和清单，避免下次导入恢复旧动作。

本工具接受显式白名单内的英雄，以各自的模型、立绘、基础技能及已确认的独立分支 STG 为根。递归收集实际引用的 atlas、纹理、CFX、particle、camera、cutin 及原有 timeline，FMOD bank 共用。外部原始来源保持只读，物理根由来源配置与显式参数提供。角色顺序与纳入标准见[逐人接入规范](../../Docs/Development/BattlRostExpansi6365.md)。

额外技能图按源行动配置本地化键。法济斯的 `c_fuzzies_skill_03_2` 来自被动反击；光之瑞儿与伊赛丽亚的额外图来自燃魂。日语原始取样名可能含连字符或语言后缀，例如 `voc_c1034_skill1_1(J)`。保留取样 ID 与 FMOD 路径的大小写和标点，仅对界面文案键转小写并规范分隔符；同一角色的两个取样若生成相同文案键，导入失败。[第 31–40 名资源核验](../../Docs/Delivery/Roster3140Assets.md)

## 编队独立待机特效

更新角色模型、时间轴或战斗资源后，在工程根执行 `node Tools/CharacterAssets/IndexFormationFx.mjs`，再执行 `node Tools/CharacterAssets/IndexFormationFx.mjs --check` 检查生成结果。工具按模型实际使用的 `idle` 或 `b_idle` 提取特效，复用项目内战斗资源 GUID。生成的 `BattleScene/Res/Formation/C####.asset` 只持有模型时间轴和待机所需的 CFX、特效骨骼、粒子及贴图。对应的加载地址由 `Arena/Scripts/FormationFx.cs` 索引，未配置独立挂件的角色不产生额外读取。

首次接入时在 Unity 执行 `AstralOath.Editor.BattleRosterCollect.SyncFormation`，为 Foundation 添加按角色独立打包的 `FormationEffects` 文件夹采集组。重建常规主页采集器也会同步该组。席位读取 `battle/formation/c####` 后借用小人的骨骼挂点播放，挂件随换位复用，关闭席位时先释放播放实例再释放资源。回归用例为 `FormationModelTests.FormationIdleAttachmentsFollowSwapAndRelease`，设置 `ASTRAL_FORMATION_SWAP_DIR` 后保存暗法、迪埃妮与换位画面。

## 固定环境与命令

专用环境 `.tools/character-assets`；依赖由同目录 requirements-lock.txt 固定，禁止安装到全局 Python。Windows 示例（在工程根执行）：

```powershell
& ./.tools/character-assets/Scripts/python.exe -X utf8 -B -m unittest discover -s Tests/CharacterAssets -v
& ./.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/CharacterAssets/ImportCharacters.py --closure-only
& ./.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/CharacterAssets/ImportCharacters.py
& ./.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/CharacterAssets/ImportCharacters.py --verify
```

`--source` 可指定本地只读来源，`--project` 指定输出工程；默认就是本工程。输出前验证白名单、所有依赖路径和扩展名。拒绝绝对路径、父目录逃逸、符号链接越界、atlas别名循环。只导入选中根的依赖闭包，不扫描导入整个解包目录。重复运行使用稳定路径，保留已有 `.meta`。改变选择集不会自动删除旧资源，清理需要明确审核。

## API 和资源契约

玩家录屏中的普通形态特写可用 `CompareCutinVideo.py` 定位。工具使用本地 FFmpeg 和现有专用 Python 环境，将视频的时间戳和非透明原画像素逐帧比对。安排列入导入白名单前，同时检查原骨骼事件、对应动作和录像画面；同名皮肤有独立素材。[本次 70 名英雄的原片核对](../../Docs/Delivery/S3VideoReview.md)

`Convert.py` 提供 `convert_scsp(source: Path, destination: Path) -> dict`、`convert_sct(...) -> dict`；失败抛异常。`decode_scsp(bytes)` 返回 `(标准Spine对象, 诊断)`；`decode_sct(bytes)` 返回 `(Pillow RGBA图像, 诊断)`。未知格式、压缩/段长度不符、未消费尾部、未知时间线、重复动画名、非法索引必须失败，不能静态降级或跳过动画。

SCSP 保留 `2.1.27` / `3.8.99` 原版本。2.1 的 type5/type6 分别为事件和完整 draw-order；type9/type10 分别为骨骼 FlipX/FlipY，依据固定官方 2.1 C 核心枚举和 spFlipTimeline 结构解析。参考查看器对这四个编号的命名错误，严格入口不调用它们的相关分支。翻转帧的骨骼索引、轴标记、时间、布尔值、重复轨道及原始到 JSON 的完整映射全部校验，禁止把这些轨道当作辅助排序或事件丢弃。2.1 曲线、FFD、源浮点精度均保留，不添加关键帧或修补旋转。3.8 缓存曲线的九个采样点经三次方程恢复控制点，并检查所有采样点残差（≤0.00002），输出官方3.8的 `curve/c2/c3/c4` 字段。保留缓存字段输出到 `.artifacts/character-import/conversion-reports.json`；旧报告将 type9 称为 engineDrawOrder 的判断已废止，兼容字段保持为空。当前 SCSP 转换器标记为 `astraloath-scsp/3`，清单记录版本与逐动画、逐骨骼翻转轨/帧数；报告另保留所有原始时间线类型计数。未识别的引擎字段仍不宣称已还原。

纹理解码支持 SCT1 format4 RGB565+A8、format2 RGBA8888，以及经原dreamer材质验证的format102单通道L8；SCT2支持明确编号的ASTC4x4/8x8、ETC2 RGBA8、原RGBA。未知编号不猜测。L8严格要求decoded=width×height、完整LZ4长度、维度及64Mi像素上限，逐字节保留R通道并给不透明alpha；这不是身体alpha图。`TestSctMask.py` 用真实原mask和损坏输入回归，线性mask纹理不收UI图集。首批实际37张是SCT1；SCT2仅经过合成数据校验，没有本批真实样本。默认保留源 RGB/alpha。已审核的 SCT1 RGB565+A8 中性白色 PMA 遮罩登记到 `WhitePmaRegions.json`，由源 atlas 查找矩形（含旋转），检查原像素与 alpha 的量化关系，再设置 RGB=A。alpha 和未登记像素逐字节保留，写入 `whitePmaRegions` 清单字段。六张主纹理的半透明像素检测符合PMA，因此SkeletonDescriptor明确 `premultipliedAlpha:true`，需配合对应PMA渲染。Unity普通颜色纹理应 `sRGBTexture=true`、`alphaIsTransparency=false`，避免改写透明边缘RGB；L8数据mask单独为线性。粒子format2首批七张均为等值RGBA灰度数据，不能据此宣称所有未知彩色变种已验证。

`.scsp` 的地址 `characterlab/source/<原相对路径>` 指向 SkeletonDescriptor，内部 JSON 地址追加 `/json`。atlas 保存 `.atlas.txt`，保持页名原 `.sct`；别名 atlas 展开到真实 atlas 文本，pages映射原页名到PNG资源地址。camera 可以没有图集，但必须没有渲染附件。STG graph保存原始实体、连接、entrypoint、eventlisteners，不把未知when/location摊平为确定时间；CFX/particle保留plist结构；timeline保留原JSON。

动画WebP通过Pillow逐帧seek得到已合成RGBA帧，保留每帧毫秒时长；没有时长的帧拒绝输出。 原 STG 缺少演出时按 `ANIMATION_CUTINS` 显式登记，仅在原图缺少 CUTIN 且对应原骨骼标记存在时生成 `graph.additions`，将正确皮肤的 WebP 加入依赖闭包。FMOD bank保存 `.bank.bytes`，禁止当AudioClip播放。语音事件路径依据源YML，不拼接虚构前缀。

## 清单与验证范围

`Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json` 包含 `entries`，每项记录 `source/sourceSha256/path/address/type/dependencies/outputSha256/conversion`。首次导入且共享引用计数大于1的资源位于 `Res/Shared`，银行始终公共。已有依赖保持原位置和地址，扩大引用范围时保持其 meta。目录生成源为 `Config/CharacterAssets/CatalogGenerated.json`，临时副本为 `.artifacts/character-import/catalog.json`；Luban结合中文文案与角色展示表生成正式catalog。

十角色导入实测 945 产物，包含 172 个骨骼、30 技能图、144 atlas、74 CFX、45 particle、9 timeline、8 CUTIN、6 bank。原首批 254 项的路径及字节哈希保持一致。导入/哈希校验不能替代Unity视觉、音频、真实事件时机或玩法验收。

MIT参考解析结构隔离在 `ThirdParty/scsp_viewer`，固定来源、许可和本地改动见其NOTICE与LICENSE；未保留上游启发式动画扫描、自动版本升级、容错输出入口。

按 SHA256 登记的生成 JSON/atlas 和未改动的 FMOD 源文件使用 `.gitattributes` 保留原字节，禁止 Git 自动转换换行。提交前同时验证工作目录、暂存区与一次独立检出的校验值；不能只验证当前机器的工作目录。

## 曲线语义与后续角色

SCSP 2.1 的 `0xFFFF` 是线性、`0xFFFE` 是阶梯，显式 Bezier 首个 float 是目标帧索引。按源记录保留三种插值，禁止全局强制平滑或强制阶梯。逐轨逐段写出校验与 `curveTimelines` 报告保证曲线未丢失；旧错误转换产物会被 Python 验证和 Unity 构建门禁拒绝。

SCSP 2.1 的多条同骨骼 type2 位移轨按源记录顺序保留。标准 `bones/<bone>/translate` 保存第一条，动画内 `astralOathTranslateTracks` 保存额外轨道，AOT 播放层分别交给原版 `TranslateTimeline` 求值。含重复位移轨时最低版本为 `astraloath-scsp/4`。重复缩放或插槽颜色轨使用版本 5。重复旋转轨使用版本 6，首轨写入标准 rotate，后续轨道按原顺序保存在 `astralOathRotateTracks`，每条保留独立的时间、角度与曲线。即使两个角度均为零，在半权重混合时合并也会改变骨骼姿态。含该扩展的资源随支持它的新母包上线。源记录和验收见[贝尔与塞尚重复 Spine 位移轨](../../Docs/Delivery/BaalDuplicateSpine.md)。

新增角色必须遵循 [角色资源进入 Unity 的通用规则](../../Docs/Development/CharacterAssetImport.md)。格式证据、复现与验收见 [梅赛德丝 S3 修复报告](../../Docs/Delivery/MercedCuCorrectnEC38.md)。本轮本机原游戏静态核验支持该语义，不根据“画面看起来顺眼”修改角色偏移。

已证实的角色资源别名及未提供的旧 timeline 依赖、日语音频边界见[角色资源进入 Unity](../../Docs/Development/CharacterAssetImport.md)。逐项通过 `--verify` 核对输入输出哈希，转换和资源校验以 Unity 实际加载验收补充。

技能语音事件和夹攻呼叫/应答字段只在源 `sound/voc.event.yml` 确有对应事件时导出。语音样本语言及缺失键通过音频表核对，使用技能时只启动一个原生语音事件，FMOD 保留抽样与关联对白时序。单独的样本试听留在角色实验室。

第 41–50 位新增 31 张动作图。肯恩有基础和魄力 S1，济纽亚技能槽与动作编号交叉。2.1 原骨骼的重复插槽颜色、骨骼缩放轨按序保存，保留相同键在混合权重下再次生效的行为；日语银行按角色来源选择。[第 41–50 名角色验收](../../Docs/Delivery/Roster4150Assets.md)

第 51–60 位新增 34 张技能图。各自的技能槽与动作图允许缺省或一对多；露娜被动保留在战斗技能面板，另外两个 S1 分支仍指向真实图。MODEL_BODY 将目标模型、atlas、纹理与其独立 timeline 引入导入闭包，形态技能图按开场模型绑定时间线。 [第 51–60 名角色资源与验收](../../Docs/Delivery/Roster5160Assets.md)

## 第 61–70 名普通角色

白名单由 60 人扩至 70 人。第 61–70 位增加 29 张普通技能图、10 段 S3 过场和 314 个日语表键，累计 217 张图与 7,288 个资源地址。杰诺 S2 没有独立图，模型也没有可导入的 timeline。引入 11 条经同事件日语源路径与音频表共同验证的显式键映射，杰诺第四组缺失的日语前段保留诊断。 [本批来源与验收](../../Docs/Delivery/Roster6170Assets.md)

## 国际服缺失英雄首批十人接入

缺失名单首批十人使白名单扩至80人；全名单重导入保留7370旧资源与meta，新增580地址。原图按真实skillact、skillset和日语事件选择，29基础图及戴丝蒂娜燃魂分支共30张。命名边界采用显式模块身份豁免，源身份与Pascal物理名称分别保存。见[接入记录](../../Docs/Delivery/HeroReleaseBatch1.md)。

## 第二批十人固定源与导入边界

本批固定r4262源接入c2017、c2018、c2020、c2031、c2032、c2033、c2035、c2037、c2047、c2050，新增572份角色输出，旧7950条输出保持。结合50份HUD图、2份状态图和10份Draft图共634导入输出；853份新导入meta来自实际独占Unity，英雄包及共享新源码meta另列。源缺键、_fu缺失、CFX未映射和皮肤区分保留为显式边界，不用缓存或其他形态补成原版证据。


## 2026-12-04 第三批十人接入（Rules20）

本批按原grade3字段和真实技能指针导入；原90人的8522条资源地址/路径/原始字节/meta保持，新增258条。五个onehanded角色须同时读取原battleSkin；源图、同名旧行和不可达跨英雄指针分别留证，不据同名自动激活动作。旧完整99项与新增skin后的单文件5项结果分账。 采用、提交和发布状态及完整证据见[第三批记录](../../Docs/Delivery/HeroReleaseBatch3.md)。本批源码接入与现用试玩分开记录；未打包或切服。
## 2026-12-05 第五批十名英雄（源码与验收）

第五批已向主干接入固定pack15 r4262的十人原生模型及243项表现资源（101,958,611字节），目录9295地址；另有42张HUD和10张Draft原图。publicPrimaryGraphs按原技能槽绑定公开入口：海兹S2/S3复用02，卡萝02仅检查，不作S3。旧110人字段、9052资源与历史30诊断/42日语缺失记录保持，本批新增缺失为0。

471份新meta及四份生成资产已按白名单/字段增量受限采用，Native全局保全与P局部保全证据仍分范围记录。最终N同步Main23+B05合并源码后编译、EditMode1/1、PlayMode2/2通过；人工试听和全部key/随机变体未全验。本段是源码接入记录，未发布Player。 [完整证据与边界](../../Docs/Delivery/HeroReleaseBatch5.md)。

## 2026-12-05 第六批十名英雄（Rules25）

本批原图缺字引用只在指定图及双哈希保护下修正，保原HIT及连接。状态/反馈仅转换新增根，先校验并保留旧输出与来源字段。 [完整验收与边界](../../Docs/Delivery/HeroReleaseBatch6.md)。

## ASCII 来源身份与外部根

项目读取器对 magic SCSP format1 的 IK 使用原 u32 骨链数量、target、bend、mix 顺序，其他格式维持各自原解析。该路径由原冰骷髅的完整字节消费与骨链约束回归保护；不通过改三方代码或丢弃 IK 消除导入错误。回归入口为 `Tools/Monsters/TestSourceSpine.py`，需要显式只读来源根。

`Config/SourceOrigins.json` 定义可逆的 ASCII 来源 ID；原始目录拼写仅以标准 UTF-8 percent 编码保存。总根由进程环境 `ASTRAL_SOURCE_ROOT` 配置，生成清单的 `sourceRoot` 写 `SevenEpicRaw`，不再保存导入机器的绝对目录。原相对源文件名、大小写、来源 SHA 与稳定 `characterlab/source/` 地址保持。

`Import.ps1 -Source` 与 `ImportCharacters.py --source` 仍显式接受 raw 资源目录；省略时通过共享来源配置解析。请先运行 `Tools/ProjectEnvironment.ps1` 并设置外部总根再启动导入；未配置时明确失败，不猜测本机盘符或向外部来源写入。纯路径合同可用项目 Python 执行 `Tests/SourceCodecTests.py`。
