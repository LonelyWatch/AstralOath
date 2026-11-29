# 梅露铃的签到奖励

在游戏服务使用的 MySQL 库维护签到配置。日历和领取接口每次请求都读取同一组表，提交配置后即可生效。

- `merurin_attendance_reward_config` 的主键 `day_index` 对应第 1–28 天，`item_id` 关联物品，`quantity` 指定数量。每一天必须恰好一行。
- `merurin_attendance_item_config` 的主键为 `item_id`。设置 `kind`（`material` 或 `currency`）、`rarity`（1–5）、`display_name`、`icon` 与 `description`。`icon` 使用客户端已发布的签到图标键。`currency` 使用现有召唤钱包键，其余材料及物品券写入背包。

例如，将第 11 天的神秘奖牌调整为 60 个：

```sql
UPDATE merurin_attendance_reward_config
SET item_id='mysticMedals', quantity=60
WHERE day_index=11;
```

调整多天或新增物品时在同一事务内提交，避免玩家读到一半的修改。已领取的格子保留当次实际发放的物品 ID 与数量。升级旧测试库或初始化新库时由[迁移 030](../../Server/Host/Foundation/Migrations/030_merurin_reward_config.sql)写入默认 28 天与 11 种物品，后续调表直接修改数据库。

依据为用户提交的 2026-11-29 实机录像 `Screenrecorder-2026-11-29-11-20-15-386.mp4` 的 00:05–00:20。00:14 的静止帧能看清 4×7 个格子，放大后以原始物品图对照。第 3 天用装备强化石图 `icon_eq_stone_equip_2`，第 7 天为花 ×4，第 14、21、28 天分别为神器券、英雄券和银河书签 ×5。已领的绿色勾选落在第 1、2 格。名称及描述为项目中文文案。跨日时刻、漏签规则和完整周期的结转为项目设定。[服务端规则](../../Server/Host/Attendance/README.md)
