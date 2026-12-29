# 召唤服务

## 两周普通 UP

北京时间 2026-12-26 00:00 结束萝菲池，同时开放佛里蒂丝（`c1112`，知识种子）和查尔斯（`c1027`，埃布利斯的宝剑）两个独立普通 UP 池，到 2027-01-09 00:00 截止。每抽 5 枚誓约书签，各自累计 120 次未命中后下一抽保底。神秘、月光排期不变。

服务器在建立公共候选时统一应用 `covenantExcludedHeroes`。拉斯、玫勒赛德丝、永恒不变的黛莉亚及本期暂缓的佛里蒂丝不进入常驻、普通陪跑、愿望单、普通自选箱及随机券。指定 UP 单独计算。玩家现有愿望单保留合规项，空缺按目录补足。详见[常驻 168 人名单与发布核对](../../../Docs/Delivery/CovenantPool.md)。

自动处理成功的抽取结果在 `conversion` 中保留本次成交的金币、银光传承石、花的编号和数量或神器粉末数量。回执重放不再重新计算。`convertedMaterials` 仍是整单合计，旧回执不推断单卡数值。

## 召唤偏好与累计奖励

088SummonStone.sql 从既有召唤回执的 results 元素数初始化累计次数，不覆盖已有偏好和领取数。GET /api/summon 返回 drawTotal、stoneClaimed 和 autoMask。PUT /api/summon/settings 保存 12 位偏好，默认全部关闭。英雄按三星、四星各五种属性配置，神器按三星与四星配置，首次获得受保护。POST /api/summon/stone 以首个未领序号 ordinal 确认整批领取，在同一事务中结算所有完整的 20 抽，响应 granted 为本次实发数量。重试已领序号时返回最新余额且 granted 为 0，跳号和未达标均不发放。领取和抽卡使用同一玩家、区服与事务锁。详见 [SummonStoneTests](../../Tests/SummonStoneTests.cs)。

