# 副本服务端

## 神器强化石与双倍金币

[迁移 105](../Foundation/Migrations/105ArtifactGold.sql) 在原有七类目录上追加八个神器强化石关卡和独立敌阵，按原值加倍每档金币。迁移保留玩家进度、原敌方数值和其他副本配置。当前默认目录共有八类、64 关、116 个敌人模板和 152 波。见[掉落与成本](../../../Config/Dungeons/README.md)。

版本切换前已开战、切换后才获胜的金币局，按冻结的基础金币翻倍后再叠加既有增益。该次结算写入 `goldAdjusted`，避免[补偿工具](../../Ops/README.md)重复计算。切换前已发奖的场次以实际入账回执计算。启动和迁移均不会发补偿。

新局使用战斗规则 48，怪物仍不受护盾转换影响。服务端保留规则 39～47 对应的摘要和选敌策略，旧局按原规则执行。

规则 47 的 `targeting.v5.dungeon.weighted.v1` 调整英雄的完全重置选人，怪物的前排加权不变。恢复存档仍要求战斗目录和原规则摘要匹配，v4、v3 的自动行动按各自历史策略生成。

[迁移 107](../Foundation/Migrations/107ReforgeChance.sql) 只更新装备本难度 6、7 的旧默认奖励。`chanceRewards` 在列表与详情中给出材料编号、每次命中数量、万分比概率。第 6 关 20% 获得 3 颗星辉熔晶，第 7 关 30% 获得 4 颗。饰品本沿用各服原配置。见[掉落配置](../../../Config/Dungeons/README.md)。

普通挑战在开局事务内独立抽取一次并冻结，只在胜利时发放。扫荡按场独立抽取后汇总，未命中时没有该材料条目，重试直接返回原收据。此判定不消耗战斗或装备随机序列，不改变件数、套装、品质和入库校验。回归见[概率边界](../../Tests/DungeonTests.cs)和[旧库迁移及重复请求](../../Tests/DungeonSweepTests.cs)。

自战斗规则 44 起，英雄自动选技优先考虑能直接获得额外回合的技能。规则 43 的存档保留原顺序，副本怪物选技不变。规则 40、41 的存档继续匹配各自的完整摘要和原限伤方式。服务端恢复存档时同时识别规则 39 的站位选敌版本与此前的属性选敌版本，沿用原局吸血和选敌规则。战斗、装备、怪物、神器目录仍需匹配，客户端提交的版本和摘要必须与原局一致。

## 入门与正式关

[094](../Foundation/Migrations/094DungeonRewards.sql) 只更新默认区服中仍与旧默认值相等的 13 组低阶材料奖励。按关卡 ID 匹配，保留排序、运营改值、账号经验和消耗。重跑不会再次递增版本。入门每场仍给 1 个基础材料，难度 1 给 2 个，难度 2 给 3 个，详见[产出表](../../../Config/Dungeons/README.md)。新开实战和扫荡取同一目录，已开始的战斗沿用开场快照。

## 扫荡解锁

账号能进入该关后，首次实战胜利即永久解锁该关扫荡，无额外等级要求。进度按玩家、区服和关卡保存，各难度分别通关。多波副本以整场最终胜利为准。失败、平局、放弃、重新挑战或另开一局只影响连胜统计，已取得的扫荡资格保留。

同一玩家在同一区服另开一场副本实战时，服务端在新开局的扣费事务中将所有未结算旧局标为放弃。无论下一场是否同关，都只清旧局所属关卡的连胜。旧局不发奖励、不返体，迟到指令和重发旧开局请求会收到 `409 dungeon_abandoned`，原有私有指令仍保留。开局校验或扣费失败时不会中断旧局。

暂停、断线后继续原局、重发相同开局请求或指令、重读奖励、扫荡均不清连胜。正常结算后去其他关卡也保留原关进度。

[097 迁移](../Foundation/Migrations/097DungeonSweep.sql) 按副本实战记录中 `outcome=1 AND abandoned=0` 的关卡回填永久资格，包括曾首通后连胜归零的玩家。迁移保留已有资格、连胜统计和扫荡回执，可重复执行。旧服停止写入后按序迁移，再使用新服。[扫荡回归](../../Tests/DungeonSweepTests.cs) 覆盖首次获胜、先放弃后获胜、跨关隔离、旧进度升级及并发重试。

