# 服务端背包与养成

[迁移 101](../Foundation/Migrations/101EquipmentCapacity.sql) 将装备背包的初始容量设为 2,000 格。已有容量不足的背包直接补至 2,000 格，并递增库存版本供客户端重新读取。穿戴中的装备仍计入容量。英雄与神器背包各自独立。

## 刻印记忆

成长报价按当前英雄实例返回 `imprintRank`、`imprintUnlocked`、`imprintSelf`、可用同组副本实例 `imprintSources` 和单价 `imprintSourceGold`。锁定、收藏、代表、已上阵、携带装备及已投入觉醒、技能强化或刻印的副本不列为候选。副本按初始 3、4、5 星暂定每个 600、900、1,200 金币，前两档尚待实机核对。角色专属材料和未知的石板按背包物品报价扣款，每件提高一档。

- `imprint` 只接受副本实例列表或物品编号与数量中的一种。服务器在成长事务中重新核对当前角色、刻印档位、消耗总价及实际可用副本，防止重复消耗或超出上限。消耗副本按原规则返还精灵之花。
- `imprintUnlock` 需要至少一档刻印并消耗 1 个 `potentialShard`，首次解锁切到自身模式。`imprintSwitch` 免费选择队伍或自身模式。
- 三项操作均沿用成长版本和幂等回执。参见[刻印回归](../../Tests/HeroImprintTests.cs)。

## 物品与装备

`EquipmentReforge` 对强化记录完整、可强化、85 级 +15 的装备提供报价。重铸消耗 200 星辉熔晶和 35 万金币，使用原有版本、幂等和流水机制在同一事务升至 90 级。保留实例、词条种类、强化等级、强化次数、锁定和穿戴关系。

