# 国际服英雄推出时间线

截至 2026-12-03，共核对 **392 个可玩英雄 ID**，包括 3 星 107 名、4 星 69 名、5 星 216 名。星级取官方名录的初始星级。不同属性、职业或转职形态按各自的官方 ID 计。名录中的剧情镜像 `c0001`、`c0002` 排除，可玩玫勒赛德丝和外太空的玫勒赛德丝分别保留。最后一位已开放的英雄是 2026-11-26 03:00 UTC 推出的兔女郎女仆赛西莉亚 `c5002`。Psyche 的神秘召唤安排在 12 月 10 日，未计入本次快照。[官方名录](https://static-pubcomm.onstove.com/gameRecord/epic7/epic7_hero.json) · [赛西莉亚开放公告](https://store.steampowered.com/news/app/5019180/view/694277726961403298) · [Psyche 官方预告](https://page.onstove.com/epicseven/global/view/14660493)

## 交付文件

- [Timeline.json](Timeline.json) 保存全量时间线、每行来源、证据精度和项目开放配置，是接下来更新英雄的顺序依据。
- [Missing.md](Missing.md) 是时间线和项目可战斗目录的差集，可按开服批次和发布日期阅读。分界前共 203 名，当前项目已配置 77 名，缺 126 名。缺失按初始星级分为 3 星 67 名、4 星 20 名、5 星 39 名。佛里蒂丝本人单列为分界日缺失。
- `Tools/CharacterAssets/ReleaseQueue.py` 离线核对时间线和战斗源表、生成目录的一致性，并输出缺失名单与可用表格程序打开的 CSV。

## 来源和日期口径

时间线以英雄首次能在国际服取得或解锁的 UTC 日期为目标。官方名录和 Epic7Tools 名单交叉核对了 392 个 ID 和初始星级。`corroborated` 行取可追溯首发公告、同版更新内容或开服当天实拿记录。`indexed` 行保留 Epic7Tools 的日期线索，其中可能混有公告日和服务器开放日，导入对应批次前仍需对照首发证据。`earlyRoster` 行只记录早期名录于 2018-11-15 已列名，国际服开服日是 2018-11-08，这些行的单独开放日期与内部先后待考。同日和日期待考的同批行按 ID 稳定排列，便于多次更新。已知的例外按独立记录改正，例如赛瑞拉见 2019 年 1 月挑战，玩偶制作家波露媞亚见 2020-08-06 官方预告。[开服公告](https://newsroom.smilegate.com/news/1541744206) · [日期索引](https://epic7tools.dev/heroes/) · [初期名录](https://www.touchtapplay.com/epic-seven-list-of-charcters/) · [赛瑞拉挑战公告镜像](https://www.kongbakpao.com/epic-seven-global-update-8/) · [转职官方预告](https://www.youtube.com/watch?v=uHvCcpS407U)

只在用户明确要求更新角色或追踪国际服时，复核新公告和旧日期、更新 `asOfUtc` 与时间线，再按名单从早到晚处理尚未配置的角色。批次中的日期待考项优先查首发证据。已有导入顺序工具 `ExportRosterQueue.py` 留作历史资产顺序复核，新增角色按本时间线处理。变更后的缺失名单用以下命令更新。

签到英雄 Renoa `c1193` 的活动在 2026-09-17 维护后上线。按国际服 10:00 UTC 刷新及第七次签到条件计算，维护后在刷新前首次签到的玩家最早于 9 月 22 日领取，当天的实战记录也与这一日期吻合。[签到公告存档](https://epic7db.com/news/epic-seven-x-chaos-zero-nightmare-collaboration-celebration-special-event) · [维护公告存档](https://epic7db.com/news/917-thu-maintenance-notice) · [当天实战](https://www.reddit.com/r/EpicSeven/comments/1wn5kxu/seal_works_on_renoa/)

```powershell
& ./.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/CharacterAssets/ReleaseQueue.py --output Config/HeroRelease/Missing.md --csv .artifacts/HeroRelease/Timeline.csv
```

## 技能规则提问

向用户询问某名英雄的技能规则时，附上对应版本、觉醒及强化条件的技能描述原文；状态或其他技能参与交互时一并附相关说明。先说明原资料不能确定的边界，再给具体场景和互斥选项，不能只问内部字段或抽象的触发编号。裁定写入本批记录并补回归；详细约定见[技能规则澄清](../../Docs/Development/ProjectStandards.md#技能规则澄清)。

## 项目开放分界

分界选用火系 5 星佛里蒂丝 Politis `c1112`，2021-01-28 03:00 UTC 国际服首开，含分界同日。海上幽灵佛里蒂丝 `c2112` 和未知开拓者佛里蒂丝 `c5112` 是后续发布的独立英雄。[普通版开放公告](https://page.onstove.com/epicseven/global/view/6739999) · [普通版官方预告](https://www.youtube.com/watch?v=TA8MJaK-ZnY) · [海上幽灵公告](https://page.onstove.com/epicseven/global/view/10111857) · [未知开拓者官方预告](https://www.youtube.com/watch?v=XpCW93B138g)

项目原先配置 70 名。分界后暂时隐藏史瑞杰思 `c1034`、济纽亚 `c1055`、修尼尔 `c1060`。新竞技场第 44、69、80、86、95 关以洁若米亚 `c1079` 替换史瑞杰思，第 67、77 关以凯隆 `c1023` 替换济纽亚，沿用站位、关卡等级、星等、觉醒和配装。既有角色资源、库存实例、历史对局、首通阵容、已投递邮件与已确认投递批次保留。未确认的旧邮件预览在投递前按当前分界再验证。[史瑞杰思官方预告](https://www.youtube.com/watch?v=GSVM0odHd-w) · [济纽亚公告](https://page.onstove.com/epicseven/global/view/10084476) · [修尼尔公告](https://page.onstove.com/epicseven/global/view/10516863)

藏起的旧编队槽位显示为空。已有召唤暂存随分界隐藏，恢复开放后可继续领取。已拥有但暂隐的实例仍占用实际库存容量。玩家资料的代表英雄使用可开放的库存，既有头像、历史回执以及开发角色实验室资源各自保留。

`cutoffId` 随 Host 嵌入，调整角色分界时重新发布 Host。推进分界时选有明确日期的英雄 ID，恢复全部项目已配置英雄时设为 `null`。运行时使用同一开放规则。此更改无需新增数据库迁移，现行试玩 Host 尚未切换。

## 验证记录

离线核对了 392 行官方 ID、中英文名与初始星级以及 70 条战斗源表和生成目录。`DataCheck.json`、完整 CSV 和来源快照留在 `.artifacts/HeroRelease` 与 `.artifacts/HeroReleaseSource`。早期名录的 102 项只记录已列名时间；36 项有独立可追溯证据，254 项是日期索引线索。

旧版角色准入和防守阵容测试 5 项失败，旧编队投影与未确认邮件回归 2 项失败。修后主工作区的真 MySQL 8.4 独立 schema 全量 826 项通过，0 跳过。回执位于 `.artifacts/HeroRelease/TowerRed.trx`、`LegacyRed.trx` 和 `FinalServer.trx`。测试覆盖冻结选角动作、后期开战与发放拒绝、旧记录保全、真实背包／编队／保管箱／邮件事务。此次验收用行为和数据对比，画面、音效和签名包不适用。

## 缺失名单首批十人

用户指定的戴丝蒂娜及九名光暗英雄已接入源码目录，项目战斗配置由70名扩至80名，分界前可用77名。开放分界仍为c1112。本批原素材、权威规则、刻印、养成迁移041和召唤概率来源见[接入记录](../../Docs/Delivery/HeroReleaseBatch1.md)。本机已分发服务与客户端版本各自按发布记录确认。

## 第二批十人接入状态

按固定Timeline完成第二批十人目录后，主目录为90人；ReleaseQueue同源生成的Missing显示至佛里蒂丝c1112含本人剩余117名，后截止3名保持hidden。顺序仍由固定Timeline/order_key决定，主线计数只在受限采用及逐批远端核验后推进。规则19、数据库与图形验证范围见HeroReleaseBatch2；B03普通形态录像路径/时段已向用户询问，未检索到不等于不存在。


## 第三批十人接入状态

固定时间线第三批c3001–c3005、c3011–c3015接入后源码目录100人，分界前已配置97人；至佛里蒂丝c1112含本人仍缺107人，后截止3名保持hidden。Missing由同源ReleaseQueue离线生成，下一批为c3021–c3025与c3031–c3035。Rules20、043、三公开槽与隐藏追击、原skin修复和验收边界见[第三批记录](../../Docs/Delivery/HeroReleaseBatch3.md)。原表character.skin非空时须逐行写入battleSkin，空值沿default；不可统一猜default。未打包或切换试玩。

## 2026-12-04 第四批十名角色（Rules22）

第四批c3021–c3025、c3031–c3035新增十名后，源码目录110人；截至佛里蒂丝c1112（含）仍待97人，分界后3名继续隐藏。Rules22、046成长迁移、原生模型／技能图／原文及召唤入口完成。真实MySQL1386/1386零跳过、Python113/113，Native分项与未验范围见[第四批记录](../../Docs/Delivery/HeroReleaseBatch4.md)。未打包部署，用户已取消关机。 下一批固定队列c3041–c3045、c3051–c3055，后续B05规则版本预留24；原普通形态和转职分别核，不用转职替代。
## 2026-12-05 第五批十名英雄（源码与验收）

固定2026-12-03时间线的第五批c3041–c3045、c3051–c3055已完成源码主干采用。120人目录对应分界前已配置117、分界前缺86；佛里蒂丝c1112本人单列缺失，含分界仍缺87，分界后3名继续隐藏。Missing已与本批目录按同源窄差异同步，不表示Player已发布。未触发新国际服追踪或依赖升级。 [完整证据与边界](../../Docs/Delivery/HeroReleaseBatch5.md)。

## 2026-12-05 第六批十名英雄（Rules25）

固定时间线下本批目录130人，分界前127已配置、76缺失，含佛里蒂丝本人仍缺77。本批完成验证推送后暂停，等用户明确继续，不启动B07、不关机。 [完整验收与边界](../../Docs/Delivery/HeroReleaseBatch6.md)。
