# 竞技场商店配表

`Wallet.json` 定义页头快捷兑换，`Normal.json` 定义一般商品，`Skystones.json` 定义现金天空石目录。共享商品 ID 和每日次数按服务端配表核定。现金档展示价格和加赠，交易服务拒绝 `payment=cash`。文案从 `Labels.json` 经 `Tools/Shop/ImportCommerce.py` 更新到运行配置。

## 2026-12-05 样式与数据的最终核对

三个行动力商品继续引用同一权威material=energy，显示角色用原商品大图，货币栏/钱包小图有独立映射。Labels.json是本轮通用数量和购买文案入口，ImportCommerce只更新所属稳定key并保留其它行。现金基础档与额外奖励的次数分别显示，payment=cash继续拒绝权威兑换；无支付或收据验证服务。[实际页面和事务核验](../../Docs/Delivery/CommerceSpectate.md)


[Arena.json](Arena.json) 按展示顺序配置十二项征服点数商品。前六项保留魔罗戈拉、行动力及四种强化石。每日和每周限额按东八区零点和周一零点重置。

## 逐风赛季（第 1 期）

后六项各为一件 88 级传说速度套装备。当季装备按原价出售，`listPrice` 和 `price` 均为 1800 征服点，六件共 10800 点。折扣仅适用于往季装备，当前只售第 1 期。各部位独立限购一次，`period=once`、`limit=1`、`quantity=1`。客户端将六项分组，兑换时使用所选部位的商品 ID。原有 `season0` 至 `season10` 展示目录已移除。

| 商品 ID | 装备模板 | 名称 | 部位 | 初始主属性 |
| --- | --- | --- | --- | --- |
| `s1_speed_w` | `eah31w` | 荣耀斗士战斧 | 武器 | 攻击力 +103 |
| `s1_speed_h` | `eah31h` | 荣耀斗士头盔 | 头盔 | 生命值 +553 |
| `s1_speed_a` | `eah31a` | 荣耀斗士胸甲 | 铠甲 | 防御力 +62 |
| `s1_speed_n` | `eah31n` | 荣耀斗士颈甲 | 项链 | 暴击伤害 +14% |
| `s1_speed_r` | `eah31r` | 荣耀斗士拳套 | 戒指 | 攻击力 +13% |
| `s1_speed_b` | `eah31b` | 荣耀斗士战靴 | 鞋子 | 速度 +9 |

`material` 和 `equipment.templateId` 必须一致。`equipment` 固定写入 +0 的主属性、四条副属性及对应的[强化档案](../Equipment/README.md#竞技场第-1-赛季专属强化)。副属性按原始 `val_init` 及来源顺序写入，百分比以基点表示，强化次数均为 0。名称和图标来自同一装备的简中名称及 `arena026` 图标。`description` 保留纯文案摘要。通用装备弹板读取结构化 `equipment`，评分由共享战斗库计算。修改数值时同步摘要，测试会逐条对照预览与实际入库结果。

本次核对来源为本地只读的 `equip_item`、`equip_stat` 与 `item_equip_stat_revision`。其中 `equip_item` 本地导出 SHA-256 为 `892e8732907966708ae03abd8027c81d3bcb2cadc3cadbf1c6ab4e961afa0380`，`equip_stat` 为 `e645bbae22bc1b963ca160d07544abe155a307e51973aac6d70bab8328da5a03`。服务运行仅依赖仓库配表及强化档案。

[服务端商店说明](../../Server/Host/Shop/README.md) 列出接口和订单处理规则。[商店回归](../../Server/Tests/ShopSeasonTests.cs) 核查六件实物、限购、并发、旧订单、满包与强化。
