# BattleRecords

从 R83 起，`BattleReplay__PresentationArchiveId` 取本轮两个平台签名清单共用的规则标识。开战时冻结，老记录不回填。服务端继续保存原始事件、统计和结算，客户端仅在规则兼容时借用当前资源播放。服务端的 `replayAvailable` 表示记录本身的可用性，客户端还需比对自身标识。见[兼容边界](../../../Docs/Architecture/Adr/PlatformArchives.md)。

## 收录范围

只收录固定防守竞技场（`tower`）和模拟战（`arena`）。列表在分页前检查模式、区服、完成状态和参与者权限，先选编号再加载摘要，避免把整份冻结配置放入排序缓冲区。历史资源副本记录留在库中，不占列表名额。直接按旧编号请求详情或磁带返回 `404 battle_record_not_found`。资源副本结算由[副本接口](../Dungeons/README.md)按玩家归属读取。

开发预览不写公开记录；迁移 `038BattleReplay.sql` 必须先部署。编号BIGINT从1起，最少8位补零，回滚允许间隙，不截断溢出8位的编号。原SourceBattleId唯一，接受的每个操作只写一个磁带帧；持有来源战斗锁，并与权威结算/audit同一事务提交。只有完成记录对查询可见，旧战斗没有采集完整等待时间时不补造回放。

## HTTP与客户端合同

使用既有Arena Bearer会话。全部请求验证当前realm成员；列表/详情/磁带都按realm过滤。公开信息只有双方名字、头像、阵容、战斗及数值，不返回参与者内部ID、账号资料或token。

- `GET /api/battle-records?scope=mine|all&before=<id>&limit=20`：`records` 与 `nextCursor`。默认mine/20，limit为1..50，游标为严格正整数，按编号降序。
- summary：`id`数字字符串、`number`补零字符串、`mode`为arena/tower、`ally/enemy{name,avatarId}`、`outcome/turns/startedAt/completedAt/contentHash/rulesVersion/replayVersion`。`replayAvailable=false/replayUnavailableReason=presentation_archive_unknown` 表示没有固定历史签名资源身份，只能查看结果；不假称画面可复现。
- `GET /api/battle-records/{id}`：`record` summary、`initial`、`result`（均既有BattleSnapshot wire）、`seed`数字字符串、`configuration`完整catalog/阵容/装备/技能/神器规则、`presentation{catalogHash,archiveId}`。
- 模拟战（`mode=arena`）在开战时冻结 `configuration.formation`。`host/guest` 存四名英雄的最终站位，`hostPicks/guestPicks` 分别按双方选角顺序保存五个英雄 ID，`hostBannedHeroId/guestBannedHeroId` 分别指房主队伍和客人队伍中被对方终禁的英雄。详情按选角顺序标出终禁位，只为实际出战者展示战斗统计。历史记录缺少选角信息时只显示真实出战阵容，固定防守竞技场（`mode=tower`）同样保留空的第五格。详情中的 `firstPick` 为当局先选方（`host` 或 `guest`），`hostPrebans/guestPrebans` 分别保存己方预禁的英雄 ID，双方可重复选中同一名英雄。旧记录缺失时不推断先选方或预禁。列表不包含这些字段。
- `GET /api/battle-records/{id}/replay?after=-1&limit=20` 升序返回 `steps` 与可空整数 `nextCursor`，最后一页为 null。帧含 `index/side/decisionMilliseconds/totalWaitMilliseconds/serverTimeout/command/update`。update 沿用 BattlePreviewUpdate 的 snapshot/events/openingSnapshot 格式。逐页读取，禁止把公开回放作为真实 commands 重新提交或结算奖励。

普通竞技场新录制的第 0 帧只含开场，之后每次受理一条出招指令便保存对应事件及其权威快照，包括守方先手、连续行动和强制出手。自动操作记录实际出手方，等待为零，command 为空。反击、夹攻、追加和被动归入发起操作。实战和重连沿用合并回复，玩家指令表与战报分开。重复指令、读档重建不追加录像帧。投降仍为独立终帧。旧磁带可能把人机先手放在第 0 帧，或合并在上一条指令内，保留原有版本和内容。