## 精灵首领与高阶副本

[092 迁移](../Foundation/Migrations/092DungeonBoss.sql) 在同一条语句中升级 `undying-memory` 的怪物目录和敌阵。仅升级旧目录和旧编排一致的实例。按模板 ID 连接并逐属性比较旧默认值，保留运营调过的属性值和模板顺序。目录版本首次命中时递增一次，重试无变化。自定义编排或怪物目录需要单独核对。迁移后检查 16 个怪物定义、56 关合计 133 波，末波五类精灵。切换时需同步发布能表现四个新首领的资源。旧战斗沿用冻结快照。

波数由[关卡编排](../../../Config/Dungeons/README.md#逐关怪物强度)生成，以关卡的解锁门槛为准。40 级以下开放的关卡保留两波，从 40 级起开放的关卡增加一批守卫。战斗中使用 `wave.isBoss` 判断首领波。战斗结束后统一发奖，增加波次不会增加费用、经验和掉落。

[096 迁移](../Foundation/Migrations/096DungeonStats.sql)在保留 092 首领、守卫及波次的情况下，撤销当时八项属性的 20% 增幅。按模板 ID 和 `normal` 召唤锚点等级逐字段恢复默认值，另行调整的属性仍保留运营配置。服务端直接使用表中整数，新局载入后冻结。恢复旧局使用原快照。经验沿用 091，材料产出沿用 094。

## 副本账号经验

[091 迁移](../Foundation/Migrations/091DungeonXp.sql) 仅调整 `undying-memory` 的关卡账号经验。按关卡 ID 和旧默认经验匹配，保留自定义值与关卡顺序。实际发生变化时，目录版本递增一次。已开战的尝试沿用开场快照，新开场与新扫荡使用更新后的[单场经验](../../../Config/Dungeons/README.md)。列表版本过期时请重新获取目录。已有账号等级与经验不回算。

## 入门副本

应用 [080 迁移](../Foundation/Migrations/080DungeonStarter.sql) 后，七类目录各自从账号 1 级开放「入门」。服务端按类别及难度排序，`difficulty=0` 的独立 ID 排在原难度 1 之前。首通和扫荡仍以关卡 ID 为键，回放及旧奖励读取原快照。

[实战用例](../../Tests/DungeonBalanceTests.cs) 用 1 级无装备无神器拉斯逐类挑战，另用首发三人加一名三星输出，按固定样本选取入门掉落、优先速度套并消耗基础强化石，在原装备难度 1 检查培养后的衔接。[接口用例](../../Tests/DungeonHttpTests.cs) 检查同一迁移重复执行、新账号七类掉落、强化、穿戴和原有进度。

新发的[每日任务邮件](../Mail/README.md#每日任务奖励)不再提供战斗金币增益。对旧邮件发放的增益，普通胜利和扫荡在 `DungeonStore.Grant` 使用数据库的 UTC 结算时间判断是否有效。有效时，金币增加本次结算基础金币的 10%，不足 1 枚的部分舍去。扫荡按本次合计金币计算。增益不改变其他奖励，过期或重试都不会改动已保存的结算收据。见[结算回归](../../Tests/DailyGoldTests.cs)。

怪物战斗由 `DungeonBattle.Create` 将冻结战斗种子交给共享 AI。普通单攻先遵循挑衅和目标可选性，有非无敌目标时避开无敌单位。规则 48 再按克制、中性、被克制依次选取第一组有人的目标。在该组内按站位抽取，前排 1 号位权重为 2，其余每人 1。四人优先级相同时分别为 40%、20%、20%、20%。前排不在候选中时剩余站位等概率。这里不比较剩余生命比例。规则 47 的怪物单攻仍跳过属性比较。群攻、治疗和英雄对战沿用原逻辑。

新局摘要使用 `BattleAiPolicy.DungeonTargetingVersion`。恢复时只接受本局保存的摘要，上一版在其他规则和资源摘要一致时仍走原选敌策略。相同战斗种子、指令序号和站位可重现目标，已保存的回放仍读取原始事件。

独立的八类副本、每类八档难度入口。副本不借用竞技场旗帜或首通公式；玩家使用真实库存编队，权威技能指令走共享 Battle 和现有 `BattlePreviewRoom`，敌方用现有技能 AI，模式固定 PvE。敌阵按配置的连续波次推进，怪物定义与技能来自独立 `BattleMonsterCatalog`，不会插入库存英雄表。项目关卡的数值和敌阵编排由项目配表定义；不能把它们称为原作未取得的波次表或怪物属性公式。

## 配置与导入边界

作者源是 `Config/Dungeons/Catalog.json`、`Enemies.json` 与独立怪物目录；源码已注册服务、HTTP及嵌入资源，数据库 `dungeon_config` 以 `realm_id` 为主键，`revision/catalog/enemies/monsters` 同一行原子更新。`monsters` 保存完整 `BattleMonsterCatalog.Data`（含召唤属性锚点），列表和全新开场每次重新读当前行，不用嵌入文件或进程级目录缓存作产品数值默认。运营改表无需重启；未知程序、条件或状态在构造目录时严格拒绝。幂等开场重试先按本人／区服请求身份读取原尝试；已开场战斗的读取、指令、结果和放弃只用冻结数据，即使当前配置被删或误配也可继续。新开场和列表仍对缺失／非法配置拒绝。

`DungeonCatalog.Parse(string)` 做 schema 1、64 关／等级门槛、正数资源、现有库存身份、整万概率、合法部位／套装的运行时语义校验。迁移前兼容七类 56 关。每类包含入门和难度 1..7，各自的难度编号须完整且唯一，各难度解锁门槛递增、1..10000；关卡 ID 是独立唯一 ASCII 身份，不从门槛生成。运营把 `equipment_10` 解锁等级调成 8 时保留原 ID，历史记录不随之重命名；实际账号上限仍由现有 Rank 表决定。它不读取作者 `references`，不拿 `provenance` 的产品文件全 SHA 当实时运行约束；作者工具的来源核查与运行时语义分别负责不同事情。正数运营奖励／经验、体力和有效权重可按同版本 schema 调整；已有尝试始终使用自己的冻结数据。

`DungeonBattle.ParseEnemies(string, BattleMonsterCatalog)` 接受显式波次源 `{schema:2,definitions:[...],templates:[...],formations:[{id,waves:[{id,isBoss,units:[{slot,definitionRef,templateRef}]}]}]}`。每场 1–10 波，波次 ID 唯一，波内 1–4 个敌人。definition 显式给出 `id/definitionId/nameKey/formId/presentationId/element/skillIds`，并与本次同区服配置行解析的目录逐字段核对；无显式参数时的 `AstralOath.MonsterCatalog` 嵌入值仅用于源验证和测试，不作为正常开场的配置回退。不能从图名或英雄 ID 推造怪物。template 显式给出 `id/level/rank/stats`，rank 精确为 Normal/Elite/Boss，stats 是现有 BattleStats 的八个整数字段，无额外夹击率字段。schema 1 单波格式与 `preview.slime` 仅供已有预览和显式隔离回归数据使用，不作为真实怪物缺失时的产品回退。

所有定义和模板（包括未引用项）均校验；ID 必须唯一、引用存在。每组 1..4 敌人，位置严格为 1..N，不自动补空或重排。新怪物模板等级为 1..120，旧战斗恢复时保留开场冻结的等级。其他数值防护范围为攻击／防御 0..1000000，生命 1..1000000000，速度 1..10000，暴击率 0..10000，暴伤／效命／效抗 0..1000000；这些是输入防护，不是平衡推荐。解析后单位尾部 `monster` 包含完整解析后的身份、技能、模板、等级、rank 和 stats，写入尝试后不再按最新 ref 补数。`Create` 用 `BattleUnit.CreateMonster` 和 `BattlePreviewFactory.CreateOwnedEncounter`，怪物 AI 的技能也走真实指令路径。

旧英雄敌阵仅保留为回归兼容：unit 的 `heroId/level/stars/awakenings/artifactId/artifactLevel/equipment/skillRanks` 必须显式且按现有目录校验。没有怪物引用或解析失败时不会退回英雄、`DefaultHeroIds` 或旧预览 Slime；一组敌阵不混合英雄和怪物。

敌阵引用缺失／非法时拒绝开场。装备目录已覆盖本轮全部35个等级/品质格，正常装备与饰品关卡可开场；只有配置了未支持的等级/品质/部位/套装组合才返回 `503 dungeon_equipment_unavailable`，不通过重抽改变概率。所有资源与装备终局事务的实际验证以独立MySQL回执为准，纯规则通过不能替代它。

`Config/Dungeons/Squads.json` 是初始五队数量和命名模板的独立单源，运行时规则读 `dungeon_squad_rule`，成员与当前选中队伍按玩家/区服隔离。关卡目录编辑不会覆盖已保存编队。应用数据库变更使用显式迁移流程；054Dungeons/055DungeonSquads已应用后不可原地改写，后续使用新迁移或受控配置更新事务。`Tools/Dungeons/BuildSeed.py` 生成目录 INSERT 或指定范围的升级 SQL，不连库或部署。

装备副本每场等概率掉落 2 或 3 件，首件固定速度套，其余按 24 套权重独立抽取。每件单独抽取等级与品质、部位及合法词条。初始副属性按该档最大值的 80% 向下取合法档为下限。饰品仍每场一件，保留完整属性分布。正常开场冻结全部掉落，装备副本在扣体前检查实际所需空位，不足返回 `409 equipment_inventory_full`。扫荡逐次生成，100 次最多 300 件。两条路径均在入库时再次校验容量。之前开场的尝试使用原冻结内容。

七档等级、五种品质与六个部位均可普通强化至 +15。白绿时点、低档未公开概率、75/78 普通来源映射为推算。非法组合在扣费前拒绝。见[装备强化](../../../Docs/Development/EquipmentEnhancement.md)。

升级服务前应用 [067DungeonSets.sql](../Foundation/Migrations/067DungeonSets.sql)。迁移按 `types[].id` 定位 `undying-memory` 的装备与饰品，只有两组均为旧 `speed`、`critical` 两套时才替换权重并增加一次 `revision`。其余关卡设置和已冻结掉落保留。迁移后检查两池各有 24 个不同 ID、权重各合计 10000。已展开的自定义套装池需另行核对。旧版服务仅接受两套，切换时先停止旧服务。

## HTTP

结算的 `DungeonLoot.Equipment` 为 `DungeonEquipmentReward` 数组。每件装备的 `InstanceId` 由同次库存 INSERT 直接返回并同事务冻结。重读结果得到相同身份，模板仅标识装备定义。同模板多件也要逐件入库和展示。历史测试 JSON 缺少实例字段时不猜测恢复。

Program 已注册 `DungeonBattle`、`DungeonStore`、`DungeonSquads` 并调用 `MapDungeons()`。源码接入不表示已部署到玩家环境。使用现有游戏 Bearer、当前 realm 成员资格、15 秒超时、8192 字节请求上限及 no-store。真实开场／战斗读取／命令需原有 `X-Astral-Presentation` 准入；只读结果和放弃不被资源版本门槛困住。

- `GET /api/dungeons` 返回 64 个关卡、类型、账号等级／体力、当前配置版本及各关 `unlocked/battleAvailable/equipmentAvailable`。根字段 `sweepRequiredWins` 为首通所需胜场数（1），`sweepLimit` 为单次上限（100）。每关的 `sweepUnlocked` 表示永久资格，`sweepStreak` 仅用于连胜统计（最多 3）。旧客户端读取的 `sweepRank` 固定为 1。关卡字段 `recent` 标记当前玩家和区服在相应副本类型中的最近一次挑战。
- `GET /api/dungeons/stages/{stageId}`：指定关卡详情、掉落概率和所有波敌情。`waveCount` 与 `waves[{index,id,isBoss,enemies}]` 表达顺序；原 `enemies` 保留为所有波的扁平列表，每项含 `waveIndex/definitionId/nameKey/formId/presentationId/element/level/rank/skillIds/slot`，准备页、怪物详情和首领攻略共用同一来源。
- `GET /api/dungeons/squads`、`PUT /api/dungeons/squads/{number}`、`PUT /api/dungeons/squads/selected/{number}`：独立持久化的队伍列表、编队与当前队伍，初始五队；槽位与同角色规则由权威库存校验。
- `POST /api/dungeons/stages/{stageId}/sweep` 接收非零 N 格式 UUID `requestId`、次数 `count` 和列表配置版本 `revision`。体力费用由服务端计算。关卡未开放时返回 `409 dungeon_stage_locked`，已开放但未取得扫荡资格时返回 `409 dungeon_sweep_locked`。成功返回总消耗 `energyCost`、剩余体力 `energy`、自然上限、等级、总经验、升级收据和与通关相同结构的 `rewards`。重复请求返回原收据，复用同一请求号修改关卡、次数或版本会返回 `409 request_conflict`。
- `POST /api/dungeons/stages/{stageId}/start`：`{requestId,heroInstanceIds}`；requestId 为非零 N 格式 UUID，数组 1–4 位，空字符串保留站位。不存在的库存、重复实例／同角色、未开放英雄和未解锁难度均在扣费前拒绝。
- `GET /api/dungeons/battles/{id}?after=0`：复用 BattlePreviewUpdate 与事件游标。
- `POST /api/dungeons/battles/{id}/commands`：复用 BattlePreviewCommand，只允许己方合法行动；不接受客户端胜利、领取金额或随机种子。
- `GET /api/dungeons/battles/{id}/result`：只读已提交胜负、放弃标志、奖励、Rank 收据和实际返还体力 `energyRefund`。读取结果不会触发发奖。
- `POST /api/dungeons/battles/{id}/abandon`：在本人锁和事务下标记放弃，重复无额外审计；不返还已经提交的开场消耗，不发奖励或 XP。

低难度持续可选，无首通／次日门槛。同一玩家／区服 requestId 配置、阵位完全相同返回原场；参数冲突 409。别人或其他区服的战斗返回 404；非法命令不追加指令、记录或奖励。

## 最近挑战

`DungeonStore.StageHistory` 在同一个目录读取事务内按玩家和区服汇总实际开战记录 `dungeon_battle` 和已提交的扫荡回执 `dungeon_sweep`。按 `created_at` 取当前目录内每个副本类型最近的关卡。开战后失败或放弃仍计入，查看关卡、被拒绝的请求、重复回执和后续结算不刷新时间。无记录时该类型所有关卡的 `recent` 为假。首通和扫荡资格仍只依据成功通关记录。

复用已有历史，无需建表或回填。回归入口为 `DungeonHttpTests.RecentStageTracksStartsAndSweepsPerOwnerRealmAndType`。

## 事务与记录

迁移 `066DungeonLevels.sql` 只调整新敌阵模板等级，生成与应用条件见[副本工具说明](../../../Tools/Dungeons/README.md)。

扫荡与战斗共用玩家锁和奖励写入。扫荡要求当前体力能支付全部次数，固定材料和经验合并入账，装备每次独立抽取并保存实例。扣费、入库、升级、审计和回执一次提交，遇到背包满、余额溢出等错误整批回滚。扫荡不会生成虚构战斗或回放。

真实战斗以 `EnemyVictory` 结算时，按开场冻结的体力费用返还一半，奇数向下取整，不超过体力绝对上限。返还流水、实际金额和终局一起提交。未结算的主动放弃、平局和历史已结算的败局不返还。

锁顺序沿用 inventory owner 的 `arena_player FOR UPDATE`。新开场在同一事务冻结关卡、玩家成长／装备／技能、敌阵和服务器种子，按服务端种子生成并冻结装备，登记独立库存流水并扣配置体力（当前8），写入 `dungeon_battle` 和开场审计后提交。配置变动不会修改已开场的奖励或阵容。

指令事务从冻结数据与已提交命令重建 room，不能先改共享缓存。开场同时冻结全部波和怪物目录（含隐藏技能、召唤模板）；恢复不读取最新怪物数值。中间清波只发 `WaveStarted`，保持同一 battleId、操作序号和随机流，英雄 HP、死亡、状态、CD、行动条、魂与贡献延续，不发 `BattleEnded` 或奖励。召唤按空槽分配全场唯一实例 ID，`UnitAdded` 携带完整单位快照；满位不增加单位，重复命令不重复召唤。

只有所有波完成后的引擎终局 `AllyVictory` 才在同一事务锁定一次结算、发固定资源／合法装备、给配置账号经验、按现有半上限返体、保存收据、追加权威审计。失败、取消事务、放弃或重试不会重复发奖。余额溢出或装备满使整个终局指令事务回滚，之后仍可用原命令重试，不重抽奖励。

`dungeon.sweep` 记录主体和请求编号。`dungeon.start/dungeon.finish/dungeon.reward/dungeon.refund/dungeon.abandon` 记录主体和 battleId，不保存密码、token 或自由文本。副本开场、指令、胜负与放弃均不写 `battle_record` 或 `battle_replay_step`。玩家仍可从自己的副本结果接口读取结算，扫荡进度只依赖副本自己的历史。

开场时把当前演出身份保存到 `dungeon_battle.frozen.presentationArchiveId`。开场重试、恢复和提交指令都核对冻结身份，不读取回放库。旧尝试缺少该字段或身份变化时，继续战斗会返回 `409 battle_presentation_changed`，仍可查询自己的结果或放弃未完成的尝试。引擎、装备或神器规则身份变化也会拒绝继续旧战斗。

纯服务端规则测试不代表完整界面、原图演出、音效、Player 或发行包验收。

## 验证入口

`Server/Tests/DungeonTests.cs` 覆盖配置拒绝、可编辑解锁门槛与稳定 ID、引用解析、冻结往返、实际作者敌阵的数值创建、怪物真实技能及同种子合法指令重放。`BattleWaveTests`、`DungeonWaveTests` 分别覆盖共享波次状态和服务端冻结后的连续指令重放；`DungeonHttpTests` 的 Slime 数据是独立测试夹具，不读取产品敌阵来假设战斗时序，其中多波项覆盖中间不发奖、重启、幂等扣费、回放隔离和放弃。源配置／纯规则、真实 MySQL 事务与客户端发行验收分别记录；未执行的数据库项不能凭源码宣告通过。运行回执与具体完成状态由协调者写入 Delivery 和 ProjectStatus，不作为运行配置。

## 队伍改名与扩充

`DungeonSquad` 保持 `{number,name,heroInstanceIds}`，列表响应为 `{selectedSquad,squads,maximumSquads}`；最大数直接取当前区服规则，供通用加队按钮据实际配置禁用。`POST /api/dungeons/squads` 接收 `{number}`，只允许新增当前数量+1；新增时同时选中该队，已经存在的 number 只返回当前列表，不重复审计或变更选择。调用方在响应丢失时须沿用同一个待确认 number 重试，成功取得列表后才能计算下一个编号。

现有 `PUT /squads/{number}` 可附 `name` 与 `number`，body.number 若出现必须等于路径。省略 name 保留自定义名；显式空白名被拒绝。队名复用 Foundation/SquadInput 与竞技场同一规则：Trim 后纯 ASCII 最多16个 Unicode 标量，其余最多14个，拒绝控制符及富文本尖括号；四槽空位保留，实例与同模板唯一性仍由权威库存校验。

`Squads.json` 的 squadCount 仅初始化玩家数量，maxSquadCount 为项目配置上限，默认5/20，不是原版扩队费用或奖励。数量与选中按玩家/realm 存于 dungeon_squad_selected，自定义名存 dungeon_squad.name；减少上限不隐藏或删除既有队伍，只拒绝继续新增。namePattern 仍作用于未改名队伍。新057迁移回填既有最高队号和选择，不改054–056；操作、选择、姓名与审计共用 owner 锁和事务。

### 难度回归

DungeonBalanceTests 以实际掉落档位、装备生成和强化引擎构造普通四人队，对每个关卡分别提交手动策略、原生自动及卸装手动指令。数值入口是 Config/Dungeons/Enemies.json，线上仍走 dungeon_config 的版本化快照，测试策略不进入服务端的选招逻辑。
