# 萌新签到和五星自选箱验收

## 复查入口

本机打开[六组实机对照](../../.artifacts/CheckInDec18/Compare.html)，可切换原片、项目画面、叠图和差分。验收图、录音与日志留在本机，未打入客户端。每日物品键、数量和账号等级见[签到配表](../../Config/Attendance/README.md)。

| 用户提供的参考录像 | 文件时间（秒） | 核对内容 |
| --- | --- | --- |
| `2026-12-05 07-19-11.mp4` | 629.60–646.23 | [已签两天](../../.artifacts/CheckInDec18/Dec05.png)、按住查看说明、关闭 |
| `2026-12-10 21-55-49.mp4` | 846.45–854.18 | [盖章](../../.artifacts/CheckInDec18/Flash.png)、[寄信提示](../../.artifacts/CheckInDec18/Late.png)、[已签三天](../../.artifacts/CheckInDec18/Dec10.png)、[券箱](../../.artifacts/CheckInDec18/Chest.png) |

文件名日期仅供定位，公开发布日期、播放倍速未知。签到页不涉及角色形态。两段原片均为 2348×1320，按[亮度和色彩标记](../../.artifacts/CheckInDec18/Videos.json)采用 TV 有限范围、BT.709 矩阵、原色和传递函数，转换为全范围 RGB。按原尺寸对照完整画面，保留鼠标和背景差异。

## 规则与替换

- 每个区服角色可参加一次，已有角色也从第 1 天开始。累计登录 14 天，中断只重置连续天数。前七天等级依次为 1、4、8、12、16、20、24，之后保持 24。等级不足保留签到记录，升级回大厅后可在同日补发。一次补发合并为一封 30 天有效的邮件。邮箱满时留存进度，清理后重试。
- 第 4、11 天各发上级装备强化石 12 个，第 5 天发 30 万金币，第 12 天发 500 天空石，替代催化剂等暂未使用的奖励。连签第 2 天起额外发生命之叶 1 个和史诗书签 20 个。原片未展示绿色书签的说明，按项目可用于常驻召唤的同图标物品匹配。
- 第 7、14 天的券箱按需求分成五星英雄自选箱、五星神器自选箱。两箱共用券箱图标，有不同名称、说明、物品键和库存。邮件领件后在背包「道具」里独立堆叠。当前已完成物品和兑换接口，玩家选取界面等用户提供参考图后接入。箱子会保留，不会自动开箱。
- 候选来自普通誓约召唤的五星愿望单，核对时有 24 位英雄和 8 件神器。排除光暗英雄及限定英雄海边的维尔萝娜。后续常驻池增收限定英雄时需同步维护[候选规则](../../Server/Host/Inventory/README.md)。每次确认消耗对应箱子 1 个，获得自选实例 1 个，不改召唤保底。满背包不扣箱。

## 实现位置