当前配置包括常驻誓约、历史伊赛丽亚／星辰之歌、接续的萝菲／席格勒赛斯，以及并行的[神秘召唤](#神秘召唤)、[月光召唤](#月光召唤)和[自选组合召唤](#自选组合召唤)。服务器按自己的时钟发布当前有效卡池、生成概率明细和每抽结果，客户端展示已提交回执。英雄资格取自经筛选的现有战斗目录，神器资格取自神器目录的可召唤标记。

## 管理页排期

数据库迁移 [082SummonPlan.sql](../Foundation/Migrations/082SummonPlan.sql) 提供运营覆盖行和历史记录。版本 0 直接读取内嵌目录。后续版本按照期号合并覆盖，费用、保底和概率组仍取服务端模板。管理后台的读取、预览和发布命令分别为 `banners read`、`banners preview` 和 `banners save`，仅使用本机受控标准输入。发布需要匹配当前版本，旧报价在下次操作时失效。已完成交易仍按原回执返回。

召唤状态、选择、扣费、个人硬币兑换与商店当期神器共用当前排期版本。普通池不能重复排同一名英雄，神秘池和组合池各自不能重叠。已开始的卡池锁定起始时间，普通池另锁定 UP 英雄，组合池锁定候选配对。神秘池当期变更名单保留四星及五星保底，新建期号使用新的进度。

## 自选组合召唤

本期海边的维尔萝娜对应雷茵格尔特调饮料，迪埃妮对应不凋零的回忆，童话泰妮布里雅对应噩梦童话。凯隆、维德瑞分别使用无为的引导者、夏夜闪刀。`limitedArtifacts` 单独限定可配置的非常驻 UP，不会进入誓约、普通陪跑和愿望单。已保存但未首抽的过期配对需重新确认，首抽后则保留个人快照，界面、概率和兑换一致。运营后台覆盖排期时仍以实际生效的配对为准。见[完整名单与核对范围](../../../Docs/Delivery/ArtifactRoster.md)。

首期 `group` 的启动窗口为 2026 年 12 月 24 日 00:00 至 2027 年 1 月 14 日 00:00 UTC，含起点，不含终点。配置入口为 [SummonBanners.json](SummonBanners.json) 的 `groupCandidates`，每组绑定一名已开放的非光暗五星英雄及一件可召唤的五星神器。首期采用本服已有的八组候选，缺少原配神器的英雄使用同职业可用神器。限定标识来自 `limitedHeroes`，不把限定英雄加入常驻池、愿望单或召唤券。活动期内保留所有在售配对和商品，下一期使用新的 `startUtc` 生成独立进度、限购及硬币余额。

- `GET /api/summon` 返回 `banner.group`，含候选、选中英雄、锁定状态、个人截止时间、可用货币与商品。未保存三人时概率表与商品为空。灵活的三人组合通过 `PUT /api/summon/group` 保存，请求包含 `bannerId`、`revision`、有序的三个不同 `heroIds`。名单每次变更均产生新报价，旧报价不能用来抽取。
- `POST /api/summon/draw` 复用书签支付、藏书库、回执恢复和广播。每次消耗 5 书签并发 1 硬币，支持单抽和十连，不使用免费次数、保底或愿望单。三个目标英雄均分 1%，三件目标神器各 0.35%，其余五星神器合计 0.7%。按千万整数权重分配，三名英雄之间最多相差一个权重单位。
- 首次扣费和发奖成功在同一事务内锁定名单。个人召唤开放 14 天，即使到全服窗口最后一秒激活也可抽满 14 天。之后只保留 7 天硬币兑换，`group.shopOnly` 为真。个人商店截止时整个卡池从该玩家的响应中移除。失败或重复请求不会启动或延长计时。
- `POST /api/summon/group/exchange` 接收 `bannerId`、`revision`、`requestId`（32 位 GUID）、`offerId` 及 `quantity`（份数，缺省 1，每次 1 至 1,000）。服务端核定单价、限购和剩余背包空间，失败整笔回滚。用相同请求号重试只刷新状态，改变参数会拒绝。返回最新召唤状态，金币、生命之叶与背包另由库存接口刷新。
- 硬币店每名目标英雄 120 币不限，每件目标神器 100 币限 1 件。传说装备及饰品强化石分别为 20、25 币各限 5 份，生命之叶 2 个为 10 币限 5 份，金币 12,000 为 1 币不限。个人召唤期内还可用 240 知识粉末另购每件目标神器各 1 件。

配套迁移为 [079GroupSummon.sql](../Foundation/Migrations/079GroupSummon.sql)，回归见 [GroupSummonTests.cs](../../Tests/GroupSummonTests.cs)。规则参考[国服活动公告](https://www.taptap.cn/moment/843893360950247984?group_id=429095)与[国际服公告资料](https://epic7db.com/news/813-thu-update-content)。本服未设置主线进度门槛。

## 临时藏书库

`GET /api/summon/storage` 在同一只读快照返回藏书库的 `capacity`、奖励实例和英雄、神器背包各自的剩余格数 `heroRoom`、`artifactRoom`。角色尚未初始化时不为查询发放初始英雄，英雄剩余空间可缺省。`POST /api/summon/storage/claim` 仍按原有规则在持有者锁内校验 1 至 10 个不同实例并原子领取，回执包含领取后的剩余格数。客户端暂存选择不写入服务器。回归见 `SummonTests.WishlistAndOverflowUseOwnedSlotsAndKeepAwardIds`。

## 获得记录与当前持有

`GET /api/summon` 在当前区服的愿望单及可见组合池候选范围内返回两份去重的模板 ID 列表。

- `ownedWishIds` 表示当前仍在英雄背包、神器背包或召唤保管箱中的候选，用于“仅显示未持有”筛选。
- `acquiredWishIds` 还包括曾经获得的模板和已传送的五星英雄，用于誓约召唤与精选卡池的“未获得”角标。转移或出售最后一份物品后，不再持有，但仍然获得过。

抽取结果 `isNew` 根据物品类型、玩家、区服与模板判断。初始赠送的英雄不会在发放时创建召唤钱包。传送时，已有钱包的账号在同一事务补写图鉴。先传送再首次打开召唤的玩家和更新前已传送的玩家，仍可通过 `inventory_hero_transfer` 明细识别曾经获得的英雄，再次抽中时补写图鉴。已完成的旧抽取回执保持原样。

隔离 MySQL 8.4 回归使用 `dotnet test Server/Tests --filter FullyQualifiedName~SummonPickupTests`，覆盖赠送英雄的最后一份实例传送后再抽、历史记录缺失补查、同一请求重放和账号隔离。

## 配置 UP 池

[SummonBanners.json](SummonBanners.json) 是服务端内嵌配置。修改 `banners` 后重新构建并重启服务端。已经配好的开始和截止时间由服务端时钟判断，届时无需重启。复制一个活动对象、换用唯一的 `id` 即可增加并行池。下例为三星、四星、五星英雄共享 1.5% 的双日活动，未加入默认排期。

```json
{
  "id": "winter",
  "title": "冬日召唤",
  "startUtc": "2027-01-01T00:00:00Z",
  "endUtc": "2027-01-03T00:00:00Z",
  "bookmarksPerDraw": 5,
  "pityMisses": 120,
  "featuredHeroes": [
    { "heroId": "c1001" },
    { "heroId": "c2011", "skillId": "c2011.s1", "background": "garden" },
    { "heroId": "c1019", "skillId": "c1019.s3", "background": "arena", "poster": "ravi" }
  ],
  "groups": [
    { "kind": "hero", "selection": "featured", "basisPoints": 150 },
    { "kind": "hero", "selection": "elemental", "stars": 3, "basisPoints": 4075 },
    { "kind": "hero", "selection": "elemental", "stars": 4, "basisPoints": 450 },
    { "kind": "artifact", "selection": "all", "stars": 3, "basisPoints": 4500 },
    { "kind": "artifact", "selection": "all", "stars": 4, "basisPoints": 650 },
    { "kind": "artifact", "selection": "all", "stars": 5, "basisPoints": 175 }
  ]
}
```

- `id` 最长 48 个字符。时间推荐写成带 `Z` 的 UTC 日期时间，也可带明确时区偏移。含开始时刻，不含截止时刻。省略一端表示该端不限。
- `featuredHeroes` 的顺序是展示顺序。每项必填 `heroId`，星级取战斗目录真实基础星级。可单独选择未进常驻池的已开放英雄，无需修改常驻白名单 `heroes`。任一英雄未到[开放分界](../../../Config/HeroRelease/README.md)时整池不开放。
- `skillId` 默认取该英雄的 `.s3`。可指定该英雄有演出的非隐藏主动技能。演示背景 `background` 支持 `forest`（默认）、`arena`、`garden`。海报 `poster` 默认 `hero`，按英雄 ID 读取，也可显式选择 `iseria` 或 `ravi` 主题。更换角色时同步更新显式技能和海报，或省略这两个字段。
- 100 个 `basisPoints` 等于 1%，每池各组必须合计 10000。支持最多三位小数，对应一千万份整数权重，不允许截断小数权重。英雄 `featured` 组省略 `stars` 时所有当期英雄平分该组。也可拆成多行，每行指定一个星级和组率。每名当期英雄必须且只能命中一个 `featured` 组，自动从普通组排除。单组内整数权重均分，余数按候选顺序每人分配一个最小单位。神器 UP 仍用 `featuredArtifact` 和对应的 `featured`、`other` 组，见萝菲池。
- 普通 UP 全组共享保底。连续 `pityMisses` 次未抽中当期英雄后，下一抽只在当期英雄中按原权重比例选择。任何当期英雄都重置保底，当期神器不重置。十连逐次结算。保底按池 ID、英雄集合与开始时刻隔离，更换演示或仅调整顺序不会清空。旧配置可继续单独使用 `featuredHero`，不能与数组混填。设置 `selectByStars` 的[神秘召唤](#神秘召唤)单独按星级选人和计数。

## 卡池口径

常驻誓约英雄总概率 51.75%，其中基础三星 41%、月光三星 4.35%、基础四星 4.5%、月光四星 0.5%、基础五星 1.25%、月光五星 0.15%。神器总概率 48.25%，其中三星 40%、四星 6.5%、五星 1.75%。愿望单只调整常驻基础五星英雄与五星神器的可抽名单，各选 7 项。改动愿望单后常驻版本标识随之变化。

本项目每区服在北京时间 03:00 重置免费誓约一次。书签单抽 5 张、十连 50 张。常驻接受史诗书签或誓约书签，客户端按整单余额报价，服务端只扣请求指定的币种。保存愿望单只更新名单和报价版本，保留两种书签余额、免费次数和卡池支持的币种。普通 UP 使用誓约书签。开发访客首次访问一次性取得 60 张誓约书签，正式账号初始书签为零。

## 免费单抽与限定名单

[SummonBanners.json](SummonBanners.json) 的 `dailyFreeCount` 设置每个区服日的基础誓约单抽数，默认 1，设 0 可关闭基础赠送。`resetHourUtc` 默认 19，即北京时间次日 03:00。[邮件](../../../Config/Mail/README.md) 的 `currency/freeCovenant` 在领取日叠加额外次数。每天重置用量和邮件加赠量，不结转。迁移 `073CovenantFree.sql` 在现有钱包中增加两列，原来有免费记录的日期计为已使用 1 次。

状态与抽取回执返回 `freeRemaining`。当常驻誓约启用每日免费且尚有次数，单抽提交 `payment=free`，不扣书签。十连及其他池仍按原有规则计费。使用过时的单抽报价时，服务端返回 `daily_summon_available` 或 `daily_summon_used` 并中止请求，客户端重新获取状态。抽取和邮件领取使用同一玩家锁，在各自事务中保存次数及流水。请求重试读取原回执。

`limitedHeroes` 从英雄基础目录按 ID 排除限定及联动英雄，适用于普通概率组、愿望单、常驻英雄券和萌新自选箱。既有愿望单保留合规项，空缺按目录补足。明确配置的活动 UP 仍能单独选用这些英雄。当前召唤名单中实际移出海边的维尔萝娜。现有战斗目录中另外登记露娜、迪埃妮、赛瑞丝、兰蒂、度假风优芬妮、童话泰妮布里雅及联动角色索尔、梅喧、蒂姬、爱尔菲特，另登记四星活动角色[塞丽拉](https://www.kongbakpao.com/epic-seven-global-update-8/)和联动角色[绊爱](https://www.gamespress.com/en-US/Epic-Seven-Announces-Incredible-Event-New-Collaboration-Hero-Kizuna-AI)，避免常驻扩表时引入。依据[海边的维尔萝娜限定公告转载](https://forum.gamer.com.tw/C.php?bsn=34880&snA=5079)、[获取分类](https://bannerhistory.app/en/e7-acquisition)及[限定活动历史](https://itzdarkvoid.wordpress.com/2020/01/03/epic-seven-limited-character-banners/)，只核对本项目已收录的英雄。

回归 `SummonQuotaTests` 覆盖扩表、旧愿望单修复、真实邮件重试、并发单抽、跨日与零额度。

## 神秘召唤

在 [SummonBanners.json](SummonBanners.json) 的 `moonlight` 池启用 `selectByStars`。首期五星为仆人克萝爱（`c2049`），四星为不法之徒克罗泽（`c2036`）。`featuredHeroes` 每项只需指定 `heroId`，可选预览字段沿用普通 UP 配置。按战斗目录的初始星级和属性分组，必须至少各有一位光暗五星和四星英雄。每档默认选择配置顺序中的第一位，只有一人时固定，保存的人选移出名单时按该档首位补齐。

例如，要额外允许选择一名五星和一名四星，只需把该池的 `featuredHeroes` 替换为以下数组，两个 `featured` 组的概率配置保持不变。

```json
[
  { "heroId": "c2049", "background": "arena" },
  { "heroId": "c2019", "background": "arena" },
  { "heroId": "c2036", "background": "arena" },
  { "heroId": "c2011", "background": "arena" }
]
```

- 每抽消耗 50 神秘奖牌（`mystic_medals`），十连 500。开发环境可通过 GM 设置 `mysticMedals`。
- 每档所选英雄独得该档概率。未选候选不进入本池普通组。参考[神秘召唤概率汇总](https://gacha-data.com/epic-seven/pull_rates/)，当前五星、四星月光 UP 分别为 0.625%、0.9%，普通三星、四星、五星英雄分别为 41%、3.6%、0.625%，三星、四星、五星神器分别为 45%、6.5%、1.75%。实际明细见 `entries`。
- 选择英雄时同时将保底目标切到该星级，默认五星。只有当前档计数，抽中目标时清零，抽中其他英雄或神器时累计一次。五星 `pityMisses` 为 200，四星 `fourPityMisses` 为 110，连续未中达到对应上限后，下一抽必得当前档所选英雄。切档保留另一档进度，同档换人也保留进度。十连按顺序结算。
- 状态与回执的 `selectedFive`、`selectedFour` 返回两档人选，`guaranteeStars` 表示保底目标，`fiveMisses`、`fourMisses` 是两档未中次数。状态上限为 `fiveGuaranteeAfter` 和 `fourGuaranteeAfter`，`misses` 与 `guaranteeAfter` 对应当前目标档。
- [迁移 078](../Foundation/Migrations/078SummonPools.sql) 将原仆人克萝爱单人池的五星进度转到同一排期的新键。按玩家、区服、池 ID 和开始时间保存，修改候选名单或预览不会清零，创建新排期时可调整 `startUtc`。

<a id="银河召唤"></a>

## 月光召唤

常驻 `galaxy` 仅从适格的光暗英雄中抽取。每抽消耗 5 银河书签（`galaxy_bookmarks`），开发环境可通过 GM 设置 `galaxyBookmarks`。普通 `groups` 的三星、四星、五星概率分别为 70%、27.5%、2.5%。强化 `bonusGroups` 的四星、五星概率为 85%、15%。客户端分别读取 `entries` 和 `bonusEntries`。

每轮已付费抽数为 `bonusProgress`。可单抽或批量抽取，每次最多 10 抽且不能超过本轮剩余次数，例如进度为 14 时最多 6 抽，费用为 30。达到 `bonusAfter`（20）时 `bonusAvailable` 从 0 变为 1，进度停在 20。此时必须先提交 `payment=galaxy_bonus`、`count=1` 免费强化召唤，成功后两项归零。两项数值均随状态和回执返回。没有强化资格提交强化时返回 `galaxy_bonus_unavailable`，越过强化节点或尚未领取时提交付费请求返回 `galaxy_bonus_available`，客户端重新读取状态。发放与使用强化次数分别记入 `galaxy_bonus` 流水，独立于每日免费誓约。

隔离库回归使用 `dotnet test Server/Tests --filter FullyQualifiedName~Summon`，分档、换人、强化和并发重试用例见 [SummonPoolTests.cs](../../Tests/SummonPoolTests.cs)。

## API

请求使用区服 Bearer 会话。读取和修改均按当前玩家与区服隔离。

- GET /api/summon 读取余额、免费刷新、愿望单与概率。按 `serverTimeUtc` 对时，抵达 `nextBannerChangeUtc` 时重新读取。该字段为最近的未来开放或截止时刻，无后续变化时为空。`featuredHeroes` 返回所有候选、`stars` 及预览配置。普通池的 `featuredHero` 为首名，神秘池为所选五星。用 `entries` 展示实际概率。
- PUT /api/summon/wishlist 提交 heroes 和 artifacts 两组 ID。
- PUT /api/summon/selection 提交 `bannerId`、`revision`、`heroId`，返回完整召唤状态。无效目标返回 `invalid_selection`。实质变化时更新版本并在同一事务记入 `summon.selection.changed`，以玩家和目标英雄 ID 留痕。选择和抽取共用玩家锁，旧报价返回 `banner_changed`，需要重新读取后确认。
- POST /api/summon/draw 提交 bannerId、revision、count、payment、requestId。主支付取该池 `payment`，支持 `bookmarks`、`mystic_medals` 和 `galaxy_bookmarks`，按池规则另可用 `free`、`epic_bookmarks` 或 `galaxy_bonus`。跨池换币返回 `invalid_payment`，余额不足返回 `insufficient_bookmarks`。请求 ID 为非空的 32 位 GUID。网络重试必须复用原请求 ID 和参数，即使已换人也返回原回执。
- GET /api/summon/draw/{requestId} 或 GET /api/summon/draw/latest 读已完成回执。回执的 `bookmarks`、`epicBookmarks`、`mysticMedals` 和 `galaxyBookmarks` 是提交时余额。客户端正常刷新使用当前状态接口。
- GET /api/summon/storage 读保管箱。POST /api/summon/storage/claim 根据 instanceIds 原子领取不超过 10 个实例。

抽取、收费、回执、保底、物品发放和审计同事务完成。抽卡前按整批最坏情况核验英雄、神器和保管箱组合容量。背包存满后剩余实例进入保管箱，领取时保留原实例 ID。保管箱最多 400 件。

### 活动时间与顶栏道具

[竞技场段位](../ArenaTower/README.md)的手动领奖复用天空石余额与 `summon_wallet_entry` 流水。领取事务使用同一玩家锁，操作标识为 `tower-rank-{rankId}-{division}`。本区服内同一玩家每档仅入账一次，保留流水供段位页面核对。

伊赛丽亚测试池在北京时间 2026-12-03 03:00 结束，萝菲／席格勒赛斯在同一时刻接续开放，至北京时间 2026-12-26 00:00 结束。普通池沿用五星 UP 英雄 1%、当期五星神器 1.05%、其他五星神器共 0.70% 等原测试 UP 组率，以独立卡池 ID、当期角色和开始时刻分别保存保底。活动范围含开始时刻，截止时立即从状态移除并拒绝新抽取。已有回执仍可读取。

`SummonTests.RaviPickupBeginsWhenIseriaEndsAndUsesItsOwnFeaturedPair` 核对交接前后、`c1019` 和 `efw01` 的确切权重、保底命中和重置。新增回归修前因缺少萝菲池失败，修后 `FullyQualifiedName~SummonTests` 共 55 通过、9 个依赖独立 MySQL 的用例跳过。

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


## 2026-12-04 第三批十人接入（Rules20）

本批十名三星进入原有召唤选择范围，白名单49→59；保持其他组率、原UP/保底和每类7愿望单规则。本批三星分组沿用4100bp/435bp；实际数据库发放、幂等和同名英雄独立实例由最终23/1140集合验证。 采用、提交和发布状态及完整证据见[第三批记录](../../../Docs/Delivery/HeroReleaseBatch3.md)。本批源码接入与现用试玩分开记录；未打包或切服。

## 开发 GM 目录

仅[本机开发服](../Foundation/README.md#本机开发功能)注册 GM 入口，且仅在此环境为旧游客初始化测试书签。正式账号和运营奖励沿用钱包及邮件规则。

GM 状态投影在原资源余额外读取 `hero_growth_item_config` 的名称、图标与品质，保留零余额物品，使企鹅等配置材料可按中文名查找。`towerSkip` 复用原 GM 幂等操作和玩家事务锁，将当前账号目标交给独立 `GmTowerProgress`；它不调用召唤、发奖或库存发放。解锁表需追加迁移 `051GmTowerUnlock.sql`，目标和上限同时返回 GM 快照。

开发 GM 响应追加 owned 数组，以 kind/key/count 表达当前认证账号、当前 realm 的角色、神器和装备实例数量。计数来自三张既有库存表，并在现有 owner 锁与发放/幂等审计同一事务内读取；资源仍使用 resources.value。目录包含某模板不代表拥有数量，也不能把本次请求的发放份数当作当前拥有量。此响应扩展不新增迁移或改变发放。
