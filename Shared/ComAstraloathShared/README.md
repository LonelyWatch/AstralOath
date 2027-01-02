# AstralOath.Shared

更新模块在验证签名后分离可选差分项。已验证的旧包可作为流式还原来源，缺失或损坏时按目标文件下载。只有完成大小与 SHA-256 核验的完整文件可以激活。共享解码器 `Runtime/Updates/BundleDelta.cs` 同时供 Unity、.NET 和 Windows PowerShell 5.1 使用，保持 C# 5 兼容。详见[分包决策](../../Docs/Architecture/Adr/BundleDelta.md)。

## 战斗规则 48

敌方分摊者阵亡计入击杀，不死目标的生命下限与命中吸血分开计算。选敌同档时使用独立的随机序列。沿原摘要恢复历史版本。[执行顺序和测试](../../Docs/Development/BattleExecution.md#规则-48-的击杀吸血和选敌)。

## 战斗规则 47

防护罩转换按目标是否为敌方英雄判定。普通竞技场使用 PvE 的自动选敌策略，仍能对英雄转换。以消费时尚存的护盾量为伤害基数，先移除对应实例，再走生命、无敌及致死保护结算。规则 46 及以前的在途战斗保留原判定。[执行顺序和测试](../../Docs/Development/BattleExecution.md#规则-47-的防护罩转换)。

## 战斗规则 45

回合初持续伤害致死后，若本轮结算已复活行动者，保留同一回合。所有复活沿用阵亡前的行动条，额外推条再行叠加。共享技能推演与战斗状态写入遵循相同规则。每名复活目标的旧状态移除事件先于复活事件，复活附带的新状态随后单独赋予。旧规则兼容与回归见[战斗执行说明](../../Docs/Development/BattleExecution.md)。

## 战斗规则 44

英雄自动施放根据当前觉醒和技能效果判断能否直接获得额外回合。符合条件的技能优先，同级仍按技能位降序。怪物与已开始的旧对局沿用原顺序。详见[战斗执行说明](../../Docs/Development/BattleExecution.md#规则-44-的额外回合选技)。

## 战斗规则 43

自动行动按可用技能和实际效果选择。群体增益、变身和精灵师的对敌技能可以在满血时使用。延长敌方冷却不再延长被动槽，已死亡的挑衅施加者不再限制目标。禁强化拦截和阵亡禁复活分别以 `BuffPrevented`、`RevivalBlocked` 区分。当前与历史对局的边界见[战斗执行说明](../../Docs/Development/BattleExecution.md#规则-43-的死亡与状态事件)。

## 战斗规则 42

额外伤害由 `ProjectAdditionalImpact` 归口，每次分别计算追加减伤、伤害上限、护盾、生命和致死保护。主击与追加不再共用一次限伤额度。同一次普通攻击的多个主伤步骤仍共用额度。结算后通过 `IsAdditionalDamage` 标识该次伤害，分摊、反射、持续伤害和普通追击不按这一标识拆分。服务端在同一条命令中算完所有结果，客户端按事件顺序播放。

[饮料的触发条件](https://epic7db.com/artifacts/reingars-special-drink)和[饮料实测](https://www.reddit.com/r/EpicSeven/comments/ckcp26/)可用于核对全体攻击后的独立伤害。[风云苏林的限伤讨论](https://www.reddit.com/r/EpicSeven/comments/jkn5qj/)提供了主击受限后仍可触发追加的案例。回归见 [BattleB09PrimitivesTests](../../Server/Tests/BattleB09PrimitivesTests.cs)、[GearBattleTests](../../Server/Tests/GearBattleTests.cs) 和 [CurseKernelTests](../../Server/Tests/CurseKernelTests.cs)。

旧规则 39 至 41 仍按旧限伤方式演算，旧回执缺少该字段时按原事件类型播放。

## 治疗事件

直接治疗、持续恢复和吸血触发后，`BattleFlowEvent.CalculatedHealing` 保留受疗加成、减疗和狂热修正后的完整治疗量。生命缺口只限制 `Amount` 和实际回血，战斗贡献仍按 `Amount` 累加。旧回放没有该字段时显示实际恢复量。禁疗不会产生恢复事件，无法强化仍按现有规则阻止增益。参见[治疗与吸血测试](../../Server/Tests/BattleHealingTests.cs)和[狂热测试](../../Server/Tests/FrenzyStatsTests.cs)。

`BattleAiPolicy` 的 `targeting.v5` 优先为正在冷却的队友使用完全重置技能。自动与快捷施放共用候选排序，排除自身和不可调整的冷却。仅在自动时保留当前没有冷却可清的技能。手动点选仍按原规则结算。

更新模块仅在显式传入当前最小母包并且尚无已激活版本时查找同一应用内旧缓存。旧签名、平台及架构、文件路径、长度和内容哈希都通过后才允许复用资源，失效文件按目标清单补齐。

手动导入与自动查找缓存分开处理。`ContentImport` 校验来源 ZIP 的清单签名、条目、平台与身份，按服务器最新清单的哈希和字节数复用可用文件，允许跨版本、跨母包和文件改名。未命中、损坏或增量包未包含的文件保持待下载，不能用 ZIP 内的旧清单激活或降级。覆盖测试见 `Tests/Content/ResourceZipTests.cs`。

## 佛里蒂丝档期神器

`ArtifactStats` 管理面板与队伍加成，`ArtifactTurns` 处理开局、回合和非攻击技能，`ArtifactAttacks` 与 `ArtifactDefense` 处理单次行动中的逐目标效果、受击和致命伤。共用战斗随机流，神器事件交给客户端显示。全体攻击按技能类型判断，不能根据剩余目标人数推断。校验见 [GearBattleTests](../../Server/Tests/GearBattleTests.cs) 与[名单及暂定系数](../../Docs/Delivery/ArtifactRoster.md)。

## 客户端资源更新

`ContentUpdater` 的下载回调只统计实际传输。可选的本地进度回调按阶段报告检查、整理和最终校验的字节数，各自从零开始。下载或导入缺失内容后，再将已核验的可复用文件复制到暂存目录。安装失败不激活暂存目录。

平台可以传入 `ContentFileDigest`，返回小写的 SHA-256 十六进制摘要。返回 `null` 时使用内置实现，任何摘要不符均按文件损坏处理。共享层无 Android 依赖。相关回归测试位于 [Tests/Content](../../Tests/Content)，平台桥接见[启动层](../../Assets/Game/Bootstrap/README.md)。

## 精灵之花抵扣

`Battle/BloomCost.cs` 与养成规则同源编译。客户端用 `Plan` 得到可覆盖的整朵数及各档消耗，服务端在事务内用 `TryPlan` 复算并检查足额。相邻档按 5 换 1，只向上抵扣，不生成中间库存。未满足需求时明细仅用于预览，不可扣款。

## 开战时的英雄技能等级

BattleUnit 和 BattleUnitSnapshot 携带按技能 ID 索引的 SkillRanks，取自该实例的开战配置。字段可缺省，旧录像与无持有实例的模板可以继续读取。技能说明使用这个快照，不回查战斗结束后可能发生改变的账号状态。

## 战斗规则 40

攻击吸血按攻击结算后的伤害汇总，计入被护盾吸收或被无敌挡下的部分。无敌仍显示零伤害且不扣盾。技能伤害被取消、纯状态、自耗和其他独立伤害不额外产生吸血。击杀溢伤不计入，分摊、伤害上限、禁疗和治疗修正仍生效。技能、套装、血玉髓和席格勒赛斯使用同一基数，伤口、击杀和复活仍判断实际生命损失。

此版本的新局固定规则 40。恢复规则 39 的存档时，按原规则只用实际生命损失吸血。副本和固定防守竞技场以服务端保存的完整摘要为准，模拟战以选禁存档中的版本和目录摘要为准。指令版本必须匹配该局。

## 战斗规则 39

英雄攻击附带的减益逐目标沿用该次攻击的命中结果，包括攻击后施加或转移的减益。闪避优先于忽略效果抗性。攻击前独立施加的封印、明确在未命中时生效的技能和单独驱散保留各自的规则。

星辰之歌和深渊王冠等神器减益独立检查免疫、触发概率和效果抗性。星辰之歌仍在单体攻击结束后、追加攻击开始前判断一次。新局拒绝规则 38 的旧指令，客户端和服务端需同步使用规则 39。

## 战斗规则 38

伤害技能沿用闪避、暴击、强击的判定顺序。命中且没有暴击时使用原有的一次强击抽样，基础概率为 30%，属性有利时额外增加 50 个百分点，达到 80%。原有的强击 1.3 倍倍率和有利属性 1.1 倍倍率分别生效。强制普通命中、强制未命中及独立伤害继续使用各自的规则。判定依据见 [Gacha.gg 命中规则](https://www.gacha.gg/epic-seven/mechanics) 与 [OurPlay 属性克制说明](https://www.ourplay.net/find/detail/156693)，均为社区资料。

新局使用规则 38。规则 37 的旧指令不得续算，已录制的历史行动通过回放读取器核对版本和冻结目录后播放。守护用例见 `Server/Tests/BattleSkillResolverTests.cs`，覆盖 2999／3000、7999／8000 边界、抽样次数、优先级、倍率及旧指令拒绝。

## 战斗规则 37

海边的维尔罗娜按一次攻击的受击角色数计算专注，无敌或全额护盾保护的目标同样计数。单体攻击结束后先处理星辰之歌，再结算后续追加。精灵师优先判定无条件赋予全体无敌的群攻三技能。自动策略 targeting.v4 还会在幸存者满血时识别可用的群体复活，细则见[战斗执行](../../Docs/Development/BattleExecution.md)。

## 波次与施放资源

普通波次清空敌人才结束。标有 `IsBoss` 且配置了 `MonsterRank.Boss` 的波次，在配置的全部首领死亡后进入下一波或结算。存活的随从不再获得新回合，也不额外记作击杀。配置无首领时仍按普通波处理。回归见 `BattleWaveTests`。

`BattleSkillResolver` 先扣施放成本，再在技能效果前结算固定专注力与斗志。受击、闪避等条件效果由各自事件触发。海边的维尔罗娜仅因施放技能达到满专注力时不会自行追加攻击，受击触发后的消耗在追加攻击命中前完成。

## 自动选敌

`BattleAiPolicy` 先处理强制目标和可选性。规则 48 的副本怪物单攻优先考虑非无敌目标，再按属性优势、中性、属性劣势挑选最优组。组内抽取时，前排 1 号位有两份权重，其余各一份。生命比例不参与这次抽取。全体合法目标都无敌时仍比较属性。规则 47 保留旧的无属性筛选方式。

英雄、双目标和全体攻击沿用无敌状态、属性优势、剩余生命比例、属性劣势的排序。规则 48 的同档目标等概率抽取。恢复早期副本时传入 `legacyDungeonTargeting: true`，沿用仅对最优并列目标加权的规则。依据和边界见[战斗执行](../../Docs/Development/BattleExecution.md#本地自动决策与快捷施放)。

## 自动战斗的辅助技能目标

BattleAiPolicy 根据全队的异常状态和生命比例决定是否优先辅助，再按同一个 ChooseTarget 规则取得技能的合法主目标。塔玛林尔 S3 即使为队友净化，主目标也必须为施法者。自动行动和手动选技共用此限制。

## 资源副本快照

RulesVersion 29 沿既有纯C#内核建立玩家持有英雄对配置怪物的连续PvE战斗，保留原阵位、成长、装备及明确的 MonsterDefinition／MonsterRank 身份。原怪物通过 `BattleMonsterCatalog` 注册定义、技能、效果、召唤模板与数值锚点；不把英雄或重命名的Slime当成其他怪物。网络、数据库、Unity资源及动画时钟仍在共享层外。

- `BattlePreviewFactory.CreateOwnedEncounter(..., monsters, waves)` 接受冻结目录及有序 `BattleWaveDefinition`，首波必须与入场敌阵一致，波次和单位身份在整场内唯一。只允许有界PvE波次，不能用波次参数改变PvP模式。
- `BattleMonsterCatalog(Data)` 严格校验并深拷贝程序和数值；`Export()` 返回可独立保存的副本，`GetDefinition()`／`CreateSummon()` 按该份冻结目录解析。宿主保存完整目录、波次、种子及规则版本，重建历史战斗不能读取当前热改表；AI也须使用同一目录。目录本身不负责读数据库或发放奖励。
- `BattleSnapshot.Wave` 与 `WaveStarted` 显式给出当前波、总波和新敌阵；`UnitAdded` 携带完整新增单位快照。`BattleChange.SpawnMonster(...)` 仅提交变更，由Match分配同侧可用槽和确定性实例ID；`requiresDefeatedSlot` 可限制只能复用尸位，满位时不新增。调用者不能直接改Match集合或在表现层补出权威单位。

清空中间波只切换敌阵，继续持有同一英雄状态、魂与贡献，不回满生命或重建冷却；正常回合结算仍照常执行。最后一波结束才进入最终胜负，换波不提前发最终BattleEnded。表现、回放与投影消费同一事件序列，服务端负责开场扣费及终局事务；播放跑动、首领提示或CLEAR不会推进权威状态。

波次边界将存活我方的有回合强化／弱化持续时间各减1，不额外运行DoT、持续治疗或CD回合结算；清波额外回合不继承，行动条按整场种子及新波次重新生成。随后重触该波开场技能和明确每战触发的神器，首战限定灵魂／永久面板加成及初始最大CD不重复初始化。固有成长、次数护盾等计数保持；CriticalCharge按原99回合计时减1，叠层强度与99层上限保持。新增波次行为须由相同规则版本的客户端、服务端与回放归档共同承载，不能只替换一端。


## 内容完整校验

`ContentUpdater` 仍在每次读取已安装发行时核对固定 RSA 签名、协议和 schema、路径与完整目录树、每个文件的长度和 SHA-256。Windows 的大文件摘要经系统 `bcrypt.dll` 的 SHA256 流式计算，避免 Unity Mono 的托管摘要成为启动瓶颈；其他平台保留 `IncrementalHash`。每个摘要调用单独拥有并释放算法及哈希句柄，每 64 KiB 检查取消，原生失败直接失败，不把未算完的数据当作可信文件。没有用修改时间、文件大小或上次通过记录跳过摘要。

此实现不改变清单格式、签名算法、下载续传或损坏修复策略，也不更换玩家的当前／历史表现身份。Unity 共享程序集属于稳定 AOT 输入，必须随对应新母包验收；服务端同源编译继续使用相同摘要结果。

## 转职属性与技能规则

`HeroSpecialtyStats` 表示独立转职形态的满技能树面板增量，由 `BattleCatalogData.specialties` 按英雄 ID 载入 `HeroDefinition.SpecialtyStats`。创建英雄时，`BattleUnit.CreateHero` 将该值传给 `HeroStatCalculator.Calculate`；无 profile 时沿用普通成长公式。百分比增量与觉醒百分比共用未觉醒基础值，固定值随后相加，不能对已含满树的面板再次叠加。客户端展示也应使用同一 profile。[配表与计算顺序](../../Docs/Development/BattleGrowth.md#独立转职形态的满树属性)

- `one_other_ally` 仅允许选择其他存活已部署友军；没有合法目标时技能不可用。烈火汀果 S3 的指令、AI 和客户端预览均须保持这一口径。
- `team_all_fire` 检查施法者一侧全部已部署角色，包含阵亡角色。吉祥物海兹队伍中已阵亡的非火角色仍会使条件不成立；治疗对象仍限存活角色。
- PvP 中 仆人克萝爱 的 `additional_damage_reduction` 独立降低英雄来源的额外伤害。`Frostbite` 不绕过这项减免，减免前额外伤害为 200 时，50% 减免后为 100；霜冻既有的普通减伤与分摊绕过规则保持。
- `Lovely` 是有持续回合的专属状态，走 `IsExclusiveTimedStatus` 分类，不参与普通强化的驱散、增减回合和计数；状态自身仍按专属持续回合更新。

这些规则由共享内核结算，Unity 演出回调不改变权威结果。[技能配表口径](../../Docs/Development/BattleCharacterData.md#目标条件与专属状态)

## 2026-12-05 回放目录短暂占用修复

前向安装、回放晋升和清理遇到Windows目录租约（低码5/32/33）时沿既有1秒/最多50毫秒间隔有界重试，每次重验路径；前向操作响应取消，rollback/cleanup独立完成自己的有界恢复。非Windows及其它异常不吞；签名、哈希、权威内容和提交顺序不改。超过预算仍失败的清理可继续抛IO异常，不能承诺所有永久错误均保留原异常。

本轮精确UI树实际复现两条旧Archive错误，随后纳入固定0d2最小四文件修复和受控Win32租约回归。工作区保留先前路径防护/原子替换改动，索引只纳纯租约修复，不把旧工作区整个提交。当前Main组合ArchiveFetchTests实际24/24零跳过；纯提交树结果在本轮验收单独记录。[行为、版本和结果](../../Docs/Delivery/CommerceSpectate.md)

状态指针和CodeBootJournal两处File.Replace经同目录/大小/双文件SHA身份核验的StateFileReplace统一执行。仅Windows1175在1秒预算内重试，取消与重试前后都核原文件身份；不以删除目标后Move降级原子性。新ContentPathGuard仅作为必要的独立guard依赖纳入，旧Bootstrap/ReadHint/ArchiveCopy相关接线继续保留工作区，不随此最小修复整体提交。原15例回归与新精确树结果分开记录。

状态替换来源另有历史有效RED12项（6通过/6失败）及随后15/15 helper策略回归；不把历史15外推当前纯组合。当前PureContent451已完整通过；Run5一例线程池calls1vs3时序断言促成仅测试修订，最终Run7十三门已通过，Server内State15/15；真MySQLB2002/2002已实过，首次Mail503未定位。旧59 hold中仅3个Archive与5个State必要源移出，余51保留工作区；旧guard/Bootstrap/ReadHint等接线不整体夹带。


当前精确树Run7已全过，State15/15来自同一Server TRX；此前两例只修受控mutation/cancel测试因果时序，产品不变。Content完整exit0；上述真实MySQL首次Mail503未定位、B复跑未再现分开保留。

回放内容增加 `ReplayArchiveInfo` 与 `ReplayArchiveCheck`：身份、同母包约束和归档版本必须与已验签清单绑定，校验后再次读取身份仍须匹配，不能利用替换身份文件绕过签名。归档安装不改变主 `active-release` 指针；失败、取消、离线缓存及跨源重定向的实际验证见[本轮记录](../../Docs/Delivery/EntryUiReview.md)。纯 Battle 继续不依赖 Unity、网络或数据库。

持有英雄的战斗输入包含实例的觉醒步数和各技能已强化等级。创建对局时按参战单位及技能查找强化，双方持有相同英雄时可有不同的加点。三阶技能变化按各英雄的原始效果表分支，露娜的大招击杀在觉醒前后均额外获得 5 点灵魂，三觉单独改变属性判定。[战斗配表](../../Config/Tables/battle_skill_effects.csv)

竞技场建局可向 `BattleCatalogData.CreateOwnedDuel` 传入已保存的己方位置。只布置实际参战角色，并保留阵型中间的空位。省略该参数的既有调用按原顺序入场。战斗指令与回放使用冻结后的阵位。

`BattlePreviewFactory.CreateOwnedDuel` 接受两侧独立的一至四名成长英雄，并将各自冻结的等级、装备和神器带入同一战斗规则。固定防守竞技场早期可一人守关，玩家可部署更多角色。

`CombatPowerCalculator.Calculate`接收已且仅一次包含装备/套装/神器攻血的最终永久面板、真实神器星级/实例等级及显式技能/专武/转职系数。规则ID为`combat-power.project-v1.historical-p1.source-r4262-artifact.owned-progress-zero`，采用历史P1与已核33条神器原表，decimal最后floor；47项纯回归通过。当前项目尚无技能强化/专武/转职进度，Home显式传0，不猜模板进度。未知神器不能用确认未穿的(0,0)代替。这是明示项目CP，不称2026原版绝对CP还原；详细来源与边界见[专题](../../Docs/Development/CombatPower.md)。

`BattleFlowEvent.CooldownReduction` 是技能效果实际扣除的冷却回合数，`Amount` 继续表示扣除后的剩余值。常规回合递减及设置技能冷却时，前者为零。塔玛林尔在偶像状态下可见的技能由 `BattleSkillResolver.IsSkillVisibleInForm` 判定，战斗命令校验和客户端技能栏共用此规则。[行为和样例](../../Docs/Delivery/BattleFollowup.md)

反击动作通过已有可空 `StatusKind` 区分反击状态与被动、闪避或神器来源。来源取自本次触发的权威分支，客户端可据此选择效果词图标。[反击与回放约定](../../Docs/Delivery/BattleActionRecovery.md)

`Runtime/Battle` 是客户端模拟战与服务端共用的纯 C# 战斗内核。服务端的 `BattleMatch.Submit` 校验回合、选定目标和魂力，再由 `BattleSkillResolver` 按正式配表生成事件。战斗种子控制命中、抗性、协攻及随机技能分支。角色表现消费已选定的表现图和事件。

规则版本 17 支持 70 名英雄。按结算时的防御状态和在场亚乌利斯计算防御，受击者的烧伤、出血也读取穿透抗性，自身防御加伤读取施法者的有效防御。进战时保留怪物品阶。冻伤阻止受到的伤害降低及分配，破裂在每次攻击的普通伤害之后逐名结算。璐璐卡「复仇的波动」叠加的攻击加成保存在角色状态快照中，同场技能与重连续接读取同一状态。 [效果复核](../../Docs/Delivery/Roste6170EffeAudE8E0.md)

持有英雄试战和英雄面板共用 `EquipmentStatCalculator`。六个部位的主副词条使用整数，`attackPct`、`healthPct`、`defensePct` 及概率属性以万分比计。装备先将同一百分比词条相加，乘成长、觉醒后的对应裸属性，向下取整，再加入固定数值。速度四件提高裸速度 25%，暴击每两件提高 1200 万分点。神器的固定攻击与生命在装备结算后加入。裸速 100 搭配速度四件与速度 +40，结果为 165。这里的取整顺序为项目首期规则。战斗内的效果上限仍在各自的结算步骤判定。

持有试战在玩家库存事务中批量读取所选英雄实例的六槽主副词条。入场即固定双方实际面板，房间续接沿用场内快照。持有试战的内容哈希由战斗目录、神器目录、训练装备目录以及公式版本 `equipment.stats.v1` 共同构成。统一面板模拟战沿用模板成长。[实施方案与适用范围](../../Docs/Plans/EquipmentSystem.md)

配置入口及测试见 [Config](../../Config/README.md)、[战斗执行](../../Docs/Development/BattleExecution.md) 与[第 61–70 位角色机制](../../Docs/Delivery/Roster6170Skills.md)。

## 战斗贡献统计

竞技场和模拟战在 `BattleMatch` 生成权威事件时累计每名角色的 `BattleContribution`。输出与承伤均取实际扣除的生命，治疗取实际回复的生命，击杀归属于造成敌人死亡的事件来源。增益和减益分别计入成功施加的状态，复活按成功的复活事件计数。首次行动记录首个 TurnStarted 的回合号。初始 AI 操作、持续伤害和回合末效果沿用同一计数路径，快照按值复制累计量；重连到最新游标也能直接显示整局数据。[实战统计定义及画面](../../Assets/Game/Modules/BattleScene/README.md)

## 单件装备分数

角色战斗力CP的历史P1/P2、万分比换算、神器/技能系数、原包校核和三个数值复算见[专题](../../Docs/Development/CombatPower.md)。Shared现有文首明示版本的项目计算器，未来账号技能/专属装备/转职输入仍待接入；不要以单件装备分数替代整只英雄CP，也不要以历史样本复算通过宣称当前原作精度一致。

`EquipmentScoreCalculator.Calculate` 接受单件装备，或一条主属性和至多四条副属性。每条数值按主、副分别加权，合计后向下取整。使用装备当前的词条数值即可，穿戴者、已激活的套装、装备等级和强化等级均无需另加分。内部整数计算保留十万分之一分；协议中 1300 万分点等于界面 13%。

下列系数以界面显示的一个数值单位或一个百分点为单位，顺序为主属性／副属性。

- 固定攻击为 0.0498／0.0972，固定生命为 0.0093／0.02，固定防御为 0.0844／0.135。
- 速度为 0.588／2，暴击率为 0.435／1.6，暴击伤害为 0.375／1.14。
- 百分比攻击、防御、生命、效果命中和效果抗性均为 0.4／1。

系数核于 Epic7Tools 计算器公开数据的 `weights` 节点，2026-11-21 本机存证 SHA-256 为 `cf5a5f44d9f271f904c2403d015f9fecca44e9d0814c8e519f51aef1b6be52cb`。本机固定包 `pack-15-r4262` 确有 `db/equipment_score.db`，SHA-256 为 `19a10618099f047e1e6d973a0ad5e3441ca9b3798fcf8e7cabdee393bc369382`，此次仅核对原始文件身份，未解读其中逐行数据。[计算器作者的数据](https://epic7tools.dev/tools/gear-evaluator/data.json) · [作者的系数说明](https://epic7tools.dev/guides/keep-or-sell-gear/)

两段国服录像中的六件装备纳入服务端纯 C# 回归。11 月 21 日 01:34 左栏为 13 × 0.4 + 8 + 8 + 4 × 2 + 8 = 37.2，界面显示 37。中栏为 60 × 0.4 + 8 + 6 + 68 × 0.135 + 21 × 1.6 = 80.78，显示 80。11 月 21 日 00:56 的戒指为 100，03:48 的武器为 29，04:36 的铠甲为 27。11 月 17 日 00:45.850 的鞋子为 95。上述两段录屏的客户端版本与播放倍速未确认。训练头盔 80 生命、零副词条得到 0 分，页面应显示这个数值。[对应原帧](../../Docs/Development/EquipmentUiReference.md) · [回归样本](../../Server/Tests/EquipmentScoreCalculatorTests.cs)
## 初始十名英雄的第三阶觉醒

第三阶按英雄自身觉醒阶段决定技能的目标、持续时间、驱散概率、附加状态或伤害。拉斯 S1 的 75% 驱散、安洁莉卡 S2 的额外治疗目标分别从第三阶起生效。按原始资源 `pack-15-r4262` 的觉醒前后技能说明逐项检查；数据源和共享解析器在双方游戏模式使用同一路径。[战斗效果表](../../Config/Tables/battle_skill_effects.csv) · [十位英雄分支回归](../../Server/Tests/BattleEarlyAwakeningTests.cs)

## 国际服缺失英雄首批十人接入

规则版本18接入缺失名单首批十人，补死亡后复活、专注、闪避光环、失血面板、独立生命消耗及同一次群攻光环快照。死亡后立即复活仍保留已经发生的击杀。服务端与客户端按同源规则同步使用。见[接入记录](../../Docs/Delivery/HeroReleaseBatch1.md)。

## 第二批十人规则接入（RulesVersion 19）

第二批十人使用RulesVersion 19：HP比例同步独立于额外治疗且不受禁疗阻挡；同次AoE同时暴击肯恩本人/队友时只触发强化反击一次；幻泰死亡攻防层在整次攻击完成后应用；Phantom与隐身同优先级，保留挑衅先行。四项来自用户直接裁定，权威保持纯C#。最终隔离MySQL全套984/984，旧476属于版本18快照；Native图形测试不能替代规则或部署验收。采用状态及表现边界见第二批交付记录。


## 2026-12-04 第三批十人接入（Rules20）

第三批增加暴击反伤含盾封顶、Escort40%、受击叠防/四次受击、闪避减CD及本人回合隐藏追击。费莉丝隐藏层/计数常驻，并在真实死亡当下清零，原其他状态政策不顺带变更；Sven成本先扣当前HP，觉醒源清空后无此成本。Shared保持纯C#，规则版本20。 采用、提交和发布状态及完整证据见[第三批记录](../../Docs/Delivery/HeroReleaseBatch3.md)。本批源码接入与现用试玩分开记录；未打包或切服。


## 2026-12-05 模拟战狂热规则23

新增不可变狂热阶段、快照及纯C#运算，BattleMatch按已完成角色行动机会计数；反击/夹攻不计，额外/跳过/回合开始死亡各计一次。攻击、效果命中、最大生命、治疗及新护盾按冻结阶段处理，普通未传profile的战斗关闭。RulesVersion为23，保留已提交第四批PvP模式与伤口顺序。配置原表事实和项目计数/运算策略分列于Config/ArenaFrenzy/README.md。

实际命令与原始TRX：`.artifacts/FrenzyReview/MinimalCommit/RunServer.ps1`、`Results/PureRule23.trx`；固定HEAD输入、候选SHA及依赖边界见同目录`Paths.json`、`ServerTreeManifest.json`。仅隔离MySQL验收，不触玩家库，未打包或部署。
## 2026-12-05 第五批十名英雄（源码与验收）

第五批规则24已按Main23+B05的方法级增量接入主干，保留Mode、隐藏技能及frenzy/mode尾参。半血/减益事实与整攻减疗快照在嵌套施法后恢复，直接和持续治疗先减疗、再应用一次狂热、最后受缺血上限约束；投影与权威一致。初始化与max_cooldowns共用有效最大冷却，计入觉醒与强化。

冷却/目录/机制选择集390/390和独立合并31场景789断言实际通过，686项公开API无差异。主干无数据库服务端1851通过、116数据库项跳过、0失败，完整MySQL和Foundation实际结果见[第五批记录](../../Docs/Delivery/HeroReleaseBatch5.md)。这是同提交源码验收，未发布Player。

## 2026-12-05 第六批十名英雄（Rules25）

规则25补齐隐藏强化、睡眠追加伤害、动态属性和状态原施加者。Windows短暂共享占用在归档事务边界有界重试，前向尊重取消，不跳过信任校验；持续清理失败仍属未拓展的旧异常边界。 [完整验收与边界](../../Docs/Delivery/HeroReleaseBatch6.md)。

## 2026-12-05 内容61最小母包与回放路径边界

2026-12-06 整理回放验证时，`ContentStorage` 的叶段链接检查共用 `ContentPathGuard.RejectLink`，保留既有拒绝和缺失路径处理。`ReplayBoundsTests` 补被链接目录树、断链和提示边界，`ArchiveFetchTests` 补下载各自有段检查、锁等待取消、失败后重试和 RSA 所有权。定向 .NET 实际 83 项通过、零跳过，完整 Content console 退出 0。回放运行层仍由对应 AOT 母包提供，本轮只复验 .NET 内容与下载行为。命令和回执见 `.artifacts/UnstagedCleanup/RunServerChecks.ps1` 与 `ServerResults/ServerPure.trx`。

ContentRelease/ReplayArchiveInfo携带原始存储边界，ReadHint不再接受任意文件路径。ReadVerified、Fetch与Copy复用ContentPathGuard，自有根与内部链接/逃逸仍拒，根外OS安装父目录不纳入拒绝范围；目录租约重试、取消、RSA/SHA与同源要求保持。有效RED2为16项5失败，修后新旧45/45、Content console和完整无DB2502项（2372通过/130条件跳过）通过。新母包尚待完成签名及Player验收。见[记录](../../Docs/Delivery/WindowsR61.md)。
## 战斗回放跨母包读取

历史档案用原签名、已记录的 archiveId、平台／架构和表现合同校验。相同回放表现合同允许来自较早母包，当前运行包的安装与启动仍要求匹配其母包。历史只读路径把档案清单绑定到 `ReplayArchive` 目录，复制资源时再次检查字节。详见 [战斗回放 ADR](../../Docs/Architecture/Adr/BattleReplay.md)。
同批战斗归档 ID 可由 Windows 和 Android 共享。历史回放下载器识别母包固定的 `/Windows/manifest.json`、`/AndroidEtc2/manifest.json` 和 `/AndroidAstc/manifest.json`，从对应平台的 `archives/<归档 ID>/` 目录读取签名内容。其他清单地址沿用站点根目录下的 `archives/<归档 ID>/`。战斗记录不提供下载地址，回放仍校验已签名的归档 ID、平台、架构与表现合同。部署目录见[游戏服资源分发](../../Server/Host/Content/README.md)。

历史回放下载器允许宿主注入可用磁盘空间查询。查询针对当前已创建的归档暂存目录，签名及清单检查仍与启动内容安装共用。空间不足时在传输载荷前拒绝，已验签的缓存命中时无需重新查询空间或下载。


## 转职属性与内部触发程序

`HeroSpecialtyStats` 保留原四参构造，并提供带暴击率、效果命中、效果抗性固定增量的重载。旧 profile 对新增字段按零处理。`HeroStatCalculator` 在相同口径的基础、觉醒、转职层计算属性，不由 UI 或动画叠加。

公开槽和内部触发槽共同组成英雄的权威程序。内部槽不能手动选中，独立冷却按实际触发槽保存；需要继承公开槽强化时通过显式的 rank 来源关联。共享 Battle 仍是无 Unity、网络及数据库依赖的纯 C#，服务端与客户端使用同一版本规则与目录。
