# 签到奖励配置

## 萌新玩家签到活动

[迁移 068](../../Server/Host/Foundation/Migrations/068RookieCheckIn.sql)初始化 14 个累计签到日和两种连续奖励。运行时在 MySQL 修改 `rookie_attendance_reward_config`。日常奖励的 `day_index` 是累计天数 1–14，`slot_index` 固定为 1。连续奖励的 `day_index` 和 `required_rank` 为 0，`slot_index` 为 1 和 2，实际等级要求跟随对应签到日。

| 天数 | 最低账号等级 | 当前奖励 | 物品键 |
| --- | --- | --- | --- |
| 1 | 1 | 老练企鹅 ×10 | `ma_m8021` |
| 2 | 4 | 誓约书签 ×30 | `bookmarks` |
| 3 | 8 | 魔罗戈拉 ×10 | `ma_moragora1` |
| 4 | 12 | 上级装备强化石 ×12 | `ma_est4e` |
| 5 | 16 | 金币 ×300,000 | `gold` |
| 6 | 20 | 飞翔的灵药 ×1 | `ma_gradejump_1` |
| 7 | 24 | 5★英雄自选箱 ×1 | `rookie_hero_choice` |
| 8 | 24 | 传说企鹅 ×4 | `ma_m8031` |
| 9 | 24 | 魔罗戈拉 ×10 | `ma_moragora1` |
| 10 | 24 | 誓约书签 ×30 | `bookmarks` |
| 11 | 24 | 上级装备强化石 ×12 | `ma_est4e` |
| 12 | 24 | 天空石 ×500 | `skystones` |
| 13 | 24 | 觉醒的灵药 ×1 | `ma_awakenjump_1` |
| 14 | 24 | 5★神器自选箱 ×1 | `rookie_artifact_choice` |
| 连续第 2 天起 | 同当日 | 生命之叶 ×1、史诗书签 ×20 | `leif`、`epicBookmarks` |

`item_id` 关联 `hero_growth_item_config`。名称、图标、稀有度和背包数量共用养成背包数据。签到详情的类别与长说明可用 `rookie_attendance_item_info.kind_label` 和 `description` 覆盖。更换物品时检查客户端的背包、邮件、签到均已收录对应图标。批量修改应一次提交。已寄出的日奖励按账本保留当次物品、数量、门槛，冻结的邮件附件不会变化。

例如将第 5 天的金币改成 20 万，可执行以下语句。

```sql
UPDATE rookie_attendance_reward_config
SET quantity=200000 WHERE day_index=5 AND slot_index=1;
```

依据为用户 2026-12-05 录屏第 633–646 秒和 2026-12-10 录屏第 851–854 秒。原片没有展示绿色书签说明，项目映射到常驻池可用的史诗书签。黄色书签使用项目钱包名称。按用户要求避开当前无可用流程的箱子，第 4、11 天改发上级装备强化石，第 5、12 天分别改发金币和天空石，第 7、14 天改为单独的五星自选箱。两种箱子共用券箱图标，按不同的物品键堆叠。[服务端规则](../../Server/Host/Attendance/README.md)

## 梅露铃的签到奖励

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
