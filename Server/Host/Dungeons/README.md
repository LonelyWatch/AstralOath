# 副本服务端

独立的七类副本、每类七档难度入口。副本不借用竞技场旗帜或首通公式；玩家使用真实库存编队，权威技能指令走共享 Battle 和现有 `BattlePreviewRoom`，敌方用现有技能 AI，模式固定 PvE。生产敌阵使用项目已支持的 Slime 模型、元素皮肤与真实技能解析器，数值由表提供，不套用旧预览默认数值；不是原作怪物数值、Boss 行为或多波还原。

## 配置与导入边界

作者源是 `Config/Dungeons/Catalog.json` 与 `Enemies.json`；源码已注册服务、HTTP及嵌入资源，数据库 `dungeon_config` 以 `realm_id` 为主键，`revision/catalog/enemies` 同一行原子更新。列表和全新开场每次重新读当前行，不用静态文件或进程级配置缓存，运营改表无需重启。幂等开场重试先按本人／区服请求身份读取原尝试；已开场战斗的读取、指令、结果和放弃只用冻结数据，即使当前配置被删或误配也可继续。新开场和列表仍对缺失／非法配置拒绝。

`DungeonCatalog.Parse(string)` 做 schema 1、49 关／等级门槛、正数资源、现有库存身份、整万概率、合法部位／套装的运行时语义校验。每类难度必须完整且唯一为 1..7，各难度解锁门槛递增、1..10000；关卡 ID 是独立唯一 ASCII 身份，不从门槛生成。运营把 `equipment_10` 解锁等级调成 8 时保留原 ID，历史记录不随之重命名；实际账号上限仍由现有 Rank 表决定。它不读取作者 `references`，不拿 `provenance` 的产品文件全 SHA 当实时运行约束；作者工具的来源核查与运行时语义分别负责不同事情。正数运营奖励／经验、体力和有效权重可按同版本 schema 调整；已有尝试始终使用自己的冻结数据。

`DungeonBattle.ParseEnemies(string)` 的生产源为 `{schema:1,definitions:[...],templates:[...],formations:[{id,units:[{slot,definitionRef,templateRef}]}]}`。definition 显式给出 `id/definitionId/nameKey/formId/presentationId/element/skillIds`；目前唯一支持的内部身份组合是 `preview.slime/battle.preview.slime/preview/slime/[preview.slime.s1]`，元素精确为 Fire/Ice/Wind/Dark，其他图、技能、数字枚举或大小写变体均拒绝。template 显式给出 `id/level/rank/stats`，rank 精确为 Normal/Elite/Boss，stats 是现有 BattleStats 的八个整数字段，无额外夹击率字段。

所有定义和模板（包括未引用项）均校验；ID 必须唯一、引用存在。每组 1..4 敌人，位置严格为 1..N，不自动补空或重排。数值防护范围为等级 1..10000，攻击／防御 0..1000000，生命 1..1000000000，速度 1..10000，暴击率 0..10000，暴伤／效命／效抗 0..1000000；这些是输入防护，不是平衡推荐。解析后单位尾部 `monster` 包含完整解析后的身份、技能、模板、等级、rank 和 stats，写入尝试后不再按最新 ref 补数。`Create` 用 `BattleUnit.CreateMonster` 和 `BattlePreviewFactory.CreateOwnedEncounter`，怪物 AI 的技能也走真实指令路径。

旧英雄敌阵仅保留为回归兼容：unit 的 `heroId/level/stars/awakenings/artifactId/artifactLevel/equipment/skillRanks` 必须显式且按现有目录校验。没有怪物引用或解析失败时不会退回英雄、`DefaultHeroIds` 或旧预览 Slime；一组敌阵不混合英雄和怪物。

敌阵引用缺失／非法时拒绝开场。装备目录已覆盖本轮全部35个等级/品质格，正常装备与饰品关卡可开场；只有配置了未支持的等级/品质/部位/套装组合才返回 `503 dungeon_equipment_unavailable`，不通过重抽改变概率。所有资源与装备终局事务的实际验证以独立MySQL回执为准，纯规则通过不能替代它。

`Config/Dungeons/Squads.json` 是初始五队数量和命名模板的独立单源，运行时规则读 `dungeon_squad_rule`，成员与当前选中队伍按玩家/区服隔离。关卡目录编辑不会覆盖已保存编队。应用数据库变更使用显式迁移流程；054Dungeons/055DungeonSquads已应用后不可原地改写，后续使用新迁移或受控配置更新事务。`Tools/Dungeons/BuildSeed.py`仅生成目录INSERT，不连库或部署。