运营邮件和活动可直接发放已登记背包物品、强化材料、固定训练及竞技场装备。领取时，挑战旗帜通过 `PlayerFlags` 更新时钟，征服点数进入 `arena_tower_wallet`，其他奖励仍进入原有物品或钱包账本。同一邮件的收件状态和所有奖励共用事务。详见[运营目录](../Mail/README.md#运营目录)。

仅[本机开发服](../Foundation/README.md#本机开发功能)启用开发材料赠送，训练装备还需显式设置 `Inventory:DevelopmentEquipmentGrant=true`。正式奖励和已有库存不受此开关影响。

[每日任务邮件](../Mail/README.md#每日任务奖励)在领件事务内一次性写入三种材料及两个召唤钱包余额。`GET /api/inventory/growth` 的 `items` 可按 `friendship`、`gold`、`silverTransmitStones`、`skystones`、`bookmarks` 读取当前数量。旧邮件已冻结的声誉与 `buff/dailyGoldBoost` 附件继续按原规则入账，领取新邮件不会改变声誉或增益截止时间。

本模块负责已拥有英雄、装备、材料和养成操作。写入统一使用现有账号所有权、区服、库存版本、请求幂等及事务审计；服务端随机和资源结算不交客户端动画执行。

## 英雄升星

`POST /api/inventory/heroes/{instanceId}/growth` 的 `promote` 操作读取当前星级要求，优先扣同级精灵之花，缺少的每朵用低一档的 5 朵抵扣。两档之间允许混合，例如缺一朵最上级时，2 朵上级和 15 朵下级就够。只扣实际使用的花，不生成中间材料，金币仍按 `hero_growth_promotion_config` 收取。英雄需达到当前等级上限，飞翔的灵药沿用单独的 `ascend` 流程。

服务器在养成事务中使用共享 `BloomCost` 重新计算。旧端可省略 `materials` 或传空数组。非空明细需与本次实际消耗逐项一致，顺序不限。重复、空编号或非正数返回 `invalid_growth_materials`，目标花或报价变化返回 `growth_materials_changed`，花或金币不足返回 `growth_material_insufficient`。失败不扣款，成功请求重放不重复升星或扣款。

## 觉醒的灵药

同一养成接口的 `awaken` 操作在事务内读取英雄当前状态。使用六阶觉醒灵药时，英雄须为 60 级、6★、尚未满觉醒，且有完整的六阶觉醒配置。条件不符时返回 HTTP 409 和 `hero_cannot_awaken`，不扣灵药及金币。重试同一成功请求不会再次扣费。飞翔的灵药仍可在低等级时将英雄升为 6★，等级保持不变。

## 5★月光英雄自选箱

[迁移 086](../Foundation/Migrations/086MoonlightChoice.sql) 登记 `moonlight_hero_choice`，走背包的 `tool/choice` 流程。玩家从[注册邮件](../../../Config/Mail/README.md#新手月光自选)中领取后，每个自选箱可选择一位英雄。[迁移 087](../Foundation/Migrations/087MoonlightBox.sql) 仅更新背包显示名，原有库存与旧邮件领取后获得的物品共用同一数量。服务端的首期月光羁绊名单固定如下，独立于当前召唤排期和愿望单。

| 模板 | 英雄 |
| --- | --- |
| `c2007` | 执行官维德瑞 |
| `c2012` | 黑暗的科尔布思 |
| `c2047` | 武斗家肯恩 |
| `c1022` | 光之瑞儿 |
| `c2006` | 审判者绮世 |
| `c2050` | 幻影的泰妮布里雅 |

预览和兑换共用下方自选接口。服务端校验候选的开放范围、五星及光暗属性。成功兑换一次只消耗一箱并添加一个英雄实例，同时登记图鉴，不写入召唤历史和保底。客户端用成功回执展示结果，重复提交相同请求返回原回执。见[注册邮件至选择入库的回归](../../Tests/MoonlightChoiceTests.cs)。

## 萌新签到自选箱

第 7 天的 `rookie_hero_choice` 和第 14 天的 `rookie_artifact_choice` 在领取邮件后进入背包。物品定义见 [068 迁移](../Foundation/Migrations/068RookieCheckIn.sql)，须保留 `category=tool` 和 `action_id=choice`。候选使用 [普通誓约召唤](../Summon/README.md) 的完整五星愿望单候选集，英雄按开放时间及常驻资格过滤，排除光暗、限定、联动、专属获取及暂缓入池的英雄。神器须开启普通召唤。

[本期常驻范围](../../../Docs/Delivery/CovenantPool.md)中，普通五星自选和 `heroTicket5` 共用 44 名候选，独立于玩家勾选的 7 名愿望。`heroTicket45` 与 `sp_herobox_3` 均从 26 名四星和 44 名五星中按星级概率抽取。月光六选一仍按固定名单发放。

- `GET /api/inventory/choices/{itemId}` 返回 `itemId`、`kind`、库存 `quantity` 及 `templateIds`。空箱仍可预览候选。
- `POST /api/inventory/choices/{itemId}` 仅提交非空的 32 位十六进制 GUID `requestId` 和一个 `templateId`，固定消耗 1 箱并获得 1 个五星实例。响应为 `requestId`、`itemId`、`kind`、`templateId`、`stars`。通信中断时原样重试可恢复同一回执，改选须换请求 ID。领取后重新查询库存。
- 空箱、背包已满或重用请求 ID 更改选项时返回 409，非法候选返回 400。背包满时保留原箱，不进入召唤暂存。自选不扣书签，不写保底或抽卡收据。

接口从登录会话读取玩家身份。在玩家锁内，扣箱流水、图鉴登记、英雄或神器入库和 `inventory.choice.redeem` 审计同事务提交。审计主体为玩家，目标为 `inventory_request` 及请求 ID。重复请求和失败请求不会新增成功记录。回归用例见 [RookieChoiceTests](../../Tests/RookieChoiceTests.cs)。

## 整套换装

同一英雄的多个部位可以在一次 `POST /api/inventory/equipment/actions` 中提交。以下是替换武器和头盔的请求示例。

```json
{
  "requestId": "3f711d4b7a9643a5a5cb05e15f4e3e09",
  "action": "loadout",
  "heroInstanceId": "3d7bfdbb90fe44689d318b235587ead4",
  "expectedVersion": 12,
  "changes": [
    { "slot": "weapon", "instanceId": "24a3c435b6fa495b91c4c3898fd30734" },
    { "slot": "helmet", "instanceId": "fd418795e2fa4521a8f09d12ca1ec1de" }
  ]
}
```

- 只提交要穿戴的部位。顶层 `slot`、`instanceId` 省略或留空。数组需包含一到六个不同部位，装备实例不得重复。允许从同账号、同区服的其他英雄身上转移。未列出的部位保持不变，单件卸下沿用 `unequip`。
- 服务器在玩家锁内校验英雄和所有实例的归属与真实部位。任意一行失败均不换装。成功后返回完整背包快照，确有变动时只推进一次库存版本，并在同一事务内按目标英雄记录一条 `inventory.equipment.loadout` 审计。所有装备已经在位时不推进版本。
- 重试使用原请求号，调整行顺序或 GUID 字母大小写仍会返回首次成功快照。复用请求号但修改内容返回 409 `request_conflict`。库存版本过期返回 409 `equipment_version_conflict`，刷新并重新确认后使用新请求号。重复部位、重复装备、缺少实例或部位不匹配返回 400，越权引用英雄或装备返回 404。不需要新增数据库迁移。

## 全部解除

向 `POST /api/inventory/equipment/actions` 提交 `action=unequipAll`、`requestId`、`heroInstanceId` 和 `expectedVersion`。`instanceId`、`slot` 可省略或留空，`changes` 可省略或传空数组。上线时先更新服务端，再启用客户端入口，无需迁移数据库。

服务端校验英雄归属和库存版本，在同一事务中清除该英雄六个普通装备部位的穿戴关系。背包内的装备及其锁定状态、该英雄的神器和其他英雄的穿戴均保留。确有变化时只推进一次版本并记录一条 `inventory.equipment.unequip_all` 审计。重复请求返回首次快照，重新穿戴后重放旧请求不会再次卸下。

## 普通装备上锁

先执行[迁移 074](../Foundation/Migrations/074EquipmentLock.sql)。`inventory_equipment_lock` 只记录已上锁实例，旧装备默认未锁。`GET /api/inventory/equipment` 在每件装备上返回布尔字段 `locked`。

向 `POST /api/inventory/equipment/actions` 提交 `action=lock` 或 `action=unlock`、`requestId`、装备 `instanceId` 和 `expectedVersion`。服务端在库存事务内核对玩家、区服、实例和版本，只在锁定状态变化时增加版本并记录审计。上锁后仍可穿戴、卸下和强化。客户端超时后拉取最新库存核对状态。归属校验、重试和已穿戴装备的回归用例见 [EquipmentInventoryTests](../../Tests/EquipmentInventoryTests.cs)。

上锁与解锁可随请求发送 `X-Equipment-Lock-Delta: 1`。成功时返回 `lockAction`、`instanceId`、`requestId`、`baseVersion` 和 `version`，事务仅保存该回执，跳过全背包装备、重铸报价和材料查询。客户端只可在原版本与实例匹配时应用。状态未改变时版本保持不变。相同请求重试必须保留回执模式，切换模式复用请求号返回 `409 request_conflict`。未指定该请求头、其他动作以及旧服务端仍使用完整背包快照，不需新增迁移。

## 背包出售装备

背包每个实例随快照返回 saleGold、salePowder 和 salePowderKind。向 `POST /api/inventory/equipment/actions` 提交 action=sell、requestId、instanceId、slot 和 expectedVersion。金额仅取服务端报价。服务端先锁定库存所有者，核对版本、装备归属、部位、锁定状态和穿戴关系。删除装备、入账、审计和保存回执同事务完成。同请求重试只读取回执。过期报价需重新确认。

手动管理多选后，请把同一次确认的所有装备提交到同一接口。以下示例中的版本和实例号需取自当前背包快照。

```json
{
  "requestId": "1742ce8ea0be4e10ada80fdddbe7bdb1",
  "action": "sellBatch",
  "expectedVersion": 17,
  "changes": [
    { "instanceId": "8add9e061ab446c6ba032dec45aaeccf", "slot": "weapon" },
    { "instanceId": "a049d34063364e4e9776db01c2cc5fb0", "slot": "ring" }
  ]
}
```

- 批量请求的顶层 `instanceId`、`slot` 和 `heroInstanceId` 留空。每行必须有真实部位和实例号，允许同部位的不同装备。数量从 1 件到该玩家背包容量，装备操作请求体最多 256 KiB，可一次提交 2,000 条标准勾选记录。禁止重复实例和拆成多次单件出售。
- 预览按 `saleGold` 求和，按 `salePowderKind` 分组汇总 `salePowder`。确认时由服务端重新计算，统一验证总额是否可入账。锁定、穿戴、缺失、部位错误、报价无效、余额溢出或版本过期均整批回滚。
- 成功后返回完整 `EquipmentInventory` 快照，含新版 `version`、`used`、`items` 和 `materials` 余额。整批只推进一次版本，以请求号为主体记录一条 `inventory.equipment.sell_batch`。同请求重试可重排勾选顺序。更改勾选集合后需重新确认并生成新请求号。

金币取装备等级基础表与品质倍率的乘积并向下取整。武器、头盔、铠甲和鞋子返还 ma_est1e，项链与戒指返还 ma_est1j。[国服更新公告](https://news.zlongame.com/jx/e7Notice/20230912/17558.html)给出等级和累计强化经验两个因素，后续[粉末合并说明](https://www.taptap.cn/moment/795381805812286792)区分装备和饰品。未找到官方逐级粉末表。

当前项目在 OwnedEquipment.QuoteSale 估算粉末。基础值为 (239 + 6 × 装备等级) × 7 / 1000 取整，另加累计经验 × 391 / 82032 取整。依据是[85 级基础实测](https://www.reddit.com/r/EpicSeven/comments/1kesu4n)和[玩家报告的 +15 数量](https://www.reddit.com/r/EpicSeven/comments/1nnfff6)，后者按本项目 85 级传说装备的满强化经验换算。中间档及其他等级待逐项实测。以后取得权威表，应同步更新报价和用例。

## 普通装备强化

普通装备强化从 `Config/Equipment/EnhanceRules.json` 经 `Tools/Config/GeneratEquiEnhan3CEA.py` 生成目录。当前支持 30/44/58/70/75/78/85 五品质六部位，90 级仅核对曲线。生成文件不手改，原值与推算边界见 [强化专题](../../../Docs/Development/EquipmentEnhancement.md)。

竞技场第 1 赛季额外提供 [88 级传说速度套六个专属档案](../../../Config/Equipment/README.md#竞技场第-1-赛季专属强化)。入库时带上对应的 `EnhancementProfileId`，初始副属性的 `EnhancementCount` 为 0。背包和已穿戴装备共用强化入口，+15 累计需要 93,750 经验。副本工厂按生成的 `IsDungeonLevel` 排除专属档，GM 配方继续使用原等级范围。

- `GET /api/inventory/equipment/enhancement-rules` 返回权威主属性/累计经验曲线、材料和单次互斥成功档；客户端运行时读取，无本地强化配置快照。
- `EquipmentEnhancementEngine.Calculate` 按配置品质处理五个里程碑，维持合法词条池、不重复主/副属性。+15 超额返粉使用包含成功倍率的实得经验，按装备或饰品粉末经验取整；扣费仍以完整配方的 gross 余额校验为准。
- +3、+6、+9、+12、+15 新增或提升副属性时，将原始各档权重按数值区间调整。最低档乘 8，其余不高于区间中点的档位乘 10，高于中点的档位乘 11，按调整后的总权重抽取一次。单档取值、初始掉落分布、词条选择与成功倍率不变。例如 85 级传说装备的攻击力百分比增量为 4% 至 8%，五档概率依次为 16%、20%、20%、22%、22%。
- `DungeonEquipFactory.CanGenerate(level,grade,slot,setId)` 只接受现目录支持组合。`Make` 返回合法 +0 装备、初始副属性及完整 `EnhancementProfileId`。装备副本传入 `minimumInitialPercent=80`，其余调用默认保留完整分布。工厂使用调用方提供的随机函数。开场冻结生成结果，终局只使用冻结值。开战前与结算入库时均以 `RequireEquipmentRoom` 检查整批装备所需格数。
- `InventoryStore.InsertEquipment` 仍是同一入库边界，副本结算与现有背包写入共用调用方事务，并按本次INSERT顺序返回实际生成的实例GUID。副本直接将这些GUID与冻结装备一起写入同事务奖励收据，不再通过模板或来源序号事后猜身份；工厂不替代奖励审计、容量和幂等。
- 资源副本通关与扫荡的装备回执、背包的装备条目均保留 `templateId`、`setId`、`slot`、`grade` 和 `itemLevel`。展示端按实例 ID 对账，按明确注册的模板或套装、部位、品质和等级取图。GM 锻造会给同一部位的不同装备复用模板 ID，不能从模板名拆出套装和品质。注册专属卡图不会开放相应等级的掉落与强化。

工厂和 GM 锻造共用生成的 `AllowedSets()`。24 种套装均支持普通装备的 35 种等级与品质组合，强化只按等级、品质、部位和主属性匹配曲线，保留原套装和模板 ID。白绿新增时点、未公开的低档概率、初始数值复用强化分布及 75/78 炼金模板转用为明确项目推算；不宣称全 35 格原版规则逐一还原。未知组合早拒，不生成不可强化的装备。当前 GM 配方仍限定 70、85 级的稀有、英雄和传说品质。90 级仅兼容旧版 GM 的 +15 请求。

## 英雄标记和传送

先应用 [069 迁移](../Foundation/Migrations/069HeroActions.sql)。`GET /api/inventory/heroes` 按实例返回 `locked`、`favorite`、`representative`、各技能已强化级数之和 `skillPlus`、`canTransfer`、`transferGold`、`transferStones`、`transferFlower` 和 `transferFlowers`。技能满级后养成详情仍返回最后一级的 `materialId` 供面板绘制。价格表缺行时保留英雄显示并禁止传送该星级。

`POST /api/inventory/heroes/actions` 使用当前玩家的 Bearer 和请求体 `{requestId,kind,enabled,instanceIds}`。每次操作生成一个新的请求 ID，网络重试必须复用原请求。代表、收藏与锁只作用于选中的一只，同名英雄互不影响。

- `representative` 只接受 `enabled=true`，替换本区原代表，同步玩家资料头像和资料版本。转职切换形态时同步已设置的代表。
- `favorite` 和 `lock` 接受布尔目标值。取消收藏不会解锁，解锁不会取消收藏。
- `transfer` 使用 `enabled=false`，一次选择 1 至 12 个互异实例，至少保留一只可见英雄。上锁、收藏、代表、竞技场塔或副本队伍中、穿戴装备或神器的英雄均受保护。整批重新校验，有一个不符就全部拒绝。删除英雄、审计、传送明细与材料入账共用同一事务。响应为 `{requestId,rewards:[{itemId,quantity}]}`，重试按原账本回显，避免再次发奖。

传送会保留同区服的[获得历史](../Summon/README.md#获得记录与当前持有)。已有召唤钱包的账号同步登记图鉴，运行账号需有召唤钱包的读权限和图鉴的插入、更新权限。尚未开启召唤的账号不会因为传送而提前发放书签或创建钱包。

按当前星级配置 `hero_transfer_config`。金币为 `base_gold + (level - 1) × gold_per_level`，`stones` 为银光传承石数量，`flower_id` 和 `flowers` 控制精灵之花品种与数量。12 月 19 日第二段录屏约 114 至 116 秒可确认三星 5 级为 800 金币、1 银光传承石和 4 下级精灵之花。其余星级和等级的收益是项目暂定值。传承石以背包材料入账，未增加对应商店。

在隔离的 MySQL 8.4 测试库运行 `dotnet test Server/Tests --filter FullyQualifiedName~HeroActionsTests` 检查同名不同实例、跨账号、保护条件、并发重试、批量结算和满级技能材料。

## 切换英雄转职形态

通过 [Specialty.json](../../../Config/HeroRelease/Specialty.json) 的 `pairs` 配置普通形态与转职形态，`cost` 指定首次解锁所需天空石，当前为 120。同一实例解锁后免费往返。先执行[迁移 064](../Foundation/Migrations/064HeroSpecialty.sql)。`inventory_hero_specialty` 以英雄实例 ID 为主键，记录首次实付金额和时间。已经发放的转职形态可免费退回，退回时补记零费用解锁。其他同名实例仍各自解锁。

- `GET /api/inventory/heroes/{instanceId}/growth` 在两种形态均已开放时返回 `specialty`。其中 `specialized` 标记当前是否为转职形态，`targetHeroId` 给出另一形态，`unlocked` 标记本实例是否已解锁，`cost` 与 `skyStones` 分别给出本次价格和钱包余额。
- 向同一路径 `POST`，传 `action=specialty`、新的 `requestId`、当前 `expectedHeroId`、目标 `targetHeroId` 和报价 `expectedCost`（免费也须传 0）。重试使用原请求及原请求号。服务端在玩家锁内重读报价，原实例保留等级、经验、星级、觉醒和穿戴，技能强化按公开技能槽迁移。扣款、钱包流水、解锁、模板切换和审计同事务提交。
- `409 specialty_quote_changed` 表示报价过期或形态不符，重新读取该实例。`409 insufficient_currency` 表示余额不足。两种拒绝都不收费。
- 竞技场塔和副本所有已保存队伍通过实例 ID 读取新形态，原站位不变。同一队伍已有另一名目标形态时，只清空另一名英雄的站位，英雄仍在库存中。编队更新、技能继承与付款同事务提交，失败一并回滚。

### 玩家操作详情

英雄初始发放、升级、升星、觉醒、技能强化、刻印、转职、收藏、锁定、代表英雄与传送，以及自选箱和召唤券，沿用原操作键和幂等凭据。成功变更时记录实际英雄或神器模板。英雄养成记录等级、经验、星级、觉醒、技能槽强化、刻印和金币等实际变更。操作完成后删除或转职英雄不会改变已有快照。

装备变更记录已核验的部位、佩戴者或批量选择数量。强化记录强化等级、经验与金币消耗，重铸记录等级变化与费用。神器变更记录神器模板，佩戴或卸下记录对应英雄，强化记录等级、经验、突破与费用。批量传送或出售神器记录实际模板列表和数量。重试复用原回执，不重复写入结果。
