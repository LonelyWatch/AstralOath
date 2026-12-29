# AstralOath.Server

## 常驻召唤与远端同步

[常驻召唤清单](../Docs/Delivery/CovenantPool.md)列出弗里蒂斯档期的 168 名候选与排除依据。普通英雄券和自选箱共用召唤资格。排期配置随主机嵌入，远端更新须部署重新构建的服务端，保留原有数据库和运营排期。本项没有新增迁移。

## 战斗规则与工作区联调

新开副本与固定防守竞技场使用规则 43，恢复时按已保存的摘要选择原规则与选敌策略。模拟战与本地预览使用共享自动策略。新增的效果拒绝类型需要与对应战斗业务程序集一起更新，旧规则继续发送旧类型。详见[战斗执行说明](../Docs/Development/BattleExecution.md#规则-43-的死亡与状态事件)。

Windows 正式服可通过 `Ops/StagePack.ps1 -LiveIp` 在完整服务目录生成 `Start.cmd`。首次确认协议后自动申请证书、启动独立 MySQL、游戏服和仅本机可达的管理页。日常启停、私有数据、注册邮箱与签名资源见[双击启动说明](../Docs/Delivery/IpTls.md#双击启动)。

正式公网 IP 证书的组包、签发、自动续期及热加载见[配置手册](../Docs/Delivery/IpTls.md)。`renew-ip` 可以单独检查签发状态，运行中的游戏服会自动读取有效的新证书。

正式双端准备请先看[发布清单](../Docs/Delivery/ShipPrep.md)。`Ops/Publish.ps1 -IncludeAdmin` 将游戏服务与单机管理页分开输出，游戏服可按[只读资源分发](Host/Content/README.md)同时提供两个平台的签名资源。

Windows x64 隔离预演可用 [StagePack.ps1](Ops/StagePack.ps1) 组装便携运行环境。[StageHost](Ops/StageHost/Program.cs) 仅使用随包运行库和私有数据库，检查游戏服和后台后等待回车停机。验包、复用、测试与生产边界见[离线预演](../Docs/Delivery/ShipPrep.md#离线预演)。

[启动检查](Ops/StageHost/Stage.cs) 按游戏程序集内嵌的迁移文件名逐项比对。离线和正式首次启动均核对空库玩家数、内置卡池编号和两项已启用的邮件活动（每日任务、新人欢迎礼包）。已有数据库允许保留运营编辑的活动与排期。新增内置邮件活动时同步调整首次启动的预期编号和[双次预演测试](../Tools/Tests/StageHostTests.ps1)。

### 首次开服邮件配置

在新正式实例初始化数据库前，可将已核准的 `Campaigns.Fresh.json` 原件放入服务器私有目录 `%ProgramData%\AstralOathLive`。启用资源等待时先放该文件和发信配置，最后放 `Delivery.json`。未放入活动文件时维持上述两项内置邮件活动。旧实例日常重启不会因新增或更改此文件而重新导入。

[首次导入](Ops/StageHost/Campaigns.cs) 只接收 SHA-256 为 `C3D087CF4C4EECD6999E1CD1D0F92C882B4029DEDC2A707D4918FC14C8EA4B18` 的五项纯配置，含开服邮箱奖励、新手月光自选和竞技场、骑士团、活动三项每日补偿。启动器先核实空库和内置活动，经回环管理页登录、预览全部配置后按原编号新建缺少项。所有回读结果、零受众及零投递记录通过后才启动游戏端口。邮件后续按玩家登录条件生效。

首次导入中断后保留同一实例的 `Campaigns.Pending`，修复原因后重启即可重试。已有账号、配置冲突、版本改动或文件摘要不符都会阻止待处理导入，不覆盖后台修改。请勿自行创建或复制待处理标记。仅在专用全新离线副本上，可给 `Tools/Tests/StageHostTests.ps1` 增加 `-CampaignFile <已核准原件路径>` 演练文件拒绝、重试和复用。

[本机运营后台](Admin/README.md)以独立进程监听 127.0.0.1 的 7729 端口，查询开发数据库，发奖复用本机游戏服的邮件命令。启动脚本为 [StartAdmin.ps1](../Tools/StartAdmin.ps1)。[边界说明](../Docs/Architecture/Adr/LocalAdmin.md)。

## 2026-12-19 商店、邮箱与神器出售

`071Shop.sql` 增加召唤券回执和物品登记。六份附加目录见 `Config/Shop`。购买由服务端校验报价版本、当前时段、等级、余额和限购，并在同一事务内登记订单与奖励。升级礼包每档免费一次，跨过门槛后 7 天有效，邮件可领 30 天。缺少历史升级流水的旧角色按账号创建时刻计算。代金券可由奖励发放，兑换天空石只消耗游戏内代金券。

知识罐按月限购，UP 神器跟随当期召唤，常驻神器按配置 28 天轮换。4 至 5 星券配置五星概率为 15%，同星候选平分。随机券与自选箱使用不同的模板校验，重复请求复用已保存的结果。批量出售神器整批检查实例、锁定和配戴状态。回归见 `CommerceFlowTests`、`ArtifactInventoryTests`、`WalletExchangeTests` 和 `DungeonSweepTests`。

[签到服务](Host/Attendance/README.md)维护独立的萌新 14 天签到和梅露铃 28 天签到。萌新签到在玩家进入大厅时按账号等级向邮箱发放奖励。[调整每日奖励](../Config/Attendance/README.md)

模拟战在开战事务提交后通知房间。双方确认阵型和阵型超时均会触发通知。观众通过 `GET /rooms/{id}/spectate`取得公开快照和后续事件，不能代替选手准备或操作。

召唤的并行卡池、开放时间、当期英雄、星级分组、支付币种和预览场景由[召唤配置](Host/Summon/README.md#配置-up-池)管理。启用[神秘分档自选](Host/Summon/README.md#神秘召唤)与[月光强化召唤](Host/Summon/README.md#月光召唤)前，执行完整迁移至 [078SummonPools.sql](Host/Foundation/Migrations/078SummonPools.sql)。卡池配置随 Host 构建嵌入，修改后需重新构建并重启服务端。

英雄转职复用背包养成接口和天空石钱包。启用前应用 `064HeroSpecialty.sql` 并随服务端构建嵌入[转职表](../Config/HeroRelease/Specialty.json)。报价字段、确认参数与失败处理见[背包与养成](Host/Inventory/README.md#切换英雄转职形态)。

## 资源副本

账号会话下的 `/api/dungeons` 提供七类各八档、敌情、独立编队、开场、命令、扫荡、只读结果与放弃。每关首次实战通关后永久解锁扫荡，无额外等级要求。数值入口为 Config/Dungeons。区服当前配置在数据库内读取，开场后按冻结记录恢复，不能以改表修改历史战斗。装备按 Config/Equipment 的原表或明确推算规则生成。存储、接口及升级方式见[副本服务端](Host/Dungeons/README.md)。


## 2026-12-05 兑换与公开观战的合并核验

CommerceCatalog统一钱包/一般/天空石目录的revision；兑换收据以完整意图指纹幂等保存，扣款、限购、库存和操作审计同事务。迁移044新增收据并保留超过自然上限的旗帜；友情旗帜的不同入口共享每日额度。现金目录仅展示，服务端拒绝cash命令。

观战API校验房间权限，只输出公开选禁/战斗快照及续读事件；隐藏选择、预禁用与未公开阵位不泄露。状态推进有服务器自己的Tick所有权，取消读请求不会推进或结算。当前Main Rules24+B05+本轮购买/观战源码在隔离MySQL实际2032/2032、0跳过，库/进程/临时凭据已清理；原TRX与源边界见[本轮验收](../Docs/Delivery/CommerceSpectate.md)。不等于已部署或多个原生账号在线对局。

最终精确451业务树Run7十三门实际全过（Server1876通过/126DB条件跳过，State15/15为同TRX子集）；独立真MySQL首次2001通过/1Mail503失败，原因未定位，同源码同max100/redo16配置B复跑2002/2002零跳过仅说明未再现，不宣称修复或归因容量/死锁。下次复现保留最小错误码诊断，本轮不加新代码。历史工作区2032/2032与本次纯树分开记录，数据库已停并清理临时凭据。

钱包用 `GET /api/wallet/exchanges` 读取旗帜和体力报价，商店用 `GET /api/shop/catalog?category=arena|normal|skystones` 读取目录。`POST /api/wallet/exchanges` 和 `POST /api/shop/exchanges` 接收 `requestId/offerId/quantity/revision`，返回固定收据和 `page`。重试读取原收据后才重新校验目录，旧 `GET /api/shop/arena` 保留为竞技场目录别名。[商店配表及回归](../Config/Shop/README.md)

## 英雄阶段开放

`Config/HeroRelease/Timeline.json` 随 Host 嵌入，给英雄列表、新编队和挑战、竞技场选角、召唤、邮件和开发发放统一应用开放分界。角色实例、资产和冻结回放保留。[配置、双方阵容与来源](../Config/HeroRelease/README.md)

## 账号等级与体力

迁移 039 新增账号等级规则表、逐级表和体力时钟，040 移除独立起始体力字段。Rank 按累计经验和实时配置推导，达到最高 Rank 后仍累计总经验。新号首次结算按 Rank 1 上限发满体力，默认 150。自然回复每 240 秒 1 点，账号上限在 Rank 1–70 随表从 150 增至 312。跨级按每个新等级的上限逐级返体，竞技场结算、账本和审计同事务。两次迁移保留已有经验和体力余额。

原有 `/api/mail/summary`、竞技场关卡列表和玩家资料字段沿用。运营提交数据库配表后，下次业务请求使用新规则。启用新 Host 前在目标库按序迁移。玩法服 7852 和现有分发包仍沿用原版本。[参数、数据来源与操作](../Config/PlayerRank/README.md#运行配置)

## 战斗记录与回放

`/api/battle-records` 只提供固定防守竞技场和模拟战的本人或全区记录、双方阵容、结算和回放。迁移 `038BattleReplay.sql` 提供记录与逐步事件表。编号按开场顺序分配，至少显示八位，仅已完成的对局可查。列表默认 20 条，上限 50 条，使用编号游标。历史副本记录不再公开，新的副本不分配回放编号。详见[回放协议](Host/BattleRecords/README.md)和[副本结果](Host/Dungeons/README.md)。

## 英雄养成

新增英雄的强化费用和觉醒说明通过 [050HeroRelease7.sql](Host/Foundation/Migrations/050HeroRelease7.sql) 追加到 `hero_growth_skill_cost_config` 与 `hero_growth_awakening_config`。部署配套 Host 前，先停止访问同一库的旧版服务，再通过既有 `migrate` 入口按序应用前序迁移及 050，随后启动与客户端战斗目录、共享规则配套的 Host。[迁移命令](../Docs/Development/Server.md#从源码启动)

迁移由 `Tools/HeroGrowth/BuildSeed.py --hero-batch <批次JSON> --output <新迁移路径>` 生成，可附加 `--check` 校验。保持已应用的 013、032 及其他历史迁移原文；新增配置不覆盖目标库已有同键运营值，也不发放英雄或材料。运行时费用继续读 MySQL，客户端表现资源不承担养成价格配置。[追加配置说明](../Tools/HeroGrowth/README.md#英雄批次的追加养成配置)

`GET /api/inventory/growth` 读取账号的物品分类、数量和金币。对 `/api/inventory/heroes/{instanceId}/growth` 发起 GET 可查询所选英雄的经验门槛、升星、六阶觉醒和各级技能价格。POST 接受 `level`、`promote`、`ascend`、`awaken` 或 `skill`，带唯一的 `requestId`。服务端检查归属、库存和条件，在同一事务中记录扣款、英雄状态和审计。背包、签到、邮件和开发 GM 使用同一份材料库存。

迁移 031–034 新增配置与英雄实例状态，已有未训练英雄从零经验、零觉醒和零加点开始。数据库中修改经验、物品值、星级上限、用量或金币后，下次读写立即使用新值。逐阶战斗属性与机制来自双方同版的共享战斗表。[配置与原始资料](../Tools/HeroGrowth/README.md)

R57 增加迁移 035–037。035 仅调整默认企鹅和花的背包排序，保持运营已改的顺序。036 只替换两种灵药的原默认说明。037 在 `hero_growth_item_config` 增加 `type_label`，并登记制作材料「亚图斯阿纳克外壳」，已有同编码配置保持原值。接口的物品投影增加 `typeLabel`，旧配置默认为空，客户端用它显示详情类别。配置不发放免费库存。独立恢复库实测 034→037、重复运行、运营覆盖值和迁移校验和拒绝，73 张原有表的数据保持；服务端 717 项测试通过。[R57 修订与验证](../Docs/Delivery/R57Visual.md)

竞技场机器人比玩家先出手时，首次读取战斗也能取得出手前的权威快照。第 32 关的开场团灭和玩家行动后落败均有回归用例。[开局事件与重连](Host/ArenaTower/README.md#http)

梅露铃签到使用迁移 029 的领取记录和迁移 030 的 MySQL 日程、物品配置表。调表在下一次请求生效，已领格子保留实际发放的物品及数量。余额、签到和操作审计在同一个事务写入。[签到行为和接口](Host/Attendance/README.md)

竞技场使用预设队伍、账号经验和旗帜。迁移 028 下线快速挑战模式，保留历史战局及指令。请先停止访问同一游戏库的旧版服务，再用新主机的 `migrate` 迁移并启动。手动挑战沿用玩家会话和原请求号，相同请求恢复已创建的战局。[竞技场行为和接口](Host/ArenaTower/README.md)

固定防守竞技场新增迁移023。服务端冻结真实装备与出战阵容，执行玩家技能与防守 AI，按账号串行确认首通、段位及征服点。见 [配置、HTTP 与重打/并发行为](Host/ArenaTower/README.md)。

## 玩家资料、好友与公共频道

[好友系统](Host/Social/README.md#好友)支持按公开 UID 或昵称查询同区玩家、刷新推荐、发送和撤回申请、接受和拒绝申请、解除好友关系。上线前执行完整迁移至 `070Friends.sql`，按[运行权限](Host/Foundation/README.md)更新运行账号。

新增公开玩家UID：游客/注册身份创建事务即分配随机且不重复的10位数（1000000000–9999999999），MySQL独立 `player_public_identity` 唯一约束与有界冲突重试，内部GUID/鉴权不变。Profile新增字符串 `uid`，`GET /api/profile/uids/{uid}` 为有效Bearer提供同区服的精确玩家资料查询，沿用他人隐私。候选启用前必须用完整 `migrate` 应用021及其C#一次性初始化，先停旧身份写入、备份，给运行账号新表SELECT/INSERT；仅执行SQL文件不能补齐旧玩家/资料回执。无需清空测试数据，重建空库也沿同一初始化链。新增6项UID及完整683/683真实隔离MySQL通过，另实际020→021/重入演练保持UID不变。准确格式、数据影响、前后证据及未部署边界见 [Social公开UID](Host/Social/README.md#公开uid分配与迁移2026-11-28)。

新增 [Social模块与准确API契约](Host/Social/README.md)，资料读取复用本人/他人投影，支持免费改昵称/查重、50字问候语、双战绩可见开关、真实头像/库存代表摘要。账号等级按经验计算，未开放的榜单返回 `available=false`。公共聊天独立于竞技场房间，按服务器realm+频道1–9999隔离，支持文字/67目录表情、游标/长轮询/NDJSON、收藏与通知偏好；默认频道1，骑士团广播不冒充实现。

候选服务启用前需专用身份依次应用新增迁移018/019/020（新增八表SELECT/INSERT/UPDATE），旧同名不清洗、不对原列加UNIQUE；Entry初始身份/首次入区与Social改名通过同一数据库名字键仲裁，登录凭据与稳定ID不变。公共频道从分配ID至提交持有独立channel数据库X锁，避免乱序提交永久漏游标，不串行其他频道。写入/幂等/审计同事务，audit不存自由文本，通知四字段缺失400。隔离MySQL实际Social32/32、完整Server677/677通过0跳过，含真实15秒Token复核断流；RED与GREEN收据在 `.artifacts/home-profile-chat-review/server-tests/`。本轮未迁移主库、替换主服务或分发；客户端视听另行验收。[计划与参考边界](../Docs/Plans/HomeProfileChat.md)。

2026-11-27新增游戏内邮件，入口为 [Mail模块](Host/Mail/README.md)，唯一目录 [Config/Mail/Catalog.json](../Config/Mail/Catalog.json)，新迁移017（未修改已应用011–016）。按owner→mailbox→delivery顺序锁定，同一个MySQL事务提交领取、真实钱包/材料/行动力、英雄/神器/装备实例、图鉴、回执、版本outbox和审计。收件上限100；历史为最近90天与最新100条的交集，裁剪查询不删除防重账本。打开详情只记已读；服务端UTC到期与权威领取才释放收件容量。

玩家 `/api/mail/catalog`、`summary`、`inbox?cursor=&limit=`、`history?cursor=&limit=`、`{deliveryId}`、POST `claim`/`claim-all` 和NDJSON `events` 均使用Arena Bearer与固定已选区服。列表默认50，最大100；稳定游标由服务端生成。单领请求 `{requestId,deliveryId}`；批领 `{requestId,deliveryIds}` 固定最多100封快照，GM始终略过。每封多附件原子；批领仅对已领/过期/GM及受控容量或安全上限失败跳过，不吞数据库异常。无可领取返回409 `no_eligible_mail`。成功回执包含claimed/skipped、合并rewards、affectedKinds、summary及表现标识；同请求重试回原回执，同ID改参数409，同封换ID也不能再发奖。

`summary.energy` 返回体力余额、按当前 Rank 配表计算的自然上限、保险上限及独立 `revision`。体力版本基于资源流水版本，再加上自然或保险上限切换产生的版本增量。`summary.balances` 继续使用现有资源流水版本，水晶读实际 skystones 钱包。材料、时钟和钱包在同一账号锁下读写，资源变动独立于邮件版本。旧成功回执仍按原值重放，客户端可重读摘要。邮件可超过自然上限，GM 和竞技场商店使用同一体力账本。奖励规格在投递时冻结，同类材料合并入账，装备一封内使用统一 `source_index`，钱包和实例来源为 `mail-<deliveryId>`。

开发自发仅在Development+回环listener注册 `/api/development/gm/mail/preview` 与`send`。前者接受模板、普通/GM、标题正文、发件人与附件/天数覆盖，后者仅 `{requestId,previewId}`；额外收件、区服、scope或其他未知字段400。身份只从当前Bearer取；正式或非回环Host404。发信只产生邮件，收信才发奖励。服务端运营只用本机 `mail preview/confirm/status/retry` 和 [中文Mail.ps1](Ops/Mail.ps1)，没有运营HTTP；IDs/白名单/显式全区恰选一项，黑名单只做减法，整区冻结已进区注册玩家。确认最多一批，断进程后worker续投，满箱只允许原批重试且不延到期。区服名册由选服同事务维护，迁移从曾进区注册账号回填；游客仅可自发，不混入全区名册。

事件流先订阅后sync，后续只送版本；每次发送及15秒心跳复验Bearer，令牌轮换关闭旧流。mailbox.version与outbox在同一owner事务提交。MySQL自增outbox ID不是提交顺序，因此每Host仅对当前活跃订阅owner按最多100人的公平批次读取已提交mailbox.version，Hub独立高水位只推更高版本并合并慢连接。该校准完整覆盖跨账号乱序提交，重启只读当前header、不重放全历史、不删除全局outbox，也不需要新增consumer×outbox确认表。最后一个订阅关闭同时移除owner高水位；重新订阅以首次sync和最新header校准。后台和读取都纠正到期。权威审计键为 `mail.delivery`、`mail.claim`、`mail.batch.confirm`、`mail.batch.retry`、`development.gm.mail.send`，不包含标题、正文、名单原文或凭据。

本轮独立MySQL schema为 `astraloath_mail_qa_20261127`，初次路由/事务失败、过期修正、溢出与null失败和最终回归证据位于 `.artifacts/mail-system-review/server/`。首轮完整Server回归641项实际通过（Mail42项），均启用真实MySQL，无跳过，结果为 `server-full-final.trx`。Production真实CLI冻结/名单/确认、隔离`.6` Host断批重启接续亦有 `cli-live.json`、`host-restart.json`；恢复脚本曾在等待启动子进程返回处阻塞，续投结果由独立SQL/Host状态复核，未把脚本退出记为通过。`.4`既有服务和库未修改。客户端画面/声音、签名包及分发由整轮交付另验，本节不把API通过等同视听还原或已分发。

独立复审后新增四项回归，最终当前源码完整645/645通过、0跳过（`server-review-final.trx`，Mail46项）。`review-red.trx`先实际复现跨账号outbox乱序漏发、大写GUID已读未保存、资源摘要缺独立revision三项失败；修后`review-green.trx`三项通过，另验证205活跃owner分三批100/100/5全部收到。新Release候选SHA-256为`ECC7FF4BADBEF6F6B85D28E637F5E044755420E489727C1CCA56DF97C97F614A`，隔离`.6`PID41392；`qa-review-fixtures.json`记录新Host真实GM同邮箱版本资源变化、金币/天空石、规范ID持久已读、领奖与218ms版本事件。启动脚本改用仅继承NUL/日志句柄的隐藏原生进程，`start-return-green.json`实际capture调用1.703秒退出0；旧阻塞证据保留，不抹去历史失败。以上仅后端候选服，不代表客户端已分发。

复验示例（私密连接仅从忽略目录读取，勿输出）：在仓库根先初始化 `Tools/ProjectEnvironment.ps1`，设置 `ASTRALOATH_MYSQL_TEST` 为独立连接，再用 `.tools/dotnet/dotnet.exe test Server/Tests -p:TargetPlatformSdkPath="$((Resolve-Path -LiteralPath .tools).Path)" -p:TargetPlatformDisplayName=Windows --logger "trx;LogFileName=server-full-final.trx" --results-directory .artifacts/mail-system-review/server`。SDK7.0探测会尝试读取受限C盘目录，因此Windows示例显式给出所属工程的SDK探测目录；NuGet漏洞源离线警告不代表依赖升级，锁定包仍实际还原/编译。

2026-11-26：迁移016为独立副属性行新增nullable `enhancement_count`。新生成初始掷值不计次数，既有词条每次实际强化+1，新解锁为0；GM合法配方保存Rolls-1，计数随数值同事务提交及幂等重放。响应新增`enhancementCountKnown`，已知才输出`enhancementCount`，不根据属性值反推旧GM次数。旧+0可确认0；旧+N只有完整唯一且无未来事件的历史才恢复，否则未知。迁移重入通过，迁移专用连接允许脚本变量，业务连接不变。完整服务端599项、独立候选服API的计数/强化/幂等/同类GM余额重读通过。[本轮细节及数据库状态](../Docs/Delivery/EquipmentFollowup.md)

战斗响应中的 `cooldownReduction` 随技能结算给出实减的回合数。菲奥雷托满专注使用「蝴蝶斩击」时，三技能未强化减少 6 回合，强化到 +3 减少 5 回合，两种情况下剩余值均为零。旧响应缺少该字段时，新客户端按零读取。[战斗复核](../Docs/Delivery/BattleFollowup.md)

开发版 GM 在回环地址的 Development 游戏服注册 `GET /api/development/gm` 与 `POST /api/development/gm/actions`。已有会话的任一账号可查看和设置自己的目录余额（含装备/饰品强化材料），按目录发放英雄、神器及训练装备。绝对余额的范围为 0 至 10 亿，每次发放 1 至 10 件。账号取自 Bearer 会话，服务端在同一账号锁和事务内检查容量、登记请求、写库存及审计。同一请求 ID 的同参数重试读取当前结果，参数冲突返回 409。正式环境和对外监听不注册这组路由。测试入口为 `DevelopmentGmTests`。

共享战斗规则会随反击动作回传实际触发来源；查尔斯反击状态和技能被动反击分别回归。[动作事件与客户端表现](../Docs/Delivery/BattleActionRecovery.md)

装备分数从当前主副属性计算。服务端测试直接调用与客户端同源的共享方法，用六组国服实录数值校验。现有库存协议已包含计算所需字段。[装备评分与取整](../Shared/ComAstraloathShared/README.md)

## 开发 GM 自定义锻造

新目录只宣传源规则可支持的70/85级稀有/英雄/传说。`forgeRules.enhancementRulesVersion` 由新客户端随配方 `rulesVersion` 提交，主属性按 `MainValues[enhanceLevel]`，副属性按 `GradeRanges` 的当前品质范围及掷数/开放时机检查，发放带来源profile。旧请求不带版本时仍走下述历史近似规则以兼容旧回执，不获得可强化profile，不将旧属性静默迁为新曲线。[源表、精度/经济策略与 API](../Docs/Development/EquipmentEnhancement.md)

### 未带版本的旧客户端兼容配方

开发端读取 `GET /api/development/gm` 的 `forgeRules`，按服务端给出的部位、等级、品质、套装、主属性和副属性范围填写配方。提交到 `POST /api/development/gm/actions`，动作是 `forgeEquipment`，`key` 为六部位之一，`value` 为生成件数（1 至 10）。`forge` 包含 `itemLevel`、`enhanceLevel`、`grade`、`setId`、`mainKind`、按解锁顺序排列的 `substats[{kind,value,rolls}]`。15 级训练装备仍用原有 `equipment` 动作按模板发放。

70 和 85 级可选 +0 至 +15，90 级仅可选 +15。套装可选速度或暴击。武器主攻击，头盔主生命，铠甲主防御。项链、戒指、鞋可选攻防生的固定值或百分比，项链另可选暴击率和暴击伤害，戒指另可选效果命中和抗性，鞋另可选速度。武器副属性排除防御及防御百分比，铠甲副属性排除攻击及攻击百分比。主副属性和同件副属性不能重名。每项主属性值为该档的 `mainBase + mainStep × enhanceLevel`。有 `rolls` 次掷值的副属性，数值必须在 `rollMin × rolls` 和 `rollMax × rolls` 之间，并符合 `step`。接口的百分比数值以基点表示，100 基点为 1%。各档数值以项目的 [DevelopmentEquipmentForge.cs](Host/Inventory/DevelopmentEquipmentForge.cs) 为准。

各档计算可直接用等级索引 `r` 复算，70、85、90 级的 `r` 依次为 0、1、2。`e` 为强化等级，百分比行以界面显示的百分点表示。以下范围为单掷的上下限，单位均为整数。

- 固定攻击主属性为 `60 + 20r + (22 + 4r)e`，副属性每掷为 `12 + 2r` 至 `22 + 4r`。固定生命主属性为 `280 + 80r + (110 + 20r)e`，每掷为 `65 + 10r` 至 `115 + 15r`。
- 固定防御主属性为 `40 + 10r + (15 + 3r)e`，每掷为 `10 + 2r` 至 `20 + 2r`。速度主属性为 `6 + 2r + 2e`，每掷为 `1 + r` 至 `3 + r`。
- 攻防生百分比、效果命中和抗性的主属性为 `8 + 2r + 3e`，每掷为 `3 + r` 至 `6 + r` 个百分点。暴击率主属性为 `4 + r + 3e`，每掷为 `2 + r` 至 `4 + r` 个百分点。暴击伤害主属性为 `10 + 2r + 4e`，每掷为 `3 + r` 至 `6 + r` 个百分点。

每个品质的四个副属性槽按强化等级开放，0 表示初始开放。普通为 [3, 6, 9, 12]，高级为 [0, 3, 6, 9]，稀有为 [0, 0, 9, 12]，英雄为 [0, 0, 0, 12]，传说为 [0, 0, 0, 0]。普通的解锁顺序由本项目设定。每个 +3 里程碑只增加一掷，用于解锁新词条或提升已开放的词条。全件掷数须等于初始词条数加强化等级整除 3，较晚解锁的词条还要共享其后可用的里程碑。例如英雄品质第 4 条于 +12 获得 1 掷，到 +15 最多有 2 掷。高级至传说的开放顺序参照[工具作者公开记录](https://github.com/meowyih/meowyih.github.io/blob/master/epic7-gear/README.md#number-of-substats-for-different-gears)。

请求只向当前认证账号发放。配方不合法返回 `400 invalid_gm_forge`，数量非法返回 `400 invalid_gm_action`，装备容量不足返回 `409 equipment_inventory_full`。账号锁内一次提交库存、库存版本和审计。配方纳入请求摘要，同 ID 同配方重试不会重复入库。开发路由、旧训练发放、并发重试、容量回滚和锻造规则的 15 项服务端测试已通过，含隔离 MySQL 用例，报告位于 `.artifacts/equipment-manage-followup/server/all.trx`。Windows 开发母包内的实际发放和库存刷新需另行验收。

## 服务端运行与测试

.NET 10 模块单体入口位于 `Host`。Foundation 模块持久化 Echo 请求并提供健康检查，`Tests` 覆盖协议和真实 MySQL 集成。开发、迁移和运维命令见 [服务端开发手册](../Docs/Development/Server.md)，模块边界和数据访问决定见 [服务端架构](../Docs/Architecture/Server.md)。

战斗验证入口按房间串行处理两侧命令，并通过事件游标与快照续接。它使用构建时嵌入的 Luban 战斗快照，只在本机 Development 显式开启。启动与请求协议见[战斗第三步](../Docs/Development/BattleExecution.md)。

战斗规则版本为 15，当前 60 名英雄使用同一权威内核。客户端与服务器需携带同一生成配表。挑衅引起的强制 S1 由房间在同一锁内自动提交。响应可能带连续多条命令的事件和最后快照，客户端以下一个 `lastCommandSequence + 1` 发新命令。重试返回当时的原快照和事件，按事件序号续接。

标准战斗每队最多 80 点魂力。SoulChanged 携带变更后的绝对值，客户端每 10 点显示一个完整魂。燃魂仍由接受的指令和权威魂力余额决定。

战斗单位快照可选带 `resource`，记录专注或斗志的类别、当前值与上限；`ResourceChanged` 事件携带更新后的绝对值。行动值仍走原有回合顺序。受击资源消耗按权威攻击计算，客户端源动画可以呈现多个 HIT。[字段与范围](../Docs/Delivery/BattleUnitFeedback.md)。

`UnitRevived` 事件携带复活时的当前及最大生命。复活目标校验、状态周期与追击在共享内核执行。联机单位快照的 `awakenings` 是角色实例的觉醒数。副本和竞技场关卡根据存档的完整规则摘要还原自动选技，新局优先考虑可用的群体复活。[判断与续战](../Docs/Development/BattleExecution.md) · [本批规则与边界](../Docs/Delivery/Roster2130.md)

## 模拟战目录、房间与竞技场聊天

房间选禁设置和当前回合候选的写入、读取及迁移见[联机选禁与入场](../Docs/Development/ArenaDraft.md)。

启动前用原有迁移入口应用 `002_arena_rooms.sql`、`003_game_operation_audit.sql`、`004_arena_chat_stickers.sql`、`005_arena_room_member_lease.sql`。服务运行账户需要 `arena_player` 的 SELECT/INSERT/UPDATE（`FOR UPDATE` 行锁需要 UPDATE 权限），`arena_room` 的 SELECT/INSERT/UPDATE/DELETE，`arena_room_member` 的 SELECT/INSERT/DELETE，`arena_room_member_lease` 的 SELECT/INSERT/UPDATE，`arena_room_message` 和 `arena_room_message_sticker` 的 SELECT/INSERT，以及 `game_operation_audit` 的 INSERT。服务启动沿用 `Server` 的现有监听和 TLS 约束。本机明文开发入口默认为 `http://127.0.0.1:7728`，可通过 `Server__Port` 覆盖端口。其他地址使用 HTTPS。

- `POST /api/arena/sessions` 用 `{displayName, avatarId}` 创建独立访客会话。返回 `{token, player}`，后续请求使用 Bearer。服务端持久化随机令牌的 SHA-256，返回给客户端的明文令牌需要由客户端保存以便重连。
- `GET /api/arena/rooms` 支持 `visibility=all|public|private`、`sort=recent|players`、`direction=asc|desc` 和 `query` 名称搜索，返回排序后的前 100 个房间。默认 `sort=recent&direction=desc`。按人数排序的同人数房间优先返回较新的房间。私密房只返回密码标志。创建房间用 `POST /api/arena/rooms` 提交 `{name, password, allowChat, rule}`。名称最多 28 个 Unicode 字符，设密须四位 ASCII 数字，服务器只保存带随机盐的 PBKDF2 摘要。
- `GET /api/arena/rooms/current` 可使用同一个令牌恢复当前房间，无房间时返回 204。成员用 `GET /api/arena/rooms/{id}` 查询状态，用 `POST /api/arena/rooms/{id}/join` 携带 `{password}` 入场，用 `POST /api/arena/rooms/{id}/leave` 离场。每人同时属于一个房间，每房最多 50 人。成功读取房间状态、重新入场或发送聊天会续租成员，旧客户端使用的房间状态接口仍然适用。成员租约为 60 秒，同一成员的租约写入间隔至少 10 秒。服务每 10 秒扫描过期房间。手动刷新目录也会处理已到期房间。进程中止或网络断开超过租约后，成员由服务端回收，后续读取返回 403 `not_in_room` 或 404 `room_not_found`。正常离开或房主租约到期时，房主转给最早加入仍活跃的成员，末位成员离开或过期即删除房间和聊天。迁移为已有成员提供一次完整 60 秒宽限。服务端会话身份与房间租约独立。
- `GET /api/arena/rooms/{id}/messages?after=...` 使用消息 ID 游标，初次最多返回最近 50 条，续读最多返回 100 条。`waitMs` 可选，范围为 0 到 8000。提供正数时，已有消息立即返回，暂无时在同一服务实例中等待已提交消息的通知或超时，然后查询 MySQL。等待期间释放数据库连接。省略该参数或传 0 保持即时查询。成员可通过 `POST /api/arena/rooms/{id}/messages` 提交 `{text}` 或 `{kind:"text",text}`，最多 240 个 Unicode 字符。原版表情使用 `{kind:"sticker",stickerId}`，稳定 ID 见 `Host/Arena/ArenaChatStickers.txt`。响应包含 `kind`，表情消息同时返回 `stickerId` 和空 `text`。旧文本记录读取为 `kind=text`。服务器对两种消息使用相同的成员资格、房间聊天许可和频率校验。表情数据随消息清理，只接受 67 个原图标识。操作审计不保存正文、表情 ID 或资源路径。该频道对应当前竞技场房间。
- `POST /api/arena/telemetry` 需要访客会话，接收 `{eventId,name}`。客户端生成非空 N 格式 GUID，并按操作使用 `directory_refresh`、`directory_filter`、`directory_search` 或 `create_dialog_open`。同一主体重复提交同一 ID 返回 204。接口限制请求体和来源请求频率，只接收明确字段。客户端以尽力方式提交。
- 模拟战的房间准备与设置通知依赖迁移 `008_arena_room_ready.sql`。设置真实变动时，服务端在同一事务中保存配置、清除准备并追加对应系统通知；通知随聊天游标广播。支持准备的客户端在开局请求中声明需要客席准备。

- `game_operation_audit` 保存语义操作、服务端时间、主体类型和内部 ID，以及有需要的对象类型和 ID。服务器在创建、实际加入、实际离开、成员租约到期和发送聊天成功的业务事务内写入权威留痕，重复加入、重复离开和失败请求不产生成功记录。客户端观测点包含 `client_event_id`，权威记录该字段为空。表不包含玩家名称、密码、聊天内容、搜索词或 IP。房间被清理后留痕仍可查询。访问日志的人使用独立只读权限。归档和保留期限由运维在上线前配置。
- 房间记录五种规则。基本规则的选禁及对战链路见下节。

使用忽略目录中的专用测试配置设置 `ASTRALOATH_MYSQL_TEST`，执行 `dotnet test Server/Tests --filter FullyQualifiedName~ArenaRoomTests`。覆盖两会话的房间发现、公开过滤、错误密码、重复入场、并发入场、房主转移、跨服务重启恢复、聊天读写与禁聊。

### 房间实时通知

房间成员用竞技场 Bearer 连接 `GET /api/arena/rooms/{id}/events`。响应为 `application/x-ndjson`，每条 JSON 独占一行并立即刷新。服务端先登记订阅，再校验成员资格，首次连接及重连的第一条消息均为 `{"kind":"sync"}`。客户端据此读取自己的房间、草案与聊天快照。

- `room` 表示已经提交的成员进出、房主移交、租约回收、准备状态、房间设置或选禁开始。客户端重新读取房间和本人的草案视角。
- `chat` 表示文字、表情或系统通知已提交。客户端按最后收到的消息 ID 查询后续历史。房主修改设置时，同一事务产生的两个通知依次为 `room` 和 `chat`。
- `heartbeat` 每 15 秒重新验证身份和成员资格并续租。房间动态变化时仍执行这个周期。退出、租约失效或会话失效会关闭连接。新连接缺少身份时返回 401，非成员返回 403，房间已清理时返回 404。

订阅由当前服务进程按房间管理，等待通知期间释放数据库连接。每个订阅只保存待刷新的两类标记，读取缓慢时合并同类通知。服务重启、跨实例写入和网络中断由客户端重连及周期性重新读取快照校准。原有房间读取、消息游标和聊天长轮询继续供旧客户端使用，无新增数据库迁移。

在隔离库执行 `dotnet test Server/Tests --filter FullyQualifiedName~ArenaChatWaitTests` 可复验双会话推送、设置系统消息、租约清理、重连初始同步及旧聊天长轮询。

2026-11-21 用本机独立 Kestrel 和 MySQL 8.4，通过两条持续 HTTP 连接测量从一端发起 POST 到另一端读完通知行的时间。入场 14.68 毫秒、聊天 7.08 毫秒、离场 6.91 毫秒，连续十次准备切换为 3.74–39.82 毫秒。客户端完成这些操作后又等待 14.865 秒收到首个心跳，随后仍能收到离场消息。此组计时止于网络通知，不含 Unity 绘制。

## 基本模拟战选禁和联机战斗

更新服务前应用 `006_arena_draft.sql`。为运行账号增加 `arena_room_draft_settings` 的 SELECT/INSERT，`arena_room_draft` 的 SELECT/INSERT/UPDATE/DELETE，以及 `arena_battle_command` 的 SELECT/INSERT。迁移由原有专用账户执行。选禁和战斗使用与目录、成员相同的 Arena Bearer，联机接口无需开启独立的本机战斗验证开关。

- 创建房间额外接收 `prebanCount`（默认 2，范围 0–2）、`firstPick`（默认 `host`，也可为 `guest`）和 `banProtection`（默认开启）。目录和房间快照返回这些设置，已有房间采用默认设置。只有 `basic` 当前实现选禁，其他规则仍可创建对应房间。
- 房主向 `POST /api/arena/rooms/{id}/draft/start` 提交 `{requestId}`。服务器锁定房主和最早入场的其他活跃成员为两侧，其他成员不能发送选禁与战斗指令。发起请求通过非空 N 格式 GUID 去重。
- 两侧通过 `GET /api/arena/rooms/{id}/draft` 获取各自视角。不存在草案时为 204，尚未公开的预禁、后禁和站位对对手不可见。快照携带 `id`、`version`、阶段、两侧、可选英雄 ID、当前选人方、窗口内剩余选择次数以及 UTC 截止时间。选禁过程中房主或对手离开／租约到期后取消本局。房主可发起下一局。
- `POST /api/arena/rooms/{id}/draft/actions` 接受 `{requestId,draftId,version,kind,heroIds}`。预禁 `preban` 提交整组，选人 `pick` 提交一个，后禁 `ban` 提交一个对手英雄，站位 `formation` 提交按战位排序的四个存活英雄 ID。重复提交相同请求只返回当前一方视角，同请求 ID 改内容返回 409。轮流选人遵循 1–2–2–2–2–1，每个单选窗口 30 秒、双选窗口共 60 秒，其他阶段各 30 秒。开启保护时第三名选中的英雄免于后禁。超时后服务端在下一次有效读取或提交时补齐本窗口的合法选择。
- 两侧完成站位即建立权威战斗。房主是 `Ally`，对手是 `Enemy`。通过 `GET /api/arena/rooms/{id}/battle?after={eventSequence}` 取快照及新增事件。提交命令到 `POST /api/arena/rooms/{id}/battle/commands`，沿用开发战斗命令格式并填写当前 `battleId` 与 `contentHash`。配置 SHA-256 基于去除 BOM 并将 CRLF 统一为 LF 的 UTF-8 文本。双方都用同一快照，服务端校验当前行动方、英雄归属、内容哈希、规则版本和命令幂等。旧局指令会被拒绝。战斗请求也续期成员资格。
- 已接受的命令按序存储，服务端重启后用固定配置与随机种子重放。轮询从有界只读缓存读取已提交状态，修改以 MySQL 房间锁和事务为准。草案、战斗命令随所属房间清理，审计保留。现有战斗版本需一致，发布不兼容规则前先结束在途局。
- 权威审计记录草案开始、实际提交的阶段、超时推进、取消以及战斗开始／结束，在同一事务写入，不含选择内容。GUI、BP 超时和重开检查见项目验收记录。观战、其他房间玩法另行接入。
- 在线战斗响应增加版本 1 的 `clock`；双方在完成对应事件演出后向 `/battle/ready?after={eventSequence}` 提交 `{battleId,commandSequence,eventSequence,actorId}`。两侧就绪后才设置决策截止时间。`Arena:BattleTurnSeconds` 与 `Arena:BattlePresentationWaitSeconds` 默认分别为 15 秒和 30 秒，配置范围 5–120 秒，并在本局首次生成时固定。演出等待到达上限时自动开启计时。行动席在计时开始前即可提交当前回合的合法技能，另一席可读到相同快照。若技能、目标或指令序号无效，响应携带当前权威快照及完整事件序列供客户端恢复。到期后下一次有效请求先按共享 AI 选择合法动作并同事务保存，再处理手动命令。重复 ready 或重连不延时，状态随草案 JSON 持久化，无新增迁移。新客户端要求计时协议版本 1。详见[回合计时与验证](../Docs/Delivery/OnlineTurnClock.md)。

真实 MySQL 回归用 `dotnet test Server/Tests --filter FullyQualifiedName~ArenaDraftTests`。测试覆盖选禁隐私、同时抢选、选人计时与保护、双方站位、战斗权限、重启重放、退出取消及旧局请求拒绝。

## 启动登录、注册与选服

发布新客户端前应用迁移 `009_entry_account.sql`。运行账号需要新增表 `entry_account` 的 SELECT/INSERT/UPDATE、`entry_email_challenge` 的 SELECT/INSERT/UPDATE/DELETE，沿用 `arena_player` 与 `game_operation_audit` 的权限。

- 客户端通过 `GET /api/entry/version` 取得 `minimumAppVersion` 与区服 ID `undying-memory`。设置 `Entry__MinimumAppVersion` 指定最低母包版本，留空表示未设置。
- `POST /api/entry/email-code` 发送注册验证码。发送成功返回 204。验证码十分钟有效，单地址六十秒内仅能请求一次，每次申请允许五次校验。服务进程重启后，重新申请验证码。
- `POST /api/entry/register` 使用 `{username,email,password,code}`，`POST /api/entry/login` 使用 `{account,password}`。账号名采用 3–24 位 ASCII 英文字母、数字或下划线，也可用注册邮箱登录。注册新密码要求 12–128 个字符；登录接收 1–128 个字符，并用数据库中已有的盐、迭代次数和摘要验证凭据，不重复执行新密码强度规则。接口成功后返回短期入口令牌。
- `POST /api/entry/select-realm` 使用入口 Bearer 和 `{realmId:"undying-memory",appVersion:"1.0.0"}`，返回现有竞技场会话结构 `{token,player}`。入口令牌有效期十五分钟，竞技场令牌有效期二十四小时。再次选服后生成的新令牌替换旧令牌，玩家 ID 保持一致。服务端配置最低版本时，选服会再次校验客户端报送版本，欠缺或过旧则返回 426 `client_update_required`。
- 注册、登录和选服成功后在对应数据库事务内记入 `game_operation_audit`，记录内部账户 ID 与操作类型。凭据、邮箱地址、验证码和令牌均不进入审计内容。
- `Entry__AllowLegacyArenaGuests` 默认 `false`，新建游客会话返回 `403 account_required`，既有游客令牌也不能访问受保护业务。正常开发启动保持关闭；需要检验旧房间协议的隔离测试必须显式启用自己的受控配置，不能改变服务默认值。注册邮箱发码的参数与开通步骤见 [SMTP 接入](../Docs/Development/SmtpSetup.md)。

SMTP 使用 `Entry__Smtp__Host`、`Entry__Smtp__Port`、`Entry__Smtp__From` 以及服务商要求的 `Entry__Smtp__Username`、`Entry__Smtp__Password`。端口默认 587，使用 STARTTLS。把凭据配置到服务器环境变量。测试 SMTP 可以在 Development 对回环 IP 显式设置 `Entry__Smtp__UseStartTls=false`，供本地捕获验证码邮件。

使用已有的隔离 MySQL 8.4 测试配置运行 `dotnet test Server/Tests --filter FullyQualifiedName~EntryAccountTests`。测试会在本地回环监听器接收验证码，并验证注册、防重放、选服及竞技场身份。

## 区服英雄背包

服务更新前依次应用从 `010_player_inventory.sql` 至 `069HeroActions.sql` 的迁移。运行账户需具有 `inventory_capacity` 的 SELECT、INSERT、UPDATE 权限，以及 `inventory_hero` 的 SELECT、INSERT、UPDATE、DELETE 权限。初始发放与审计写入共用事务。迁移使用专用账户，生产运行账户无需 DDL 权限。

- `GET /api/inventory/heroes` 使用选服返回的 Bearer。在测试服务开启访客时，也接受该进程的独立竞技场访客会话。玩家取自服务端 Bearer 校验结果，区服为 `undying-memory`。客户端提交的其他玩家或区服参数不会改变结果。未授权返回 401，数据库不可用返回 503，响应禁止缓存。
- 返回 `{capacity,used,heroes:[{instanceId,templateId,level,stars,awakenings,skillPlus,locked,favorite,representative,canTransfer,transferGold,transferStones,transferFlower,transferFlowers}]}`，以获得顺序排列。当前区服默认 1000 格。同模板可重复，每只英雄用独立实例 ID，计入一格。正式账号首次成功选服时发放拉斯、梅赛德丝、安洁莉卡各一只，已有账号或开发访客也可首次查看背包时补发。再次选服、并发访问或服务重启保留原实例。
- `POST /api/inventory/heroes/actions` 支持设置代表、收藏、上锁以及批量传送。保护规则与可配置收益见[英雄标记和传送](Host/Inventory/README.md#英雄标记和传送)。既有选禁模板池仍独立。
- 实际测试命令为 `dotnet test Server/Tests --filter 'FullyQualifiedName~InventoryTests|FullyQualifiedName~EntryAccountTests'`。须在隔离 MySQL 8.4 测试库设置 `ASTRALOATH_MYSQL_TEST`。覆盖首次发放、并发、重启、重复模板、两账号隔离、失效令牌，以及相同密码对应不同随机盐和实际派生摘要。

## 普通装备

`014_player_equipment.sql` 建立区服装备容量、实例、实际副属性、穿戴槽和请求回执。[迁移 101](Host/Foundation/Migrations/101EquipmentCapacity.sql) 将默认容量和已有背包的最低容量提升到 2,000 格，保留装备及穿戴关系。穿在英雄身上的物品同样占一格。迁移会把英雄原有的归属与取得顺序索引声明为唯一，以便数据库外键约束英雄和装备属于同一区服、同一玩家。英雄 ID 始终使用实例 ID。

- `GET /api/inventory/equipment` 使用选服 Bearer，返回 `{capacity,used,version,items}`。每件包含 `instanceId,templateId,slot,setId,itemLevel,enhanceLevel,grade,mainStat,substats,equippedHeroId`。空闲物品的 `equippedHeroId` 为 null。词条结构为 `{kind,value}`，百分比采用万分比整数。接口随获得顺序返回物品，各件副词条按固定位置排列。
- `HEAD /api/inventory/equipment` 使用同一 Bearer，只读当前玩家和区服的版本，返回十进制加双引号的 `ETag` 及 `Cache-Control: no-store`，无记录时为 `"0"`。回前台时可将已知版本作为 `If-None-Match` 传入。匹配时返回 304，版本改变返回 200 和新标签，再按需读取完整装备。探测不发放奖励，也不创建背包。
- `POST /api/inventory/equipment/actions` 传入 `{requestId,action,instanceId,heroInstanceId,slot,expectedVersion}`。单件穿脱支持 `equip` 和 `unequip`，`lock` 与 `unlock` 调整物品锁定状态，ID 使用 32 位无横杠 GUID。服务端从物品实例读取实际部位并核对可选的 `slot`。换装从原穿戴者取下物品，并替换目标英雄同部位的旧件。卸装检查请求中的英雄确实正在穿戴该件。阶段一穿脱免费。
- 同一接口支持 `action=loadout`。传入 `requestId`、`heroInstanceId`、`expectedVersion` 和一至六个不同部位的 `changes`，每行包含 `slot` 和 `instanceId`。服务器按英雄实例在同一事务内换装，未列出的部位保持原样。详见[整套换装](Host/Inventory/README.md#整套换装)。
- 同一接口支持单件 `sell` 和手动多选 `sellBatch`。批量请求传入 `requestId`、`expectedVersion` 和 `changes`，每行包含 `slot` 和 `instanceId`。同部位多件可一起出售。服务器整批校验后合并发放金币、装备粉末和饰品粉末。锁定、已穿戴、非本人、报价无效等任一错误均不成交。详见[背包出售装备](Host/Inventory/README.md#背包出售装备)。
- 成功返回完整装备快照。账号锁覆盖鉴权后库存操作中的归属检查、换槽、版本更新、回执和审计。相同请求重试会取回第一次操作的完整回执。复用请求号但改参数返回 409 `request_conflict`。使用过期版本返回 409 `equipment_version_conflict`，客户端刷新后用新请求号重新确认。部位不符返回 400 `equipment_slot_mismatch`，英雄或物品不属于当前玩家返回 404。
- 开发环境显式设置 `Inventory__DevelopmentEquipmentGrant=true` 后，首次访问装备接口可一次领取七件 Lv.15、+0 的训练装备。包括速度四件、暴击两件以及一把替换武器。训练数值保存在实例与副属性行，目录源在 [training-equipment.json](Host/Inventory/TrainingEquipment.json)。默认配置与生产环境均无训练发放。
- 在独立 MySQL 8.4 实例设置 `ASTRALOATH_MYSQL_TEST`，执行 `dotnet test Server/Tests --filter FullyQualifiedName~EquipmentInventoryTests`。用例通过真实 HTTP 和数据库检查六槽穿脱、换装、重复英雄模板、两端争抢、跨账号访问、固定奖励及精确回执。阶段边界和后续养成见[普通装备方案](../Docs/Plans/EquipmentSystem.md)。

### 本机联调服务复启

已有测试数据库、已发布的服务 DLL 和已签名的资源目录时，在主工程根目录运行：

```powershell
pwsh -File Server/Ops/StartLocalTestStack.ps1 -ServerDll ".artifacts/local-game-server/r17-summon/server/AstralOath.Server.dll" -FeedDirectory ".artifacts/update-and-battle-2026-11-17/local-release" -MinimumAppVersion "0.1.20"
```

脚本复用开发环境已安装的 MySQL、.NET、Python，在本机回环按需启动 MySQL（3307）、游戏 API（7728）和内容服务（5093）。本地栈可通过 `-ApiPort` 指定游戏端口，Windows 验收脚本通过 `-BaseUrl` 指向同一地址。它检查 /health/ready、/api/entry/version 与签名目录对应的清单版本。最低客户端版本与内容发布必须配套，0.1.20 门槛只在对应母包已分发后启用。现有 0.1.19/R16 环境使用空门槛。此命令不注册开机计划或系统服务。

灭亡事件及快照保存复活资格。反击可携带专用演出 ID，护盾、反射、吸血之手和炸弹由共享内核结算。[第 31–40 名角色与实测记录](../Docs/Delivery/Roster3140.md)

济纽亚的一次致命保护随单位快照同步，A 计划的冷却独立计数。肯恩魄力和济纽亚主动、追加、被动的实际演出 ID 都由共享内核确定。服务端与客户端须配套发布规则版本 14。[第 41–50 名角色交付](../Docs/Delivery/Roster4150.md)

## 第 51–60 名英雄

共享战斗规则版本 15 使用本批技能、资源和状态，选禁和战斗消费同一目录。战斗事件返回实际选中的技能图号，重放用此图号复现。 [本批权威行为](../Docs/Delivery/Roster5160.md)

## 第 61–70 名战斗规则

客户端和房间服务使用同一份战斗目录和规则版本 17。迪埃妮至薇薇安的回归通过正式命令核对技能触发顺序、燃魂、强化及神器对实际血量的影响。 [批次记录](../Docs/Delivery/Roster6170.md) · [技能效果复核](../Docs/Delivery/Roste6170EffeAudE8E0.md)

## 战斗记录与签名表现身份

迁移038BattleReplay新增权威战斗事件磁带及全服递增编号（展示至少8位）、当前realm的本人/全服游标分页、结果和只读回放接口，见[模块合同](Host/BattleRecords/README.md)。当前真实模式为竞技场爬塔与双人模拟战，完整快照/命令/等待毫秒/配置和表现身份与结算审计在同事务保存，来源唯一键防重复结算记录。开发预览不进入公开历史。

真实战斗必须使用与部署BattleReplay:PresentationArchiveId一致的X-Astral-Presentation请求头；该值由客户端启动签名身份注入。房间创建时冻结ID，加入/选禁/真实战斗推进在锁内验证；爬塔重试不把旧attempt改标新版本。旧版本409要求重开，未配置503，离房和历史只读保持可用。没有修改既有037/038的结构或校验。

2026-12-02实际验证：只在独立battle_record_<guid>库应用38份迁移与执行SQL；新准入运行先红后绿，完整.NET/SQL761通过、0失败、0跳过，证据.artifacts/battle-record-review/FullAdmission.trx/.log。此结果不代表主库已迁移、Player已打包分发或原生历史资源已验收。

## 神器强化经验准入

神器强化另按材料数组顺序逐单位检查经验准入：普通 XP 只能在累计经验尚低于当前 `15+3*breaks` 配表阈值时投入；最后一个不可拆材料可跨过阈值，后续普通 XP 拒绝 `409 artifact_enhancement_cap`。同模板副本先提升突破上限再计入自身 XP，合法瓶子先提升上限；后置突破不能追认前面已无意义的 XP。保留原经验/费用配表和最终经验截顶，不新增费用或溢出返还。失败时库存、金币、素材、operation 回执、账本和审计必须同事务回滚；成功 requestId 重试先走原幂等分支，不被新满经验状态误拒。

本轮 `Server/Tests/ArtifactCapTests.cs` 在专用 squad QA 随机库实际 6 项先红（2过4败）后绿（6/6），相邻 ArtifactInventory/Catalog/OwnedArtifactBattle 联合14/14、0跳过；主库和真实服务未修改。原片未覆盖该边界，以用户明确契约和现行项目结算为准。命令、来源及最终状态见 `.artifacts/artifact-cap-review/Report.md`。

## 同角色编队唯一规则

2026-12-03 编队规则按配置身份 `inventory_hero.template_id`（`HeroId` / 战斗 `DefinitionId`）判定同一角色，不能用不同 `instance_id` 绕过。固定防守竞技场的预设保存、新挑战及持有英雄开发试战共用 `InventoryStore.ReadLockedFormation` 校验；非法队伍返回 `400 trial_formation_invalid`，校验在覆盖预设、扣旗和建立新战斗前完成。库存仍允许同角色副本，不同队伍可使用同一个实例，不同配置身份不因名字、立绘或光暗关系合并。

既有重复预设不自动迁移、删槽或改库，读取保留原值供玩家修正；修正前的新挑战拒绝。已冻结对局、首通阵容、同请求的幂等恢复和只读历史回放保持既有记录，本项不修改规则版本或全局 `BattleFormation`。针对性 HTTP 用例为 `Server/Tests/SquadUniqueTests.cs`；专用随机隔离库实际先红（5 项 1 过 4 失败）后绿（5/5），最终相关 22 项全部通过、0 跳过。旧装备试战用例改用两个合法配置角色，各自冻结裸装基线后核对装备增量、转移和旧战斗快照；不再用两份同角色同时编队作为合法输入。命令、环境失败与行为红绿见 `.artifacts/squad-unique-review/Report.md` 与 [ArenaTower 合同](Host/ArenaTower/README.md)。共享 `DefaultHeroIds` 含历史重复角色的开发演练样本按本轮明确边界保留，不据此放宽玩家队伍规则。

2026-12-06 使用新建 MySQL 8.4 实例复验神器和编队两组改动及相邻回归。26 项全部通过，含真实 HTTP、SQL 事务及服务重启，零跳过。实例仅监听随机回环端口，使用独立数据目录。命令及结果见 `.artifacts/UnstagedCleanup/RunServerChecks.ps1` 和 `ServerResults/ServerDatabase.trx`。

## 国际服缺失英雄首批十人接入

新增041HeroReleaseGrowth，按固定源给本批十人追加强化费用及觉醒配置。召唤白名单新增十人，四星普通/月光分别4.5%/0.5%，比例来自原版游戏内概率页。独立测试库验收不修改当前玩家库。见[接入记录](../Docs/Delivery/HeroReleaseBatch1.md)。

## 第二批十人最终私有验证

本批Shared以RulesVersion 19同源编译，新增042成长种子及十人召唤资格。最终新建隔离MySQL hero_release_b02_final完成定向16/16、完整Server.Tests984/984，均0失败/跳过；两集合不相加。自有实例关闭、临时凭据清理，现用试玩未切换。旧476为规则18历史快照，正式采用、Host发布与远端SHA另行记录。


## 2026-12-04 第三批十人接入（Rules20）

最终Rules20在新33586隔离库定向23/23、全Server1140/1140通过，零跳过；10份Shared、runtimeCatalog和111份测试源前后指纹稳定。成长043只追加本批，公开成长API过滤内部S4；本轮不部署、不切换现用Host。 采用、提交和发布状态及完整证据见[第三批记录](../Docs/Delivery/HeroReleaseBatch3.md)。本批源码接入与现用试玩分开记录；未打包或切服。


## 2026-12-05 模拟战狂热规则23

模拟战启动时读取并冻结FrenzyCatalog，组合内容哈希含英雄目录和狂热配置；对客户端另发原目录CatalogHash。旧快照恢复使用记录内完整profile及策略身份，不按当前表静默重算。仅模拟战显式启用，竞技场塔保持原模式。新增配置嵌入资源、原回放元数据及客户端hydration须同批重编；不是可直接替换旧二进制的接口。

实际命令与原始TRX：`.artifacts/FrenzyReview/MinimalCommit/RunServer.ps1`、`Results/PureRule23.trx`；固定HEAD输入、候选SHA及依赖边界见同目录`Paths.json`、`ServerTreeManifest.json`。仅隔离MySQL验收，不触玩家库，未打包或部署。
## 2026-12-05 第五批十名英雄（源码与验收）

第五批规则24、120人目录与047成长迁移已完成主干受限采用。召唤白名单保留旧69项顺序后追加10项，9组概率与其它字段保持；冷却修复前私有树的真实HTTP/MySQL覆盖150步扣费、60阶觉醒、迁移重放、同模板多实例和幂等，定向121包含于该树完整1893。

最终主干无数据库完整1967总项中1851通过、116数据库项跳过、0失败。主干完整 MySQL：定向19/19、完整1967/1967，零失败、零跳过，含新增冷却四例；专属库、数据与临时凭据已清理（证据：.artifacts/HeroRelease/ToPolitis/B05/Database/FinalMergedStage/FinalReceipt.json）。同提交 Foundation 13 项门禁：13/13通过；源码门禁树e9cd14ab249d6191d4e58644b9732fd540e2a55f，随后仅本批验收文档状态更新（证据：.artifacts/HeroRelease/ToPolitis/B05/StageCI/Run2/FoundationReceipt.json）。 冷却/目录/机制选择集390及Main23+B05独立31场景789断言分别记录，不累计为全量总数。现用Host及玩家库未切换，未发布Player。 [完整证据与边界](../Docs/Delivery/HeroReleaseBatch5.md)。

## 2026-12-05 第六批十名英雄（Rules25）

规则25与048同批接入十名英雄；成长、费用、迁移及召唤走正式HTTP/DB验收。历史召唤回归保留精确旧名单前缀、去重和九组概率，允许后续合法追加。组合回归将全库UID迁移collection独占测试库，成长费用快照改读玩家与区域的真实余额并覆盖零行变化；产品接口与Assign不改。真实MySQL完整2486/2486零跳过通过，原失败记录保留。 [完整验收与边界](../Docs/Delivery/HeroReleaseBatch6.md)。

### 开发 GM 资源目录与竞技场解锁

`GET /api/development/gm` 的资源行在 `key/value` 外提供可选 `name/icon/rarity`，配置物品来自 `hero_growth_item_config`，包含三类零余额企鹅。快照另含 `towerStage/towerMaxStage`。`POST /api/development/gm/actions` 的 `towerSkip` 动作为 `{requestId,action:"towerSkip",key:"stage",value:<目标关卡>}`，当前 Bearer 决定唯一账号和区服，拒绝额外收件／账号字段；开发且回环监听的原门禁不变。

执行前应用追加迁移 `051GmTowerUnlock.sql`。解锁记录与原 GM 请求指纹、玩家锁及审计同事务提交，重复请求不重复写入或审计，同请求改参数冲突。上限取 `TowerCatalog`；仅前进，不写战斗或首通记录，不改变排名、钱包、经验、旗帜，也不补发此前奖励。实际开战继续执行阵容、旗帜和签名演出准入。

开发 GM 的卡片目录同时返回已有资源余额和 owned(kind,key,count) 实例计数；角色、神器、装备数量只按认证账号及当前 realm 从既有库存读取，保持现有事务与幂等约束。界面的可用模板和实际拥有量是两个数据概念。此扩展无新增迁移；此前关卡解锁表仍由051负责。


## 英雄批次的养成与规则配对

新增英雄时同步导入生成的战斗目录、刻印目录、召唤配置和批次养成迁移。批次迁移只追加本批技能费用与觉醒说明，不重插共享等级、突破和道具费用，不修改已经应用的迁移。先在独立库核验迁移与幂等，再按配对规则/目录发布 Host；不因客户端资源增加而改动现有玩家库。
