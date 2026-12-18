# 竞技场百关的阵容和配装来源

下文为 2026-11-30 的历史采样与旧版设计。2026-12-18 的百关阵容、等级、职责配装与统计口径见[当前配表说明](../../Config/ArenaTower/README.md)与[实测记录](../Delivery/ForgeTower.md)。历史名单只用于对照，新增英雄没有同形态样本时使用显式职责参考。

核对日期为 2026-11-30。普通竞技场的四人队、初学者竞技场和装备库分别采样。百关的难度、关序、练度、站位、每件装备词条由项目设计。

## 普通竞技场四人防守

2020-07-11 的国际服前百名原帖逐队列出四人。使用仓库工具读取保留的原始韩文页面，得到 **100 个名次、400 个英雄位置、85 种不区分站位的阵容和 42 种英雄形态**。同队出现在多个名次属于多次观测。原表有名次和英雄名，未给出精确前后排、装备和速度。复查当天原站对本机的实时请求返回 HTTP 403，历史页面归档的 SHA-256 为 `c67d051ef1228dfe10636d38c757bfbed4c8402f332047672dc13e6d2e8eba88`。[原作者排行](https://m.hungryapp.co.kr/bbs/bbs_view.php?bcode=epicseven&pid=125785)

2026-10-28 的玩家实拍展示普通竞技场的 5,143 分对手，红方四个 60 级位置可见。按画面从左、上、右、下，分别是 Lisette、Harsetti、Notos、Monarch of the Sword Iseria。此图提供一支独立的近期防守队和站位依据。画面未展示四人的装备与速度。[当事玩家帖子](https://www.reddit.com/r/EpicSeven/comments/1xhyr7v/how_the_in_the_living_fuck_are_you_supposed_to/) [原始游戏画面](https://i.redd.it/ml1msmbbk9yh1.jpeg)

2026-08-04 的另一张玩家原图标题为 Rookie Arena，显示 Ruele of Light、Boss Arunka、Lone Crescent Bellona、Lady of the Scales。它只用于核对新手竞技场；该讨论区的文字阵容、三人公会战和 RTA 均未计入上面的普通竞技场样本。[当事玩家帖子](https://www.reddit.com/r/EpicSeven/comments/1vfpxw3/arena_defense_help/) [原始游戏画面](https://i.redd.it/euez4ovdvfhh1.png)

## 配装来源

Fribbels Hero Library 收集由优化器扫描并验证的实装。它公开英雄、套装、神器代码、GS、攻击、防御、生命、速度、暴击、暴伤、命中和抵抗。作者说明展示面板会按其规则折算神器与刻印，攻击、防御及生命可作约 2% 扰动。一条记录的字段来自同一套装备；它并不提供普通竞技场比赛标识、六件装备原始词条或逐槽强化记录。[资料库](https://fribbels.github.io/e7/hero-library.html) [作者采集说明](https://www.reddit.com/r/EpicSeven/comments/11azp1t/fribbels_e7_hero_library/) [公开页面读取代码](https://github.com/fribbels/fribbels.github.io/blob/master/e7/heroBuilds.js)

本地 `.artifacts/arena-defense-design/responses/` 保存逐英雄匿名响应，`equipped-builds.json` 记录每名英雄的样本数、上传时间范围和响应原文 SHA-256。按 GS、日期及内容稳定排序，选出第 0、10、25、50、75、90、100 百分位处的**整条实装**，保留套装与所有面板属性之间的关系。百分比字段为原站整数百分数；项目配表的基点字段需对应换算。举例，`fhl-20261130-c1070-p50` 指 Krau 实装库中位附近的一个实测样本。未能下载的英雄记为无数据。原表不公开可按玩家匹配的标识，无法把某条实装认定为上述榜上一位玩家的同套装备。

## 重现与利用

这次成功读取 **42 名英雄的 88,757 条配装记录**，其中不少英雄的响应在 3,000 条截止。与项目角色代码严格匹配，例如 Krau（c1070）样本 p50 是 2025-05-27 上传的速度四件、生命两件，GS 413，速度 218、生命 26,037、防御 1,675、抵抗 123%。另有 35 名公开英雄的响应未能读取，采集时端点返回 403。项目梅赛德丝 c1005 在该站名为 Mercedes 的条目使用 c0002；该响应未取得，未把 Celestial Mercedes 的装备代入。

运行 `Tools/Arena/ImportTowerDefenses.py --html .artifacts/arena-defense-data/hungryapp-m.html --output .artifacts/arena-defense-design/arena-defense-100.json` 可重建四人队清单。配装采集使用 [CollectArenaBuildReferences.py](../../Tools/Arena/ColleArBuReferenB5E4.py)，按 Fribbels 网页的公开查询保存每名英雄的响应。用 `--offline --date 2026-11-30 --responses .artifacts/arena-defense-design/responses --output .artifacts/hero-growth-review/equipped-builds-replayed.json` 从本机归档重建，42 个有效响应的散列、采样数和面板均与采集结果逐项一致。

关卡设计可以引用历史阵容名次、近期公开阵容或带英雄与分位的实装编号。借用相同定位角色的面板时应同时记录双方角色和用途。开局减员、换同定位英雄、下调装备、补逐件词条及指定顺序均属于设计取舍，公开样本中缺失的原件数值保留未知。