装备/饰品按目录的等级×品质、部位、套装三个维度一次抽取，再由现Inventory `DungeonEquipFactory.Make` 生成合法+0并冻结。当前35格可生成且普通强化到+15；原70/85六格保持，白绿时点、低档未公开概率、75/78普通来源映射明确标推算，不把项目策略称原版事实。非法/不支持组合在开场扣费前拒绝；结算共用原InsertEquipment事务，不能在结果阶段重抽。见[装备强化](../../../Docs/Development/EquipmentEnhancement.md)。

## HTTP

Program 已注册 `DungeonBattle`、`DungeonStore`、`DungeonSquads` 并调用 `MapDungeons()`。源码接入不表示已部署到玩家环境。使用现有游戏 Bearer、当前 realm 成员资格、15 秒超时、8192 字节请求上限及 no-store。真实开场／战斗读取／命令需原有 `X-Astral-Presentation` 准入；只读结果和放弃不被资源版本门槛困住。

- `GET /api/dungeons`：49 个关卡、类型、账号等级／体力、当前配置版本及各关 `unlocked/battleAvailable/equipmentAvailable`。
- `GET /api/dungeons/stages/{stageId}`：指定关卡详情及掉落概率。
- `GET /api/dungeons/squads`、`PUT /api/dungeons/squads/{number}`、`PUT /api/dungeons/squads/selected/{number}`：独立持久化的队伍列表、编队与当前队伍，初始五队；槽位与同角色规则由权威库存校验。
- `POST /api/dungeons/stages/{stageId}/start`：`{requestId,heroInstanceIds}`；requestId 为非零 N 格式 UUID，数组 1–4 位，空字符串保留站位。不存在的库存、重复实例／同角色、未开放英雄和未解锁难度均在扣费前拒绝。
- `GET /api/dungeons/battles/{id}?after=0`：复用 BattlePreviewUpdate 与事件游标。
- `POST /api/dungeons/battles/{id}/commands`：复用 BattlePreviewCommand，只允许己方合法行动；不接受客户端胜利、领取金额或随机种子。
- `GET /api/dungeons/battles/{id}/result`：只读已提交胜负、放弃标志、奖励和 Rank 收据；不会触发发奖。
- `POST /api/dungeons/battles/{id}/abandon`：在本人锁和事务下标记放弃，重复无额外审计；不返还已经提交的开场消耗，不发奖励或 XP。

低难度持续可选，无首通／次日门槛。同一玩家／区服 requestId 配置、阵位完全相同返回原场；参数冲突 409。别人或其他区服的战斗返回 404；非法命令不追加指令、记录或奖励。

## 事务与记录

锁顺序沿用 inventory owner 的 `arena_player FOR UPDATE`。新开场在同一事务冻结关卡、玩家成长／装备／技能、敌阵和服务器种子，按服务端种子生成并冻结装备，登记独立库存流水并扣配置体力（当前8），写 battle/record/audit 后提交。配置变动不会修改已开场的奖励或阵容。

指令事务从冻结数据与已提交命令重建 room，不能先改共享缓存；只有引擎终局 `AllyVictory` 才在同一事务锁定一次结算、发固定资源／合法装备、给配置账号经验、按现有半上限返体、保存收据、追加权威审计与回放。失败、取消事务、放弃或重试不会重复发奖。余额溢出或装备满使整个终局指令事务回滚，之后仍可用原命令重试，不重抽奖励。

`dungeon.start/dungeon.finish/dungeon.reward/dungeon.abandon` 记录主体和 battleId，不保存密码、token 或自由文本。现有 `BattleRecordStore.Begin/Append` 保存完整事件磁带，mode 为 dungeon；胜败终局可供历史接口读取，客户端已按Dungeon PvE模式水合及只读回放。放弃保留真实InProgress快照和已有磁带，记录metadata.terminalReason=abandoned并完成记录时间；不伪造引擎胜败、终止事件或outcome。当前沿用固定防守模式的 0 决策等待时长，不能称测到了玩家实际点击时刻。

怪物席位的记录头像 `avatarId` 为 null，不冒用玩家英雄身份；真实怪物定义仍在冻结阵容中。客户端通用怪物头像显示由 UI 接入，不能把空头像误解为缺少敌人配置。

引擎／装备／神器规则身份变化会拒绝继续旧活动战斗；只读结果保留。历史回放来自磁带，不能把公开回放输入送回真实结算接口。原版怪物资源、多波、完整界面、Player 与发行包均不在此纯服务端切片验收范围。

## 验证入口

`Server/Tests/DungeonTests.cs` 覆盖配置拒绝、可编辑解锁门槛与稳定 ID、引用解析、冻结往返、实际作者敌阵的数值创建、怪物真实技能及同种子合法指令重放。源配置／纯规则、真实 MySQL 事务与客户端发行验收应分别记录；纯规则通过不能替代发奖、并发、回滚、区服隔离或 Player 验证。运行回执与具体完成状态由协调者写入 Delivery 和 ProjectStatus，不作为运行配置。
