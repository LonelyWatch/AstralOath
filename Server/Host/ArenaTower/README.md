# 固定防守竞技场

## 关卡与规则

[当前目录](../../../Config/ArenaTower/README.md)共 200 关，每关 4 个防守位。第 1～130 关沿用原阵容、配装和奖励。第 131～200 关按每十关一档依次使用第 33～39 档装备。新增守方均为 60 级、六星、六觉，配备 85 级传说 +15 装备与职业适配的 +30 神器。

服务端只接受从 1 到 200 连续且有序的目录。老玩家已通关第 130 关时，更新后可直接挑战第 131 关。第 200 关通关后仍定位第 200 关。首通记录、连胜、领奖状态和已开战的阵容均保留，无需迁移数据库。

| 累计首通关数 | 积分 | 段位 | 晋阶天空石 | 每周天空石 | 每周神秘奖牌 |
| ---: | ---: | --- | ---: | ---: | ---: |
| 100 | 1,000 | 银牌 V | 120 | 225 | 40 |
| 120 | 1,200 | 银牌 IV | 120 | 240 | 43 |
| 140 | 1,400 | 银牌 III | 120 | 255 | 46 |
| 160 | 1,600 | 银牌 II | 120 | 270 | 49 |
| 180 | 1,800 | 银牌 I | 120 | 285 | 52 |
| 200 | 2,000 | 金牌 V | 180 | 300 | 55 |

第 130 关之后新增四档可达段位，晋阶奖励共 540 天空石，按档手动领取一次。实际奖励和周奖均读取[段位表](../../../Config/ArenaTower/Ranks.csv)。

新局使用规则 48。同档目标按独立随机序列等权选择，回放按出手指令分帧。规则 47 保留原来的同分顺序。普通竞技场的选敌模式仍为 PvE，防守方按英雄结算防护罩转换。恢复对局时按战斗摘要保留原版本，规则 46 及以下维持旧的模式判定。规则 45 保留原反击时点，规则 44 保留原复活和行动条行为。

新局使用 `targeting.v5` 的重置选人。只有目录和完整存档摘要都匹配时才恢复旧局，v4 保留复活判断，v3 使用旧复活规则，两者均保留原先的队友排序。

自战斗规则 44 起，攻防双方的英雄自动选技优先考虑能直接获得额外回合的技能。规则 43 的存档保留原顺序。恢复对局时按存档中的完整摘要重建，规则 40、41 保留原限伤方式。已开的规则 39 对局继续按原吸血规则结算，录像元数据和后续命令沿用原局版本与摘要。

## 主动投降

战斗中的玩家可带原有登录和战斗表现版本信息请求 `POST /api/arena/tower/battles/{id}/surrender`，请求体为空对象。首次投降与同局重试均返回 `200 {"surrendered":true}`。已自然结束的战斗返回 `409 tower_battle_finished`，投降后迟到的有效出招返回 `409 tower_surrendered`。客户端单纯断线、暂停或关闭窗口不会提交投降。

投降沿用挑战和出招的玩家锁，在同一事务内按败局结算，清零连胜，保留当前积分，不返还已用旗帜。结算回执中的 `surrendered` 标志仅在主动投降时出现。重试不影响后续挑战的连胜。战报追加一个无技能指令的敌方获胜终局，保留最后一条已受理指令和当时血量。换进程后读取战斗和战报时仍得到相同终局。以上协议只用于固定防守竞技场，实时模拟战沿用原有协议。

固定防守的英雄 AI 和玩家自动战斗均不启用副本前排概率加权。回归用例见 [ArenaTowerTests](../../Tests/ArenaTowerTests.cs) 与 [BattleAiPolicyTests](../../Tests/BattleAiPolicyTests.cs)。

## 模拟战入口

