# 签到服务

## 萌新玩家签到活动

当前玩家在所在区服首次访问活动时从第 1 天开始，老玩家也可参加一次。每个服务日最多累计一天，重置沿用召唤日界。活动累计上限 14 天。当天未满足等级也记录登录，之后回到大厅时按最新账号等级补发。连续第 2 天起的附加奖励随所属日期一起发放。中断只重置连续计数，已累计和等待等级的奖励照常保留。14 天全部寄出后 `completed=true`，不再开启新周期。

- `GET /api/attendance/rookie` 只读日历。响应包含 `serviceDay`、`cycle`（恒为 1）、`rank`、`loginDays`、`claimedDays`、`consecutiveDays`、`canClaim`、`completed`、`rewards` 和 `streakRewards`。有新的登录日或待补发的奖励时 `canClaim=true`。
- `POST /api/attendance/rookie/claim` 只提交前次读到的 `serviceDay`。返回最新日历，多个并发调用不产生额外的签到日或邮件。每个奖励行包含 `day/itemId/quantity/rarity/name/icon/description/kindLabel/owned/requiredRank/claimed`。`claimed` 指已寄出，邮箱领件后才增加 `owned`。
- 同次补发的所有日奖励和连续奖励合并为一封 30 天有效的标准邮件。收件箱满时返回 409 `mailbox_full`，当天登录仍然有效，腾出空间后可同日重试。409 `attendance_day_changed` 时重新获取日历。缺行或无效门槛等异常返回 503 `attendance_config_invalid`。
- `rookie_attendance_login` 按账号角色、区服和服务日保存登录，天数也有独立唯一键。玩家锁保护进度、信件投递和收据。首次记入当天记录时写入 `attendance.rookie.login`，寄送时写入 `attendance.rookie.send` 并关联邮件编号，和业务变化一并提交。邮箱领取仍走原有 `mail.claim` 及背包、钱包流水。

[迁移 083](../Foundation/Migrations/083RookieRewards.sql) 同时调整累计和连续两种奖励。第 3、9 天各发 80 个魔罗戈拉，第 7、14 天各发 2 个对应自选箱，第 12 天仍发 500 天空石，其他默认数量为原来的四倍。第 5 天按表发 120 万金币。此前已经寄出的奖励与日历记录沿用当时数量，未达到等级的奖励在补发时按新表计算。梅露铃签到不受影响。

[迁移 084](../Foundation/Migrations/084AttendanceQuantity.sql) 统一萌新和梅露铃的配置数量范围。两种签到均按配置原数发放。萌新签到按原始签到日分别计算连续奖励次数，以 64 位整数汇总同种物品，按背包及钱包实际可容纳的数量检查。单个物品超出余额范围时整批回滚，修正配置后可以重试。不同物品不合计限额，领取时仍需检查实际余额。

[日历与配表](../../../Config/Attendance/README.md) · [真实 MySQL 测试](../../Tests/RookieCheckInTests.cs) · [邮件规则](../Mail/README.md)

## 梅露铃签到

[迁移 085](../Foundation/Migrations/085MerurinRewards.sql) 更新 28 格普通签到的默认奖励。每周金币 40 万，魔罗戈拉 3 个，其余各格数量翻倍，详见[梅露铃日历](../../../Config/Attendance/README.md#梅露铃的签到奖励)。活动日界、轮次及萌新签到保持不变。

签到使用当前认证玩家及区服。登录时客户端先读日历，若 `canClaim` 为真则提交当日并在成功后展示盖章。确认按钮关闭日历。同日再次查看只读状态。

- `GET /api/attendance/merurin` 返回 `serviceDay`（ISO 日期）、`cycle`（从 1 开始）、`claimedDays`、`consecutiveDays`、`canClaim` 与 28 行 `rewards`。每行含 `day/itemId/quantity/rarity/name/icon/description`。
- `POST /api/attendance/merurin/claim` 的请求体只含上次读到的 `serviceDay`，返回领取后的日历。同一玩家同日并发、重试及服务重启后重发只生效一次。跨日重发返回 409 `attendance_day_changed`，客户端应重新读页。

签到沿用召唤日界，现为 UTC 19:00（北京时间 03:00）。漏签保留累计格数，连续计数在下次领取时回到 1。领满 28 格后当天仍展示整张已完成日历，下一个可领取日进入下一周期。

迁移 029 新建 `merurin_attendance_claim`。玩家、区服与服务日组成主键，每次领取记录实际物品、数量、周期、当天格子和连续天数。服务器持有玩家锁，共用背包和召唤钱包的奖励入账事务，最后记录 `attendance.merurin.claim` 审计。余额超限会一起回滚，当天仍可领取。[配置与录像依据](../../../Config/Attendance/README.md)

迁移 030 创建两张配置表并为已有领取记录关联物品定义。运行账号需要对 `merurin_attendance_reward_config` 和 `merurin_attendance_item_config` 的 SELECT 权限，调整配置由运维账号执行。GET 和 POST 在各自事务内查询最新配置。已领格子的物品 ID 和数量读取同周期的领取记录。日历缺少天数或配置不支持的钱包键时，两个接口都返回 503 `attendance_config_invalid`。

真实 MySQL 用例覆盖两个账号隔离、并发及重试、日界、漏签、周期、余额超限回滚、在线调整物品与数量后实际入账、历史已领格子，以及配表缺行时拒绝发奖。[AttendanceTests.cs](../../Tests/AttendanceTests.cs)
