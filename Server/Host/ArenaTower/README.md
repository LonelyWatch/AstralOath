# 固定防守竞技场

在当前区服按玩家永久保存首通。关卡、防守顺序、等级、装备加值、首通征服点及按通关数解锁的段位均来自 [竞技场表](../../../Config/ArenaTower/catalog.json)。守方没有加值时空装，有加值时以单件虚拟装备应用表中明确配置的攻、防、血、速，沿用共享装备计算，无额外套装加成。玩家队伍读取自己的英雄实例、实际等级与星级、装备和神器。

## HTTP

所有调用使用已有游戏会话 Bearer。请求超时 15 秒，禁用缓存；查找战斗、历史和进度限定当前玩家和区服。

- `GET /api/arena/tower` 返回 `highestCleared/currentStage/rankId` 和顺序排列的 `stages`。全部通关后定位最后一关，历史关均可重打。
- `POST /api/arena/tower/stages/{stage}/challenge` 接收无连字符的 UUID `requestId` 与一至四个按出战顺序排列的 `heroInstanceIds`。仅可打已过关卡及下一关；跨关 409。相同请求重试返回同场，改变参数 409。返回试战形状的邀请，`roomId` 与 `opening.snapshot.battleId` 相同，`allyToken/enemyToken` 为空，玩家沿用自己会话进入手动战斗。未使用开发预览入口。
- `GET /api/arena/tower/battles/{id}?after=…` 和 `POST /api/arena/tower/battles/{id}/commands` 共用在线战斗的快照、游标和技能指令。服务端只接收己方合法行动，敌方使用既有技能 AI。终局根据引擎判定，接口不接收客户端胜负或领币申报。
- `GET /api/arena/tower/stages/{stage}/clear-team` 返回第一次通关时已经冻结的 `heroes[{slot,instanceId,heroId,level,stars}]` 与敌方 `defenderHeroIds`。未通关返回 404。
- `POST /api/arena/tower/stages/{stage}/quick` 接收与普通挑战相同的请求，按双方实力运行战斗 AI，返回战局编号、胜负、是否首通及奖励。迁移 027 记录挑战模式，同一请求号不能跨模式重用。快速对局的指令可供持久化重算。
- `GET /api/arena/tower/squads` 返回选中编号和所有队伍。`PUT /squads/{number}` 保存整支队的名称与四个槽位，`PUT /squads/selected/{number}` 保存选中编号，`POST /squads` 以预期的下一编号添加空队。后三个路径均以 `/api/arena/tower` 为前缀。
- `POST /api/arena/tower/stages/{stage}/quick` 使用和普通出战相同的队伍、关卡准入、旗帜及首通规则。服务端使用共享战斗 AI 为我方选择行动，敌方使用普通战斗的自动回合。冻结阵容、扣旗、写入合法指令和结算在同一事务内完成。响应包含 `battleId/stage/outcome/firstClear/reward`，胜负平局的 outcome 依次为 1、2、3。重试同一请求返回相同结果，同一请求号切换普通或快速模式返回 409。

## 存储与战斗恢复

迁移 026 增加分区服的预设队伍、当前选中队、旗帜、连胜和账号经验。新玩家直接得到编号 1–10 的空队伍，默认名为「默认队伍X」。`GET /api/arena/tower/squads` 加载预设；选中、改名、改动槽位写回相应编号。数据库在锁定玩家行后检查英雄归属、位置和重复实例，支持四个固定位置（空位保留），已开始的战斗和已存的首通阵容独立于后续编辑。

迁移 027 为战斗记录增加快速模式标记。快速和普通战斗使用相同的种子、规则哈希、逐条输入与终局逻辑，断线重试、积分、连胜、账号经验和首通阵容遵循同一规则。快速战斗用例在 [ArenaTowerQuickTests.cs](../../Tests/ArenaTowerQuickTests.cs)。

每次新挑战扣一面旗帜，初始 5 面、上限 5 面，每小时恢复一面。相同请求只扣一次。胜利更新连胜和账号经验，首次通关额外发放征服点，失败结束连胜。界面中的防守方 Rank.70 是机器人账号等级，战场英雄的等级和装备仍由关卡表指定。账号升级阈值和奖励数值见[经验配置](../../../Config/PlayerRank/README.md)。

迁移 `023_arena_tower.sql` 建立尝试、指令、首通和钱包表。首次开始、终局与首次奖励分别记录权威审计。不同请求可以重打，首通主键 `player_id/realm_id/stage` 锁定第一次胜利，重复挑战、并发胜利和重复提交指令都不会再次发放征服点。商店读取并扣减 `arena_tower_wallet` 中的 `conquest_point`。

战斗种子、敌我快照、规则版本和逐步合法输入持久化。服务器重启后可按相同规则重新构建战斗，旧关卡表覆盖不会改变已开场对局的队伍和奖励。战斗规则不一致时返回冲突。战斗读取按已提交版本缓存；未提交的命令不会改动共享缓存。第三个侧栏按钮预留给对战记录；玩家可观看历史回放的页面和接口等后续参考确定后再接入。

服务端用例位于 [ArenaTowerTests.cs](../../Tests/ArenaTowerTests.cs)。新手强度样本使用拉斯、梅赛德丝和安洁莉卡的初始等级和星级，全部空装，自动选择合法技能；对前五关各运行三个固定种子。另逐关构造全部 100 个防守阵容并检查角色人数。MySQL 集成用例覆盖重启、越关、账号隔离、并发胜利只发一次首通奖励和重打不替换首通阵容。