普通竞技场 `GET /api/arena/tower` 仍向新账号开放，返回 `playerRank` 和 `simulationHeroCount`。后者取当前区服持有的不同英雄模板，与模拟战可选目录求交集。重复实例、未开放和无可用战斗定义的模板不计入，防误分解的锁不影响参战。模拟战要求账号达到 40 级且该数量至少为 10。进入目录、恢复当前房、建房和加入房间均重新检查，未达标返回 `403 simulation_locked`。退出房间不设门槛，已开始的战斗仍能结算。

服务端回归见 [ArenaAdmissionTests](../../Tests/ArenaAdmissionTests.cs)。

新防守队伍按[国际服开放分界](../../../Config/HeroRelease/README.md)换上已开放的替补，沿用站位、等级和配装。新挑战和改编队拒绝尚未开放的英雄实例，返回 `409 hero_not_available`。已创建的挑战和首通记录保留冻结的阵容。

## 同角色编队准入（2026-12-03）

验收目标：队伍内每个非空实例必须属于当前玩家和区服，且其配置身份 `inventory_hero.template_id`（战斗中的 `HeroId` / `DefinitionId`）不能重复。不同实例、等级或配装不会把同一角色变成不同角色；不同配置 ID 不作形态合并。多份同角色库存和同一英雄用于不同预设队伍仍合法。

保存与新开战共用 `InventoryStore.ReadLockedFormation` 权威校验；拒绝应返回 `400 trial_formation_invalid`，并在扣旗、建立战斗、权威审计或覆盖原预设前结束。已保存非法队伍的读取保留其原值，玩家手动修正后再保存；不能原样发起新战斗。历史对局的重读、同请求幂等恢复、首通阵容与只读回放沿用冻结记录，不作数据重建或静默改写。无需数据库迁移。

调查和 HTTP 回归位于 `Server/Tests/SquadUniqueTests.cs`，包含拒绝不落库、不扣旗、合法空位与重启恢复、旧非法预设可修复，以及不同队伍复用。2026-12-03 在协调者新建并仅授权当前 schema 的随机隔离库实际 RED 为 5 项中 1 过 4 失败，修后 5/5、相邻回归最终 22/22、0 跳过；命令和结果见 `.artifacts/squad-unique-review/RunServerTests.ps1`、`FinalServer.trx` 与 `Report.md`。Windows 沙箱 TLS 凭据不可用的首轮环境失败单独保留，仅本地隔离库子进程使用 loopback 明文例外。共享战斗引擎 `DefaultHeroIds` 的历史演练样本不作为玩家编队规则，也未修改全局 `BattleFormation` 或历史规则版本。

在当前区服按玩家永久保存首通。策划在[逐关阵容表](../../../Config/ArenaTower/Formations.csv)填写对手、站位、分工、觉醒、配装档、神器和胜利基础奖励。生成的 [Catalog.json](../../../Config/ArenaTower/Catalog.json) 包含各位置实际穿戴的部位、套装、主副属性。服务端用共享装备计算器结算。每关四名防守者各穿六件 +15 装备。服务端核对六个部位、四条互异副属性和套装实际激活件数。低于 30 级的防守专用档折算方法见[配置说明](../../../Config/ArenaTower/README.md)。攻方使用自己的英雄实例、等级、星级、觉醒、技能强化、装备和神器。

开战时冻结双方队伍。攻方沿用实例加点，防守方按实际英雄和技能表逐技能取最高强化阶，连同等级、觉醒、装备品级、强化等级与逐件属性写入对局快照。第 61 关起为防守者配置适配职业的神器，`artifactId` 和 `artifactLevel` 同时进入防守快照与战报阵容。攻守双方共用 `BattleOwnedHero` 的入场属性和神器效果。旧快照缺少神器时按无神器恢复，不读取新关卡补配。本次调表不改变战斗规则哈希。只有底层规则或依赖目录版本不兼容时，未完成旧局才返回 409。已有首通进度及当时的通关阵容仍可查询。[来源、选队及配装依据](../../../Docs/Development/ArenaDefenseSources.md)