模拟战保存双方各自首次ready的服务器毫秒；ready迟于表现兜底也记录，但不延长原决策截止。decisionMilliseconds取当前行动方ready至输入被接受前的等待，总等待覆盖该回合创建至输入时刻；无ready时按权威兜底起点记录。超时帧显式serverTimeout。它是服务端观测，包含网络/处理时差，不伪称测到玩家设备本地点击的精确时刻。

## 冻结与历史边界

事件磁带逐帧完整保存，不沿用运行中2048事件缓存截断。每帧校验事件从上一游标连续到保存snapshot，拒绝reset、缺口、重复和乱序。回放从权威磁带读，不用当前规则重算。完整seed/规则版本/配置及装备快照另存供审计。

部署 `BattleReplay:PresentationArchiveId` 为32位小写签名buildId，两个mode通过ArenaBattleCatalog冻结此值；空值允许查结果但不标可视觉回放。客户端仍须验证自己的可加载签名资源和archiveId/catalogHash匹配；历史发布按build/hash留存。服务端有hash不代表机器已留存原始资源，未匹配时禁止静默换成当前表现。

## 验证

设计与迁移见 [计划](../../../Docs/Plans/ReplayRecords.md)、[ADR](../../../Docs/Architecture/Adr/BattleReplay.md)。本轮未执行主库迁移、生产部署或Player回放，协调者另验。隔离证据保存在 `.artifacts/battle-record-review`，连接文件仅在private ACL目录，不提交。

RulesRedRestored为新接口未实现的编译失败；不是运行测试绿。TimingRed为真实晚ready丢记录1失败；修后18项纯规则/时钟/事件完整性通过。最终完整服务端 **732/732、跳过0**，见FullSql.trx/.log；真实SQL含事务回滚、来源幂等、完成前隐藏、第三方全服查看、realm隔离、分页磁带、重启不变、实际Tower及双人操作/重复请求。前置SDK定位、权限、测试单人阵容和房间清理失败日志保留，不作功能通过。

## 表现身份准入

新真实战斗请求必须携带X-Astral-Presentation，内容为启动已验签ReplayIdentity.archiveId；部署的BattleReplay:PresentationArchiveId必须为实际签名发行32位小写ID。未部署身份503/battle_presentation_unavailable；旧或缺头409/battle_presentation_changed。模拟战房间创建即冻结同字段到arena_room_draft.state，所有推进在房间锁内再次核对，不能在升级时把旧对局重新标成新发行。爬塔重试/读取/提交同样先检查已有record metadata的archiveId，拒绝在扣费前。旧战斗需重开，Leave仍可用。

记录列表/详情/磁带是只读历史接口，不受当前发行准入要求限制；播放历史仍需加载其原签名同母包资源。此头不替代Bearer/session/realm权限。无需新迁移；038结构及旧checksum不变。

本轮独立库真实SQL准入回归26/26，完整.NET/SQL761/761、0跳过；证据.artifacts/battle-record-review/AdmissionRegression.trx及FullAdmission.trx。客户端HTTP纯源码7/7、归档实际pointer与跨源HTTP25/25分别在AdmissionClientVerified.log、ArchiveProofVerified.trx。普通Unity/最终Player、历史包真实渲染和主库迁移另由交付验收，不由这些测试替代。


## 2026-12-05 模拟战狂热规则23

configuration.frenzy保存完整profile、阈值、万分比及项目计数/数学策略；录制与恢复校验组合内容身份。FrenzySqlTests实际覆盖冻结规则、双方操作等待、服务重启和分页重放。未采集历史不补造，旧数据与部署迁移边界维持既有约定。

实际命令与原始TRX：`.artifacts/FrenzyReview/MinimalCommit/RunServer.ps1`、`Results/PureRule23.trx`；固定HEAD输入、候选SHA及依赖边界见同目录`Paths.json`、`ServerTreeManifest.json`。仅隔离MySQL验收，不触玩家库，未打包或部署。
