# 服务端共享支持

[107](Migrations/107ReforgeChance.sql) 仅更新 `undying-memory` 的装备副本难度 6、7。原固定奖励为空，或仍分别为 4、8 颗星辉熔晶时，替换为[概率奖励](../../../Config/Dungeons/README.md#星辉熔晶)。两关分别判断，跳过已有概率配置与自定义数值。发生变更时按需登记熔晶物品标识，副本配置修订号仅增加一次。旧战斗、历史扫荡收据及玩家库存保持不变。

[105](Migrations/105ArtifactGold.sql) 在更新副本目录的同一条语句中登记金币关卡编号和首次翻倍的配置修订号。[106](Migrations/106GoldMakeup.sql) 创建玩家补偿账本，按区服和档案去重。迁移只建立发放条件，历史补偿由[独立工具](../../Ops/README.md)执行。

[101](Migrations/101EquipmentCapacity.sql) 将装备背包默认容量调至 2,000 格，仅更新低于该值的旧记录并递增其版本号。重复执行不会重复增加版本号，无需重建数据。

[100](Migrations/100HeroImprint.sql) 为英雄成长记录增加刻印等级、解锁状态及当前模式。已有英雄初始未刻印，不变更其他成长数据。新增未知的石板、伊利欧斯之力、世界碎片三个材料，开发 GM 和管理邮件共用物品登记表。

迁移 `099Reforge.sql` 向成长背包登记星辉熔晶，保持已存在的玩家资产不变。

[098](Migrations/098Presence.sql) 增加玩家活动时间和被替换的有效会话摘要。迁移只新增表，玩家删除时级联清理。

[097](Migrations/097DungeonSweep.sql) 为历史上至少有一次实战胜利的关卡补发永久扫荡资格，保留原有连胜统计和奖励记录。新服按[首通解锁规则](../Dungeons/README.md#扫荡解锁)处理后续结算。

[096](Migrations/096DungeonStats.sql) 由副本工具生成，随启动迁移链执行。仅更新 `undying-memory` 的副本默认怪物与召唤属性，实际有变化时将配置修订号递增一次。保留账号、关卡经济和战斗快照。升级前备份，升级后按[副本说明](../Dungeons/README.md)核对。

[094](Migrations/094DungeonRewards.sql) 调整 13 个正式关的默认材料产出，保留已有自定义奖励。[095](Migrations/095WelcomeMail.sql) 为每日登录活动增加注册起点与服务日数，启用[新人欢迎礼包](../Mail/README.md#新人欢迎礼包)。先停旧版 Host，再迁移并启动新版本，避免旧进程忽略注册窗口向老账号发放。

[093 迁移](Migrations/093DungeonSweep.sql) 替换 `dungeon_progress` 的连胜约束，按同关实战历史重算三连胜资格，保留已结算的扫荡回执。执行前停旧服写入，规则及复验见[扫荡解锁](../Dungeons/README.md#扫荡解锁)。

副本首领的 [092 迁移](Migrations/092DungeonBoss.sql) 随标准迁移链执行。同步更新怪物定义与关卡敌阵，保持关卡奖励及经验表不变。升级前后核对方式见[副本配置](../Dungeons/README.md#精灵首领与高阶副本)。

## HTTPS 证书

公网 IP 模式下，[IpRenewal](IpRenewal.cs) 管理独立签发进程，[CertificateFile](CertificateFile.cs) 校验并发布 PFX，[LiveCertificate](LiveCertificate.cs) 为新连接选择证书并追踪在用版本。参见[部署步骤](../../../Docs/Delivery/IpTls.md)和[架构决策](../../../Docs/Architecture/Adr/IpTls.md)。[文件与生产入口回归](../../Tests/LiveCertTests.cs)及[战斗连接回归](../../Tests/BattleTlsTests.cs)仅使用本机临时证书。

## 本机开发功能

启动时，游戏服仅在环境为 `Development` 且 `Server:BindAddress` 是回环地址时启用 [DevelopmentAccess](DevelopmentAccess.cs)。同一条件控制 GM、开发邮件、HTTP 与 WebSocket 回显、战斗预览、旧游客会话、训练赠送和竞技场开发跳关。切换环境或监听地址后需要重启。正式活动、邮件和战斗奖励沿用各自的业务规则。

生产环境需要配置 HTTPS 证书。开发环境配置 HTTPS 并监听非回环地址时，也不会开启上述开发功能。非本机开发服若显式开启 `BattlePreview:Enabled`，启动会报错。回归见 [DevelopmentGmTests](../../Tests/DevelopmentGmTests.cs)。

迁移 [091DungeonXp.sql](Migrations/091DungeonXp.sql) 按稳定关卡 ID 调整[副本账号经验](../Dungeons/README.md#副本账号经验)。仅替换旧默认经验，重复执行不会再次更改目录版本。迁移后检查关卡数量、运营自定义值及目录版本。

迁移 [087MoonlightBox.sql](Migrations/087MoonlightBox.sql) 将原默认背包名称统一为「5★月光英雄自选箱」。保留物品键、库存、投递记录及冻结附件。旧活动按[邮件目录说明](../../../Config/Mail/README.md#新手月光自选)原位更新。

迁移 [086MoonlightChoice.sql](Migrations/086MoonlightChoice.sql) 登记[月光英雄自选道具](../Inventory/README.md#5月光英雄自选箱)，沿用背包物品表和自选事务。需同步更新 Host 与 Admin 内嵌目录，实际发放由管理员在邮件活动中配置。

迁移 [085MerurinRewards.sql](Migrations/085MerurinRewards.sql) 更新[梅露铃普通签到](../../../Config/Attendance/README.md#梅露铃的签到奖励)的默认 28 格，保留领取流水和另行修改的格子。

迁移 [084AttendanceQuantity.sql](Migrations/084AttendanceQuantity.sql) 将萌新签到配置的数量范围对齐梅露铃、背包和钱包。各物品按配置发放，升级时不更改任何奖励数量和历史投递。

迁移 [083RookieRewards.sql](Migrations/083RookieRewards.sql) 只更新萌新签到默认格子。配套更新 Host 后再开启签到，检查自定义格子与[当前奖励](../../../Config/Attendance/README.md#萌新玩家签到活动)的差异。保留原累计登录记录、邮件和梅露铃配置。

迁移 [082SummonPlan.sql](Migrations/082SummonPlan.sql) 建立 `summon_plan` 单行排期及只追加的 `summon_plan_log` 版本记录。读取和抽取使用同一版本，后台发布时必须同时更新两表。

迁移 [081MailCampaigns.sql](Migrations/081MailCampaigns.sql) 新增 `mail_campaign` 和 `mail_campaign_delivery`，登记每日登录活动并导入每日任务旧账本。迁移账号需读取旧每日账本和投递记录，运行账号需要对新表的 SELECT、INSERT 和 UPDATE 权限。见[邮件活动管理](../Mail/README.md#邮件活动管理)。

迁移 [080DungeonStarter.sql](Migrations/080DungeonStarter.sql) 为 `undying-memory` 的 49 个原有关卡追加 7 个入门关、1 张基础掉落表、2 个一级敌人模板和 7 组阵容。目录和阵容在同一条 UPDATE 中合并并递增一次版本。已有首通、扫荡、历史结算和运营调参保持不变。迁移后应有 56 个关卡和 56 组阵容，旧配置数量不符合前置条件时请检查差异。见[副本](../Dungeons/README.md)。

迁移 [079GroupSummon.sql](Migrations/079GroupSummon.sql) 新增 `summon_group_progress`（个人选择、首抽时间、硬币）及 `summon_group_purchase`（兑换明细）。升级前执行完整迁移，运行账号需要两表的 SELECT、INSERT 及进度表 UPDATE 权限。旧钱包及回执不做改写。规则见[自选组合召唤](../Summon/README.md#自选组合召唤)。

迁移 [078SummonPools.sql](Migrations/078SummonPools.sql) 在 `summon_pity` 中增加神秘召唤两档人选、当前目标星级、选择版本、四星未中次数和月光召唤付费进度。原神秘池的五星未中次数随原排期迁入新键，普通 UP 进度和既有回执保持不变。升级前备份该表，使用迁移账号执行完整 `migrate`，再启动新 Host。运行账号沿用该表的 SELECT、INSERT 和 UPDATE 权限。详见[神秘召唤](../Summon/README.md#神秘召唤)和[月光召唤](../Summon/README.md#月光召唤)。

迁移 [077DailyQuest.sql](Migrations/077DailyQuest.sql) 为[每日任务邮件](../Mail/README.md#每日任务奖励)增加每日投递记录 `daily_quest_mail` 和增益到期记录 `daily_gold_boost`，并在 `hero_growth_item_config` 登记友情点数与声誉。运行账号需对两张新增表具有 SELECT、INSERT 和 UPDATE 权限。部署前使用迁移账号执行完整 `migrate`。已有账号从升级后首次登录或恢复有效会话开始记录，保留原有邮件与背包余额。

`070Friends.sql` 新增区服内双向好友关系和操作回执表。启用前使用迁移账号执行完整 `migrate`。运行账号需要 `player_friend` 的 SELECT、INSERT、UPDATE、DELETE 和 `player_friend_operation` 的 SELECT、INSERT 权限，并沿用既有的玩家资料读取和游戏操作审计写入权限。资料查询也会读取好友关系。[好友接口](../Social/README.md#好友)

`069HeroActions.sql` 新增单只英雄的标记表、传送价格表及明细，并登记银光传承石。运行账号需要读取价格、读写英雄标记、删除英雄、插入传送明细，以及既有材料流水和玩家资料的写权限。参见[英雄标记和传送](../Inventory/README.md#英雄标记和传送)。

`068RookieCheckIn.sql` 将 `hero_growth_item_config` 的动作约束扩充为支持 `choice`，增加两种自选箱、史诗书签和独立的萌新签到配置及账本。迁移不改动梅露铃日历。运行账号需对新增的两张配置表具有读取权限，对 `rookie_attendance_login` 具有读、插入和更新权限。[配置说明](../../../Config/Attendance/README.md)

`SquadInput.Name` 供 ArenaTower 与 Dungeons 共用队名输入规则：去除首尾空白后，纯 ASCII 上限16个 Unicode 标量，其余上限14个，拒绝空名、控制符与富文本尖括号。调用方传入自己的领域错误码，继续拥有所属的账户锁、归属检查和事务。

该校验器不访问数据库、不改队伍数量或业务表、不处理费用或奖励；队伍的 HTTP/持久化入口见各自模块 README。新增057副本队伍迁移由 `Tools/Dungeons/TestSquads.py --sync-seed` 从 `Config/Dungeons/Squads.json` 生成，旧已应用迁移不能重写。

### 副本强度配置

058DungeonBalance 只在 undying-memory 的敌方配置与目标内容不同时替换 enemies 并递增 revision。历史迁移保留，已冻结的战斗仍使用原配置。应用前需核对区服自定义数值，后续调整用新的配置版本。

### 操作结果快照

游戏服升级前通过 `DatabaseMigrator` 应用 [103AuditResult.sql](Migrations/103AuditResult.sql)。它为 `game_operation_audit` 追加可空 JSON 列 `result_json`。迁移重试会检查列是否已存在，历史记录保留空值。旧服仍可省略该列写入，新服需要此列。详情与主体、对象、时间同一行写入，事务回滚时一起撤销。运行账号沿用审计表的 INSERT 权限，后台仅需读取权限。
