# 配置源表与生成

标题主题 `entry_title_themes.csv` 维护登录前的版本公告，`noticeTitle` 为顶部页签，`noticeSection` 为左栏，`noticeBody` 使用字面量 `\n` 分行。编辑后运行配置生成并同步客户端，禁止直接修改生成的 EntryTheme.json。

无回合冷却的主动三技能仍须核对源技能的资源要求。卡威利的 `c1073.s3` 每次消耗 30 点斗志，由 `battle_skills.csv` 的 `resourceCost` 记录。魔力力场的 10 点消耗单独在受击时结算。

## 佛里蒂丝档期神器

`Tables/artifact_templates.csv` 登记 156 件，其中 12 件低星只允许普通背包流转，不放入誓约池。热更客户端配置由生成工具同步，召唤排期里的限定名单独立管理。见[与原有 42 件的差异](../Docs/Delivery/ArtifactRoster.md)。

战斗文案中的逻辑换行统一导出为LF。编辑源CSV时可以保留quoted多行中文；读取器在JSON转义前规范换行，避免本机CRLF与Git／CI LF生成不同快照。配置源仍是编辑入口，客户端BattleCatalog通过 `Tools/Config/Generate.ps1 -VerifyAccessors -SyncClient` 更新，不能手改生成结果。

国际服英雄的首次开放顺序、项目准入分界及防守换将配置保存在 [英雄时间线](HeroRelease/README.md)。后续接到更新英雄的任务时，先按该表核对国际服发布顺序和项目缺失名单。