## HTTP

所有调用使用已有游戏会话 Bearer。请求超时 15 秒，禁用缓存；查找战斗、历史和进度限定当前玩家和区服。

- `GET /api/arena/tower` 返回 `highestCleared/currentStage` 和顺序排列的 `stages`。`stages[].cleared` 指该关存在本人的首通记录，`unlocked` 指可挑战。全部通关后定位最后一关，历史关均可重打。`stages[].reward` 为每胜基础征服点，`winStreak` 为当前连胜，`nextWinBonus` 为下一场胜利的额外点数，`conquestPoints` 为当前余额。
- 页面同时返回积分 `score`、每关首通积分 `scorePerClear`、当前段位 `rankId/division` 及按积分升序排列的 `ranks`。列表覆盖铜牌 V 至传说 I 共 41 档，包括超过当前 2,000 分上限的档位。每行包含 `rankId`、`division`、`requiredScore`、`skystones`、`claimed` 和每周奖励 `weeklySkystones`、`weeklyMedals`。当积分达标、晋阶奖励大于 0 且尚未领取时，玩家可手动领取。读取页面和结算战斗均不发放天空石。
- `POST /api/arena/tower/ranks/{rankId}/{division}/claim` 无需请求体。服务端在玩家锁内核对实际首通记录和[段位表](../../../Config/ArenaTower/Ranks.csv)，按玩家、区服与段位分别记录领取。成功或已领取均返回更新后的完整页面，`crystals` 是天空石余额。未知段位返回 `404 tower_rank_not_found`，积分不足或无奖励返回 `409 tower_rank_unavailable`，超过钱包上限返回 `409 resource_overflow` 并保留领取资格。
- `POST /api/arena/tower/stages/{stage}/challenge` 接收无连字符的 UUID `requestId` 与一至四个按固定站位排列的 `heroInstanceIds`（空字符串占位，例如第 2 位留空时保留第 3、4 位）。正常进度只能重打已过关卡或挑战下一关。已配置但未解锁的关卡返回 `409 tower_stage_locked`，目录范围外（如第 201 关）返回 `404 tower_stage_not_found`，两种拒绝均不扣旗帜。相同请求重试返回同场，改变关号或阵容返回 `409 request_conflict`。返回试战形状的邀请，`roomId` 与 `opening.snapshot.battleId` 相同，`allyToken/enemyToken` 为空，玩家沿用自己会话进入手动战斗。未使用开发预览入口。
- `GET /api/arena/tower/battles/{id}?after=…` 和 `POST /api/arena/tower/battles/{id}/commands` 共用在线战斗的快照、游标和技能指令。服务端只接收己方合法行动，敌方使用既有技能 AI。终局根据引擎判定，接口不接收客户端胜负或领币申报。
- `GET /api/arena/tower/battles/{id}/rank-up` 返回该场终局可归属的 `previousRank`、`currentRank`、`previousCap`、`currentCap` 和实际到账 `energyCredit`。只有本人且有收据的终局可读，其他情况返回 404。迁移 `049RankUpReceipt.sql` 为新结算保存收据，已有对局不回填。
- `GET /api/arena/tower/battles/{id}/reward` 读取本人该场的奖励回执。`stage` 是关号，`basePoints`、`streakBonus` 和 `creditedPoints` 分别是本场基础征服点、连胜加成和实际合计，`winStreak` 是结算后的连胜数。失败时征服点与连胜均为 0。`scoreBefore/scoreAfter/scoreGain` 是结算前积分、结算后积分和本场增量。`rankId/division` 是结算后段位，`rankSkystones` 仅指本局新解锁的待领天空石。历史回执缺失的积分字段按 0 兼容，未记录的段位为空。余额可能受并发战斗或购买影响，展示单场奖励时应读取该回执。他人战斗、尚未结算或没有历史回执时返回 `404 tower_reward_not_found`。
- R54 中，若机器人先出手，首次以 `after=0` 读取可同时取得 `openingSnapshot`、连续 `events` 和最后的 `snapshot`。前者保留第一名机器人出手前的生命、阵位和事件游标，客户端从该游标往后播放技能与阵亡。已有玩家指令、继续读取游标或事件已截断时使用当前快照。战斗种子、扣旗和奖励规则沿用既有实现。本次修订无需数据库迁移。
- `GET /api/arena/tower/stages/{stage}/clear-team` 返回第一次通关时已经冻结的 `heroes[{slot,instanceId,heroId,level,stars}]` 与敌方 `defenderHeroIds`。未通关返回 404。
- `GET /api/arena/tower/squads` 返回选中编号和所有队伍。`PUT /squads/{number}` 保存整支队的名称与四个槽位，`PUT /squads/selected/{number}` 保存选中编号，`POST /squads` 以预期的下一编号添加空队。后三个路径均以 `/api/arena/tower` 为前缀。