- [签到入口](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.Attendance.cs#L38)在打开梅露铃日历时同步开始记录萌新签到，两个页面依次显示。[日历会话](../../Assets/Game/Modules/Home/Scripts/RookieCalendar.cs#L36)使用服务器日期，掉线后读取进度确认结果。活动完成后本次登录不再弹出。[服务端账本](../../Server/Host/Attendance/RookieStore.cs#L21)和[迁移 068](../../Server/Host/Foundation/Migrations/068RookieCheckIn.sql)负责去重、门槛与寄信。
- [预制体](../../Assets/Game/Modules/Home/Res/Prefab/RookieCalendar.prefab)由[生成器](../../Assets/Game/Editor/ArenaUiBuilder.Rookie.cs#L23)生成。[绑定逻辑](../../Assets/Game/Modules/Home/Scripts/RookieCalendarBinder.cs#L11)管理长按、盖章和关闭，文案使用 [rookie 系列键](../../Assets/Game/Modules/Arena/Configs/ArenaZhHans.json)。[邮箱](../../Assets/Game/Modules/Mail/Scripts/MailWindowBinder.cs#L146)点附件图标可查看整封清单，领取按钮直接领件，主奖励排在加赠之前。
- [客户端接口](../../Assets/Game/Modules/Home/Scripts/ChoiceBoxApi.cs#L35)通过 `FetchChoicesAsync` 读取候选，`RedeemChoiceAsync` 提交模板和 32 位十六进制请求 ID。通信中断时原参数重试，改选需新 ID。[服务端兑换](../../Server/Host/Inventory/InventoryStore.Choice.cs#L56)校验登录、选项、数量、容量，并在同一事务扣箱和发放。

## 画面与声音

[素材校验](../../.artifacts/CheckInDec18/VerifiedArt.json)核对 22 项复用素材和 11 项新增素材。简体中文静态标题条来自第二段录像 850 秒，格子、说明、按钮和动效实时绘制。[来源与复查命令](../../Tools/Attendance/README.md)

- 850 秒稳定帧与项目的 RGB 通道平均绝对差（0–255）从[初版](../../.artifacts/CheckInDec18/Trial/Stable2348.png)的 11.177 降至[当前版](../../.artifacts/CheckInDec18/Current/Stable2348.png)的 10.691。[分区记录](../../.artifacts/CheckInDec18/Metrics.json)中左侧横幅为 2.881、标题与规则 15.921、十四格 18.392、连续奖励 9.648、底栏 8.624。仍可见奖励替换、字体渲染、发光与粒子时相、底层大厅和光标差异。
- [宽屏](../../.artifacts/CheckInDec18/Current/Stable2464.png)与[窄屏](../../.artifacts/CheckInDec18/Current/Stable1536.png)另验布局。长按对照包括[第 1 天](../../.artifacts/CheckInDec18/Current/Hold1_2348.png)、[英雄箱](../../.artifacts/CheckInDec18/Current/Hold7_2348.png)和[神器箱](../../.artifacts/CheckInDec18/Current/Hold14_2348.png)。
- 复用梅露铃签到演出，30 帧每秒，第 11 帧[盖章并压暗](../../.artifacts/CheckInDec18/Current/Light2348.png)，约 0.35 秒后显示[通用寄信提示](../../.artifacts/CheckInDec18/Current/Toast2348.png)。已试听[第一段原声](../../.artifacts/CheckInDec18/OpenB.wav)、[第二段原声](../../.artifacts/CheckInDec18/RefOpen.wav)和[Unity 实录](../../.artifacts/CheckInDec18/Current/Mix.wav)。一段可听到一次提示，另一段有间隔约 0.42 秒的相似声音，第二声来源未确认。项目每次实际寄出时播放一次 `se_ui_calendar_eff`，只查看时不重播，未添加语音。

## 验证边界

- [服务端回归](../../.artifacts/CheckInDec18/Server/OrderFinal.trx)在隔离 MySQL 8.4 通过 130/130，覆盖签到、补发、邮件排序和两箱兑换。修复前有[附件顺序失败记录](../../.artifacts/CheckInDec18/Server/OrderRed.trx)。
- [隔离 HTTP 实测](../../.artifacts/CheckInDec18/Live/Api2/Trial.json)走完 14 天及 13 次连签，分别兑换 `c1095` 和 `efw01`，箱子各从 1 减到 0，实例各增加 1，原请求重试未重复发放。[Unity 联调](../../.artifacts/CheckInDec18/Runs/LiveUI/Tests.xml)通过 5/5，使用 9 级账号验证第 3 天签到、邮件和两类候选。此后调整邮件主奖励排序，已通过服务端回归，未重复整轮 14 天 HTTP 演练。
- [Unity 画面和录音](../../.artifacts/CheckInDec18/Runs/Current/Tests.xml)用实测响应复现，7/7 通过。临时取样脚本已移除。[首轮回归](../../.artifacts/CheckInDec18/Runs/Final/Tests.xml)有 1 项邮件刷新滚动测试失败，640×480 下 30 人列表不足一屏，测试前已夹回顶部。改用 60 人并检查可滚动前提，未调整正式列表。[最终 PlayMode 回归](../../.artifacts/CheckInDec18/Runs/Release/Tests.xml)通过 22/22。[资源地址与预制体检查](../../.artifacts/CheckInDec18/Collector.log)通过。
- [本机服务](../../.artifacts/CheckInDec18/Live/Api3/Health.json)已更新，保留原库。健康检查返回 200，未登录访问自选接口返回 401。未打独立客户端包，未部署生产，未验收玩家选取界面。