账号累计经验门槛、自然体力上限、回复间隔和竞技场账号经验在 MySQL 配表统一维护。新账号从 Rank 1 上限开始。迁移 039 提供种子，迁移 040 移除旧的独立起始体力字段，运营配表事务提交后 Host 下一次请求读取当前值。[账号等级配置](PlayerRank/README.md#运行配置)

梅露铃签到的 28 天日程、图标、奖励数量及中文说明取自服务端 MySQL 配置表。页面展示与领奖使用同一份配置。[签到配置](Attendance/README.md)

英雄养成费用、经验曲线、星级等级上限、觉醒说明由服务器读取 MySQL。第三阶觉醒在共享技能效果表中区分觉醒前后的目标、概率、状态及持续时间，供竞技场和模拟战共用。[养成表和工具](../Tools/HeroGrowth/README.md) · [战斗技能效果](Tables/battle_skill_effects.csv)

普通竞技场的 [关卡与段位](ArenaTower/Catalog.json) 是 Host 嵌入的配置源。100 份历史防守观察、角色替用规则和新手难度曲线见 [竞技场关卡说明](ArenaTower/README.md)。重新采集观察表和编辑运行时参数是两项独立操作。

游戏内邮件目录以 [Mail/catalog.json](Mail/Catalog.json) 为唯一编辑源，包含类型、发件人、受支持资源、确定性礼包和用途模板。Host直接嵌入并在加载时验证，客户端读取 `/api/mail/catalog` 的安全目录，不复制第二套发奖规则；字段、冻结与项目行动力边界见 [Mail说明](Mail/README.md)。这份JSON不经过Luban，修改后必须重新发布Host并运行Mail目录/事务回归。已投递邮件继续按冻结规格发奖。

普通装备强化的唯一编辑入口为 [Equipment/EnhanceRules.json](Equipment/EnhanceRules.json)，运行项目 Python 执行 `Tools/Config/GeneratEquiEnhan3CEA.py` 生成三张强化CSV、来源收据和服务端 `EquipmentEnhancementSource.g.cs`，`--check`只读检查输出；不手改生成文件，也不经过Luban。35格普通装备的原值/推算、75/78来源例外及金币/成功返粉边界见[装备配置](Equipment/README.md)和[强化专题](../Docs/Development/EquipmentEnhancement.md)。

配置入口为 `Config/luban.conf`；`Config/Schema/` 定义字段和引用，`Config/Tables/*.csv` 是 Luban 配表的唯一数据编辑源。新增表同时维护 schema、源表、生成校验及消费模块说明。不要手改生成 C#、二进制、客户端 JSON 快照或角色导入目录；未来改用 Excel 时，每张表仍只能保留一个权威编辑源。

## 当前源表

Foundation 的三张表由 `Schema/foundation.xml` 定义：

- `Tables/demo_ui.csv`：演示界面记录，记录 1 必须存在；停留秒数为 1–30，标题、消息与资源通过表内引用关联。
- `Tables/demo_localization.csv`：演示标题、按钮和业务状态的简体中文文本。
- `Tables/demo_assets.csv`：稳定资源地址与项目源文件路径；新增地址须与 YooAsset 收集配置一致。

CharacterLab 的两张表由 `Schema/characterlab.xml` 定义：

- `Tables/characterlab_characters.csv`：角色 ID、名称 key、显示顺序、`battleSkin` 与 `portraitSkin`。皮肤名显式配置；是否存在于对应骨骼由 Unity 资源验证和构建检查确认。
- `Tables/characterlab_messages.csv`：实验室中文界面、角色名、技能名和语音标签。文字语言与语音选择独立。

两组文案 key 都使用点分的小写名称，各段允许数字和下划线，例如 `foundation.title`、`lab.static_pose`、`character.ras.name`；生成器要求至少两个点分段。保留带参文案的格式占位符，业务代码引用稳定 key。

`Config/CharacterAssets/CatalogGenerated.json` 是角色导入器生成的资源目录与声音事件，不是手工配表源。导表把角色行和文案合入该目录，生成运行时 catalog；角色数量、ID、名称引用或必要皮肤字段不一致会失败。增加角色先按[角色资源通用规则](../Docs/Development/CharacterAssetImport.md)扩展白名单、导入已批准依赖，再补齐角色源表。导表本身不读取 `D:/sevenepic`，也不触发外服追踪。

Battle 的源表由 `Schema/battle.xml` 定义。英雄通过 `battle_heroes.csv` 的 `growthPresetId` 引用 `battle_growth_presets.csv`，并按英雄 ID 在 `battle_awakening_steps.csv` 配置觉醒。现有面板列是导表的验收锚点。其余四张为 `battle_skills.csv`、`battle_skill_effects.csv`、`battle_skill_enhancements.csv`、`battle_messages.csv`。有序效果表定义技能的阶段、操作、目标和参数。导表检查模板、觉醒序列、槽位、角色、演出、图标、文案、魂燃和强化序列。见[等级与站位](../Docs/Development/BattleGrowth.md)和[技能配表](../Docs/Development/BattleCharacterData.md)。

独立转职形态的满技能树面板增量在 [Tables/BattleSpecialties.csv](Tables/BattleSpecialties.csv) 维护。`heroId` 必须唯一且引用 `battle_heroes.csv`，成长模板仍由英雄的 `growthPresetId` 关联；`attackPercentBp`、`healthPercentBp`、`defensePercentBp` 使用万分比，`speedFlat` 是固定速度增量。未配置的英雄不叠加转职树属性。

该表经 `Schema/battle.xml` 生成 Luban 数据，再由 [SpecialtyCatalog.ps1](../Tools/Config/SpecialtyCatalog.ps1) 的 `Read-BattleSpecialties` 校验并合入 `BattleCatalog.specialties`。使用下方统一生成命令；访问器检查比较源 JSON、二进制读回、英雄引用和运行时目录。`battle_heroes.csv` 的普通成长锚点不预叠加此增量，计算顺序见[转职属性](../Docs/Development/BattleGrowth.md#独立转职形态的满树属性)。

主动程序按 `impact`、`after_hit`、`after_attack` 顺序执行。被动槽使用 `target=passive`，由规则内核按开战、自身回合结束、受击后、友军攻击后或伤害计算阶段触发。开战和回合结束只接受自身必定获得的增益；受击阶段可配置自身净化、提高行动值或反击；伤害修正通过 `impact` 的 `damage_bonus`、`defense_penetration` 或 `damage_guard` 的 `damage_reduction` 配置。触发攻击使用其被动槽的倍率、演出和冷却。条件、目标、操作和强化类型随导表和共享执行器同步扩充，文案由稳定键关联。

`turns` 在 `apply_status` 行表示持续回合数。对带 `caster_has_resource` 条件的伤害修正行，它表示最低个人资源；受击触发的同名条件使用 `turns=0`，表示个人资源至少为 1。反击概率强化用 `counter_chance_bp`，屏障倍率强化用 `barrier_bp`，两者为直接相加的万分比。额外回合及个人资源回满的魂燃分别使用 `extra_turn`、`refill_resource`。

英雄的个人资源由 `resourceKind`（`none`、`focus`、`fighting_spirit`）、`resourceMaximum`、`resourceTurnGain`、`resourceOpeningGain`、`resourceAttackedGain` 和 `resourceAttackedSpend` 配置。开战增量在首次推进回合前写入，受击增减量每次权威攻击执行一次。无个人资源的英雄使用 `none` 并将五个数值字段设为 0。主动技能使用 `resourceCost`、`resourceGain`、`resourceGainWhenBuffed`；最后一项为有增益且非夹攻时的获取值，0 表示沿用基础获取值。导表检查每个资源值都落在英雄自身上限内，并校验被动槽不填写主动获取或消耗。

## 战斗官方简中文案

当前原文取自本地官方 PC 客户端的 `pack-15-r4262`，版本清单与只读解包记录一致。来源是 `text/zhs/text.db`，觉醒与燃魂关系来自 `db/skill_player.db`，被动数值引用来自 `db/cs_player.db`。`Config/BattleText/OriginalZhs.json` 只保留项目实际使用的原文字段、来源 ID、数值引用和校验值。当前覆盖 60 名角色的 180 个技能、47 种状态及相关觉醒、燃魂和其他显示变体，共 582 条文本记录。

同一原文键有多种形态时，用已验证的 `base_skill` 和 `parent_skill` 关系定位觉醒记录，默认详情取六觉对应文本。原作百分比占位符取该觉醒形态的原始技能等级数值，技能强化继续单列。转换仅应用 TMP 颜色标签、换行和原作占位符的显示格式。追加项目说明时用独立的 `battle.skill.<id>.note`、`battle.skill.<id>.burn.note` 或 `battle.status.<kind>.note`，保持原文条目可校验。

- 用项目 Python 执行 `python Tools/Config/ImpoBatDescriptiC64F.py --check` 校验来源、表和覆盖范围。使用 `--sync` 从已记录的原文刷新 CSV，再走正常 Luban 导表。普通导表也会验证原文校验值和覆盖范围，生产构建无需原始包或 Python。
- 只有用户明确要求跟进版本或导入角色时，才从本地只读资料准备新来源。导入入口接受临时目录内的 `text.zhs.raw`、`text.zhs.json`、`skill_player.source.json`、`cs_player.source.json`，以及后两张表各自的 `*.columns.json`。文案 JSON 以原始键指向文字，数据库 JSON 以记录 ID 指向列值数组，列索引 JSON 以字段名指向从零开始的列号。确认版本和哈希后，执行 `python Tools/Config/ImpoBatDescriptiC64F.py --import-export <目录> --release <版本> --manifest-sha256 <哈希>`。保留临时源数据在 D 盘忽略目录。

## 生成和检查

在仓库根目录使用 PowerShell 7：

```powershell
pwsh -File Tools/Config/Generate.ps1 -VerifyAccessors -SyncClient
pwsh -File Tools/Config/Generate.ps1 -VerifyAccessors -CheckClient
```

`-SyncClient` 更新快照；`-CheckClient` 用于 CI 或提交前检查快照与当前源表一致，两参数不能同时使用。未配置全局 PATH 时，把 `pwsh` 替换为 `& ./.tools/powershell/pwsh.exe`。

脚本使用固定 SHA-256 的 Luban v5.1.0，以 .NET 10 运行并允许其 .NET 8 入口跨主版本启动。首次运行需要下载锁定工具。Luban 的 `.7z` 包由项目内固定版本的 7-Zip reduced console 解压，官方地址与 SHA-256 记录于 `Tools/dependencies.lock.json`；按需下载至 `.tools/7zip-<版本>/7zr.exe` 并在每次使用前校验，无需全局安装。

Luban 严格校验范围、引用和主键；脚本继续检查文案 key、非空中文文本、项目资源路径及角色导入目录一致性。输出为 `.artifacts/config/{json,bin,csharp}`。C# 入口 `AstralOath.Config.Tables` 接收按表名打开 Luban `ByteBuf` 的委托。`-VerifyAccessors` 使用固定提交的官方运行时源码，逐表比较二进制读回与本次 JSON，并检查引用与共享成长公式的面板锚点。使用 `-SyncClient` 或 `-CheckClient` 时自动运行此验证。

## 客户端快照

`-SyncClient` 同步以下生成物。FoundationDemo 与 CharacterLab 使用各自 YooAsset 包；BattleScene 和 .NET 战斗入口共享生成快照，服务端构建时嵌入同一文件。

- `demo_ui.json` → `Assets/Game/Modules/FoundationDemo/Configs/DemoConfig.json`。
- `demo_localizationkeys.json` → `Assets/Game/Modules/FoundationDemo/Configs/DemoLocalization.json`。
- `characterlab-catalog-runtime.json` → `Assets/Game/Modules/CharacterLab/Configs/Catalog.json`。
- `characterlab-localization-runtime.json` → `Assets/Game/Modules/CharacterLab/Configs/Localization.json`。

- `battle-catalog.json` → `Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json`。

源表、schema、生成器及受影响的客户端快照应在同次修改中保持一致；Unity 已有 `.meta` 保留 GUID。新增配置消费方式时同步更新本说明与模块 README。配表回归入口 `pwsh -File Tests/Content/ConfigSmoke.ps1` 在独立副本检查引用、配表变更、非法时长及错误成长面板拒绝；角色皮肤、实际资源加载和显示另按[角色实验室手册](../Docs/Development/CharacterLab.md)验收。

## 代码清单

`Config/HotUpdate/Assemblies.json` 与 `Config/HotUpdate/CharacterAssemblF8A2.json` 是两套构建配置的代码清单，不参与 Luban 生成。前者用于 Foundation 签名更新，后者用于独立 CharacterLab 离线 Windows 测试包；不能互换入口、包名或母包归档。登记和发布边界见[热更与强更构建](../Docs/Development/HotUpdate.md)。

11/28 Foundation清单新增独立热更业务程序集`AstralOath.Client.PlayerProfile`、`AstralOath.Client.ChannelChat`，由既有FoundationDemo组合并在冷启动载入；Common/Core不引用新业务。新增资源地址`profile/window`、`chat/window`、`chat/header-entry`、`common/feature-notice`由ArenaUiBuilder收集。是否可复用R37母包以实际兼容检查及Player结果为准，新增模块本身不自动要求强更。[参考和当前验证](../Docs/Development/HoProfiChReferen9C52.md)

主动技能可用 `burnPresentationId` 引用独立的原始演出图。共享效果行可指定满专注分支、额外技能、复活目标、持续伤害与恢复、生命保护和冷却免疫。角色实验室的音频 ID 与界面文案 key 独立校验。 [角色批次](../Docs/Delivery/Roster2130.md)

法济斯的反击动作使用 battle_skills.csv 的可选字段 `counterPresentationId`。留空时沿用原有反击演出选择。修改技能行为后同步生成战斗目录，并用两端共用的权威配表执行实际技能命令。[第 31–40 名角色与实测记录](../Docs/Delivery/Roster3140.md)

状态表现分支由 `alternatePresentationStatus` 和 `alternatePresentationId` 成对声明。Luban 校验模型拥有对应演出，有图主槽按实验室登记顺序逐项匹配。济纽亚使用源动作编号对应的图标。配置同步原子替换各快照，支持编译器仍映射旧文件时重新生成。[第 41–50 名角色与实测](../Docs/Delivery/Roster4150.md)

## 第 51–60 名角色配表

60 人共 180 个权威槽。角色的形态依赖可声明额外技能名称、描述、图标、模型与图地址。条件分支引用随正式目录一起验证。露娜的数值被动可省略演出图。 [配表与验收](../Docs/Delivery/Roster5160.md)

## 第 61–70 名英雄配表

隐藏追加技能复用其他槽的演出图时，原文导入从父技能的 `SKILLUSE` 找到隐藏行，并核对 `skillact`。以父技能和演出图共同标识该追加名。卡瓦朱的「火焰之息」沿用 S1 图标和 S2 的图，在战斗目录中仍只有三个可装备槽。 [效果复核](../Docs/Delivery/Roste6170EffeAudE8E0.md)

战斗快照包含 70 人、210 槽、420 阶觉醒。追击按触发次序登记实际倍率与演出。Luban 导出时检查追击顺序、被动引用的动作图与屏障参数。 [配表来源](../Docs/Delivery/Roster6170.md)

## 国际服缺失英雄首批十人接入

本批增加十名角色的成长、觉醒、技能、强化和原版简中文案。技能图标校验读取固定源sk_icon，包含跨形态复用与被动图标。见[接入记录](../Docs/Delivery/HeroReleaseBatch1.md)。


## 2026-12-04 第三批十人接入（Rules20）

技能源表新增hidden默认false；当前100人有300公开槽和2个内部S4。校验保持每人恰三公开槽，隐藏技能不能独立CD/燃魂/强化，导出18项边界均通过。Generate -VerifyAccessors -SyncClient生成访问器和快照；新增6000bp防增不静默重写旧90人的5000bp数据债务。 采用、提交和发布状态及完整证据见[第三批记录](../Docs/Delivery/HeroReleaseBatch3.md)。本批源码接入与现用试玩分开记录；未打包或切服。
## 2026-12-05 第五批十名英雄（源码与验收）

第五批已接入主干：120英雄、360公开槽及2个既有内部技能、1176效果、1796强化、720觉醒；本批增加30公开技能、83效果、150强化、60觉醒。同提交的精确源码树正式Generate已复核排序并同步JSON、二进制、C#访问器与客户端快照，目录SHA256为71c8cd80aadc90358ef3f15638b76b6334b7e953b40f950f086db42bdda36f7f。前次生成顺序失败与修正回执保留，旧110源表前缀保持。

publicPrimaryGraphs及两条永久NativeBinding拒绝回归区分原生公开图和检查图；冷却有效值统一覆盖初始化与最大冷却重置。390项目录/机制选择回归及31场景789断言已实过，主干完整门禁实际值见[第五批记录](../Docs/Delivery/HeroReleaseBatch5.md)。此处说明同提交源码，未发布Player。

## 2026-12-05 第六批十名英雄（Rules25）

新增30公开技能、87效果、150强化、60觉醒与10成长参数；严格130人导出71项通过，新操作/条件保持有限类型约束。 [完整验收与边界](../Docs/Delivery/HeroReleaseBatch6.md)。

## 技能图标源路径

`Tables/battle_skills.csv` 的 `iconAsset`、`speedUpIconAsset`、`alternateIconAsset` 仅填写原始图标文件名，例如 `sk_c1001_1.png`；可选变体未使用时留空。不要填写目录、绝对路径或中文路径。原始文件名是受 NameMap 管理的来源身份，不随项目资源重命名。

统一生成入口在读取 Luban 技能数据后补回唯一的技能 HUD 图标目录，再执行原有来源图标、变体归属和文件存在性校验。Luban JSON／二进制保留源表的短值，发布给客户端和服务端的 `BattleCatalog` 继续包含完整项目相对路径与稳定资源地址。修改后执行 `Tools/Config/Generate.ps1 -VerifyAccessors -CheckClient` 和 `Tests/Content/ConfigSmoke.ps1`；后者验证主图标、加速及状态变体的展开与非法路径拒绝。

## 可移植的外部来源身份

`SourceOrigins.json` 维护 ASCII 来源 ID 与原始目录身份的可逆映射；`relativeDirectory` 使用逐段标准 UTF-8 percent 编码。实际外部总根来自 `ASTRAL_SOURCE_ROOT` 或导入器的显式参数，不把个人工作区或主机盘符写入来源清单。`SevenEpic` 表示总根，`SevenEpicRaw`、`SevenEpicExtra/Startup` 与 `SevenEpicExtra/Online` 区分原始资源及两类附加素材；原相对源文件名、大小写、包身份、来源 SHA 与目标 GUID 保留。

来源字段可保存完整逻辑引用，或在已声明的 `sourceRoot` 下保留原有 ASCII 相对 key；不要把普通中文文案、YooAsset address、FMOD event 路径和原始 Spine／CFX／STG 内部 ID 当作主机文件路径改写。原始媒体保持只读；生成清单需通过对应工具更新，来源表示变化不能顺带改媒体、地址或 GUID。


## 战斗原文、隐藏槽与转职属性

战斗原文源 `BattleText/OriginalZhs.json` 与 `battle_messages.csv` 只保存 `battle.*`；英雄姓名由 CharacterLab 文案表及角色导入目录维护。每个技能槽使用自己的 name/description key。原生隐藏描述缺失时，仅使用导入器明确登记的来源别名，保存实际 sourceId/textId 与参数拥有者，不制造不存在的原文。

`BattleSpecialties.csv` 在攻击、生命、防御百分比和固定速度外，支持 `critChanceBp`、`effectivenessBp`、`effectResistanceBp` 三项固定万分比增量。普通成长锚点不预叠加满转职树；同一静态增量不得再写成重复被动效果。

公开被动槽可以通过内部触发程序执行攻击，但不能直接作为手动技能使用。Sol 的公开 S2 仅承载强化阶数，隐藏 S4 使用该阶数，隐藏 S5/S6 分别维护两个原生冷却门。导表只接受这条完整的有限源合同，不允许其他空程序借用该例外。
