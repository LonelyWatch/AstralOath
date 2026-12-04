# 召唤服务

当前可用卡池为誓约召唤和伊赛丽亚／星辰之歌。服务器生成概率明细和每抽结果，客户端展示已提交回执。英雄资格取自经筛选的现有战斗目录，神器资格取自神器目录的可召唤标记。

## 卡池口径

英雄候选还需符合[国际服开放分界](../../../Config/HeroRelease/README.md)。当期英雄在分界之后时，该 UP 池暂不接单。开发 GM 的英雄发放同样检查分界，已有请求可返回原回执。

配置文件是 `SummonBanners.json`。用户提供的 2026-11-18 国服召唤录像 03:21.0 显示基础四星 4.5%、月光四星 0.5%，本批按这两个原版分组接入六名四星光暗。基础五星 1.25%、月光五星 0.15%，神器三星 40%、四星 6.5%、五星 1.75%。原片的基础三星 41% 与月光三星 4.35% 共 45.35%；当前尚未接入三星月光角色，项目沿用这 45.35% 的三星基础组。英雄总概率 51.75%、神器总概率 48.25%。[原版游戏内概率表](../../../.artifacts/summon-fidelity/reference/rates-table-201.0.jpg)伊赛丽亚池里，五星英雄 1%、四星英雄 4.5%、三星英雄 41.25%，当期五星神器 1.05%、其他五星神器合计 0.7%、四星神器 6.5%、三星神器 45%。

相同分组的物品均匀分配，整数权重显示到十万分之一百分点。愿望单只调整常驻基础五星英雄与五星神器的可抽名单，各选 7 项。改动愿望单后常驻版本标识随之变化。UP 池只保底伊赛丽亚，120 次未取得后下一抽保证，抽到她重置。每次十连顺序处理全部十个位置。

本项目每区服在北京时间 03:00 重置免费誓约一次。书签单抽 5 张、十连 50 张。常驻允许选择史诗书签或誓约书签，UP 使用誓约书签。开发访客首次访问一次性取得 60 张誓约书签，正式账号初始书签为零。

## API

请求使用区服 Bearer 会话。读取和修改均按当前玩家与区服隔离。

- GET /api/summon 读取余额、免费刷新、愿望单与概率。
- PUT /api/summon/wishlist 提交 heroes 和 artifacts 两组 ID。
- POST /api/summon/draw 提交 bannerId、revision、count、payment、requestId。支付类型为 free、bookmarks 或 epic_bookmarks。请求 ID 为非空的 32 位 GUID。网络重试必须复用原请求 ID 和参数。
- GET /api/summon/draw/{requestId} 或 GET /api/summon/draw/latest 读已完成回执。回执余额是提交时余额。客户端正常刷新使用当前状态接口。
- GET /api/summon/storage 读保管箱。POST /api/summon/storage/claim 根据 instanceIds 原子领取不超过 10 个实例。

抽取、收费、回执、保底、物品发放和审计同事务完成。抽卡前按整批最坏情况核验英雄、神器和保管箱组合容量。背包存满后剩余实例进入保管箱，领取时保留原实例 ID。保管箱最多 400 件。

### 活动时间与顶栏道具

本机伊赛丽亚测试池在北京时间 2026-12-03 03:00 结束，由 summon-banners.json 的 endUtc 控制。保留原有起点与保底记录。状态返回 serverTimeUtc 和当前有效池的 endUtc，服务端在截止时立即拒绝该池的新抽取，已有回执可继续读取。

迁移 013 为已有区服钱包增加道具余额表。GET /api/summon 额外返回 goldTransmitStones、galaxyBookmarks、mysticMedals、skystones 四个整数。没有发放记录的玩家为零；誓约书签、史诗书签、免费次数维持原有来源。隔离 MySQL 用例验证非零余额在十连和服务重启后仍可读取。

## 五星频道播报

POST /api/summon/draw 的 channel 为 1–9999 的公用频道号，省略使用 1。回执记录目的频道。个人抽取锁和幂等回执覆盖扣款、抽取、库存或溢出、审计及所有五星播报。服务端根据每项结果的 Stars 与 Kind 写入 hero5 或 artifact5，保留十连获得顺序。持有频道顺序锁后分配消息 ID，再一起提交。提交后唤醒该区该频道的在线监听者。同一请求并发重试只播报一次，复用原请求号切换频道返回冲突。客户端没有自行发布奖励播报的接口。

Server/Tests/SummonTests.cs 的 GuaranteedDrawBroadcastsOnceToSelectedChannelAndRejectsForgedNotices 覆盖固定保底英雄、固定五星神器、三星不发、并发重试、隔离频道、推送唤醒及 HTTP 禁止伪造。实际隔离 MySQL 回执为 .artifacts/arena-tower-review/chat/broadcast-final.trx。数据库修改见 Server/Host/Foundation/Migrations/022_summon_chat.sql 和 025_chat_announcement_kind_width.sql。

## 国际服时间线首批十人入池

新增戴丝蒂娜 `c2022`、暗影萝季 `c2003`、流浪者席可 `c2004`、外太空的玫勒赛德丝 `c2005`、审判者绮世 `c2006`、执行官维德瑞 `c2007`、红焰亚敏 `c2008`、血剑卡琳 `c2011`、黑暗的科尔布思 `c2012`、杀手卡尔图哈 `c2013`，白名单从 29 人增至 39 人。戴丝蒂娜可选入基础五星愿望单，三名五星光暗进入现有月光五星组，六名四星光暗在新月光四星组内均分。UP 池仍按其当期规则选取基础角色及限定五星。

原先四星基础组的 500bp 依原片拆成 450bp 基础与 50bp 月光，四星英雄合计仍为 5%。各分组由 `SummonCatalog.Entries` 在本项目已接入的实际名单内均分；新增英雄后已有七名英雄和七件神器愿望单保持，玩家可自行改选戴丝蒂娜。

两阶段失败回归分别验证缺名单和缺四星月光组。修改后 `HeroReleaseSummonTests` 在独立 MySQL 33583 上 3 项通过、0 跳过，覆盖十人的精确权重边界选择、总率与七项愿望单，以及逐人真实发放事务、同请求幂等、不同实例与入库。日志在本批 `.artifacts/HeroRelease/NextBatch/SummonMysqlGreen.trx`。固定 r4262 的 `gacha_ui` 与 `gacha_ui_list` 仅提供卡池和界面字段，概率依据使用原版实机表。

## 第二批十人适格白名单

第二批新增c2017、c2018、c2020、c2031、c2032、c2033、c2035、c2037、c2047、c2050，共8名光暗四星和2名光暗五星；沿用光暗四星50bp、光暗五星15bp总组，只扩适格候选，愿望单每类7项保持。最终独立MySQL定向16/16和全984/984包含召唤事务/并发幂等回归，未切换现用服务。
