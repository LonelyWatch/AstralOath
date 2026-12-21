# 商店服务

`CommerceCatalog` 加载[商店配表](../../../Config/Shop/README.md)并生成报价版本。竞技场专用接口 `GET /api/shop/arena` 和通用接口 `GET /api/shop/catalog?category=arena` 返回同一组商品。前六项为常规商品，后六项为逐风赛季第 1 期装备。每个部位单独报价、单独限购。客户端可按商品 ID 前缀 `s1_speed_` 分组。

## 读取与兑换

- `price` 是实际单价，`listPrice` 是展示原价。当前只售逐风赛季第 1 期装备，两项价格均为 1800 征服点。只有往季装备可打折。常规商品和缺少 `listPrice` 的历史回执，其原价字段按 0 处理。商品名称、图标和说明来自 `name`、`icon` 和 `description`。
- 两个查询入口的 `offers[].equipment` 和新订单回执的 `page.offers[].equipment` 使用背包装备的字段格式。装备预览取自发放用的 +0 配置，包含主属性、四条副属性和强化次数。每条副属性的 `enhancementCountKnown` 为 `true`，`enhancementCount` 为 0。客户端可直接用 [EquipmentScoreCalculator](../../../Shared/ComAstraloathShared/Runtime/Battle/EquipmentScoreCalculator.cs) 计算评分。
- 预览的 `instanceId` 为空字符串，无法用于穿戴或强化。购买后即使已强化实物，商店仍预览初始属性。普通商品和未保存预览的旧订单回执返回 `equipment: null`。
- `remaining` 记录剩余限购次数。装备的 `owned` 来自本玩家本区服的装备实例数，包含已穿戴装备。`maxQuantity` 同时考虑余额、库存空间和限购。即使装备已被消耗，限购也不会恢复。
- `POST /api/shop/exchanges` 只使用 `requestId`、`offerId`、`quantity` 和 `revision`。客户端无法指定价格、币种、模板或属性。使用 `period=once` 的装备每件限购一次，账本的 `period_key` 为 `all`。
- 成功响应的 `rewards` 包含装备模板 ID 和数量，`page` 为交易后商店快照。使用 `GET /api/inventory/equipment` 刷新实例与背包版本。兑换后可直接穿戴和强化。

## 一致性与兼容

[交易实现](../Inventory/InventoryStore.Shop.cs) 持有玩家库存锁。扣除征服点、通过 `GrantRewards` 写入固定装备、递增装备版本、保存订单和写入审计共用同一事务。背包不足时返回 `409 equipment_inventory_full` 并回滚全部变动，腾出空间后可重试原请求。余额不足和超过限购分别返回 `409 insufficient_currency` 和 `409 shop_limit`。

已提交订单按玩家、区服和请求 ID 查询 `commerce_exchange`，请求指纹一致时先回放原回执，指纹冲突返回 `409 request_conflict`。更早的 `shop_exchange` 只记录订单，缺少可回放的回执，重用这类竞技场订单号同样返回冲突。新请求使用已失效报价返回 `409 quote_changed`，旧目录商品 ID 返回 `400 invalid_shop_offer`。

改价后已提交订单保留原成交价和限购记录，重试不会补扣差额。未成交的旧报价必须刷新后重新确认，服务端不会按新价格自动成交。

## 回归

[ShopRulesTests](../../Tests/ShopRulesTests.cs) 检查目录和周期。[ShopExchangeTests](../../Tests/ShopExchangeTests.cs) 覆盖常规兑换。[ShopSeasonTests](../../Tests/ShopSeasonTests.cs) 在独立 MySQL 上经 HTTP 核对六件装备的预览和实际属性、战斧强化、并发请求、限购、余额、满包回滚及两代历史订单。