队名去除首尾空白后，纯 ASCII 最长 16 个字符，含其他文字时最多 14 个 Unicode 标量。补充平面的一个字符计 1，组合附加符号单独计数。客户端输入和服务端保存采用相同规则，超长请求返回 400 并保留上次有效名称。

## 每周结算

[TowerWeekly](TowerWeekly.cs) 从[首期配置](../../../Config/ArenaTower/WeeklyMail.json)起，每周一北京时间凌晨 3 点为本区服在周界前已进入的正式账号结算，含离线账号。按周界前的累计首通数乘 10 查表，仅发结算时所在的一档。周界时刻刚好完成的首通计入下周。0 分可获铜牌 V 周奖。天空石和神秘奖牌合并为一封普通邮件，领取后才入账，不消耗晋阶奖励资格。

每周在一个事务内按段位冻结收件人和奖励。批次编号取决于区服、周界和段位标识。铜牌 V 批次即使没有收件人也会保留，作为整周已完成的凭据。服务重启时从最近的已完成周向后补齐缺失周，首期之前不补发。多个实例并发时，唯一批次键防止重复排队。请保留历史批次及其预览记录。投递由[邮件服务](../Mail/README.md#系统批次)接管，数据库沿用已有邮件表。[集成测试](../../Tests/TowerWeeklyTests.cs)覆盖周界、重启、并发、双货币入账和满箱补发。

## 存储与战斗恢复

迁移 026 增加分区服的预设队伍、当前选中队、旗帜、连胜和账号经验。新玩家直接得到编号 1–10 的空队伍，默认名为「默认队伍X」。`GET /api/arena/tower/squads` 加载预设；选中、改名、改动槽位写回相应编号。数据库在锁定玩家行后检查英雄归属、位置和重复实例，支持四个固定位置（空位保留），已开始的战斗和已存的首通阵容独立于后续编辑。

迁移 028 移除 027 引入的模式标记，保留战斗种子、阵容快照、战斗指令、首通阵容和已发奖励。竞技场只接受手动挑战；原快速挑战路径返回 404，调用不会消费旗帜。升级须与旧主机停止读写该库同步。

每次新挑战扣一面旗帜，初始 5 面、上限 5 面，每小时恢复一面。相同请求只扣一次。应用迁移 [075ArenaXp.sql](../Foundation/Migrations/075ArenaXp.sql) 后，各关胜利均增加 **10 点账号经验**并更新连胜。

升级前备份数据库，使用迁移账号执行 `migrate`。[076TowerReward.sql](../Foundation/Migrations/076TowerReward.sql) 在 `arena_tower_battle` 增加可空的 `reward_receipt`。不回填历史战斗，不调整存量征服点或连胜进度。已经开场的挑战保留开战时冻结的基础奖励。

首通和重打胜利都发征服点。新挑战全部关卡每胜基础奖励均为 20 点。旧战局沿用开战时冻结的基础点数，连胜加成在终局时计算。已结算的回执不重算。连胜跨关累计，第 2 至第 5 胜分别额外发 1 至 4 点，第 6 胜起每胜额外发 5 点。失败结束连胜，经验和征服点均为 0。并发胜利按结算顺序计算连胜。终局、钱包、经验、连胜和回执在同一事务提交，重复提交终局指令不会重复发奖。

段位积分从 0 开始，按 `arena_tower_clear` 中本区服该玩家的真实首通关数乘 10 计算。补打低关且首次获胜同样计分，重打已通过的关卡、败局和 GM 解锁均不增加。历史首通自动计入积分，已达成的各档天空石可按任意顺序手动领取。领取时同一事务更新天空石余额、`summon_wallet_entry` 唯一流水和操作审计。无需迁移或改写旧战报。

每跨一级按新等级的自然体力上限的一半向上取整，累计后按保险上限裁剪实际入账值。Rank 收据与账本在同一事务保存。防守方账号 Rank 取当前表中的最高等级，战场英雄的等级和装备由关卡表指定。[账号升级、体力与经验配置](../../../Config/PlayerRank/README.md#运行配置)

迁移 `023_arena_tower.sql` 建立尝试、指令、首通和钱包表。开战、终局和首次通关分别记录权威审计。首通主键 `player_id/realm_id/stage` 锁定第一次胜利及其当场实得点数，重打不会替换首通阵容或点数。商店读取并扣减 `arena_tower_wallet` 中的 `conquest_point`。

战斗种子、敌我快照、规则版本和逐步合法输入持久化。服务器重启后可按相同规则重新构建战斗，旧关卡表覆盖不会改变已开场对局的队伍和奖励。战斗规则不一致时返回冲突。战斗读取按已提交版本缓存；未提交的命令不会改动共享缓存。第三个侧栏的对战记录接入本人/全服分页、权威结果和只读事件回放；签名历史资源身份、真实决策等待及准入约束见[战斗记录合同](../BattleRecords/README.md)。历史回放不提交真实指令，也不再次结算奖励。

[TowerDefenseTests.cs](../../Tests/TowerDefenseTests.cs) 核对全部 800 个位置的入场速度、等级、装备档位和神器，并检查第 100 关神器实际属性及旧快照恢复。[ArenaTowerTests.cs](../../Tests/ArenaTowerTests.cs) 覆盖全部 200 关的基础奖励和防守阵容。MySQL 集成用例检查旧进度衔接第 131 关、跨关拒绝、末关首胜与重打、晋阶领赏幂等、并发结算、旧局恢复和战报。末关结算测试只增强测试攻方，守方使用真实配表，不用于推算普通玩家胜率。

## 开发 GM 解锁

`development_tower_unlock` 仅记录开发 GM 为本人推进的可挑战关卡，追加表由 `051GmTowerUnlock.sql` 创建。[本机开发服](../Foundation/README.md#本机开发功能)的列表 `currentStage` 与 `stages.unlocked`、新挑战准入取真实进度与开发解锁的较高值。其他宿主只按真实通关进度开放关卡，即使库中留有旧 GM 记录也不会读取。所有环境的 `highestCleared`、首通阵容和排名只读真实 `arena_tower_clear`。解锁不创建战斗、不消耗旗帜、不产生首通或升级奖励，也不补发较低关卡奖励。目标范围来自现行 `TowerCatalog`，上限为 200。传入 0 或 201 时返回 `400 invalid_gm_action`。向较低关卡重复解锁不会降低进度。[GmProgressTests.cs](../../Tests/GmProgressTests.cs) 覆盖开发跳关和拒绝边界。

队名校验复用 `Foundation/SquadInput.Name`，与副本队伍保持同一16 ASCII／14混合 Unicode 标量、Trim、控制符与富文本拒绝规则；本次提取不改变竞技场 SQL、十队初始数、加队协议或结算。
