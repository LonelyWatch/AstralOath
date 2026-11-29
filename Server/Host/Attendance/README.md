# 梅露铃签到

签到使用当前认证玩家及区服。登录时客户端先读日历，若 `canClaim` 为真则提交当日并在成功后展示盖章。确认按钮关闭日历。同日再次查看只读状态。

- `GET /api/attendance/merurin` 返回 `serviceDay`（ISO 日期）、`cycle`（从 1 开始）、`claimedDays`、`consecutiveDays`、`canClaim` 与 28 行 `rewards`。每行含 `day/itemId/quantity/rarity/name/icon/description`。
- `POST /api/attendance/merurin/claim` 的请求体只含上次读到的 `serviceDay`，返回领取后的日历。同一玩家同日并发、重试及服务重启后重发只生效一次。跨日重发返回 409 `attendance_day_changed`，客户端应重新读页。

签到沿用召唤日界，现为 UTC 19:00（北京时间 03:00）。漏签保留累计格数，连续计数在下次领取时回到 1。领满 28 格后当天仍展示整张已完成日历，下一个可领取日进入下一周期。

迁移 029 新建 `merurin_attendance_claim`。玩家、区服与服务日组成主键，每次领取记录实际物品、数量、周期、当天格子和连续天数。服务器持有玩家锁，共用背包和召唤钱包的奖励入账事务，最后记录 `attendance.merurin.claim` 审计。余额超限会一起回滚，当天仍可领取。[配置与录像依据](../../../Config/Attendance/README.md)

真实 MySQL 用例覆盖两个账号隔离、三次并发领取、日界前后一秒、拒绝昨日请求、漏签后继续、28 格循环、背包及钱包总额、余额超限回滚。[AttendanceTests.cs](../../Tests/AttendanceTests.cs)
