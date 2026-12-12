# 服务端背包与养成

本模块负责已拥有英雄、装备、材料和养成操作。写入统一使用现有账号所有权、区服、库存版本、请求幂等及事务审计；服务端随机和资源结算不交客户端动画执行。

普通装备强化从 `Config/Equipment/EnhanceRules.json` 经 `Tools/Config/GeneratEquiEnhan3CEA.py` 生成目录。当前支持 30/44/58/70/75/78/85 五品质六部位，90 级仅核对曲线。生成文件不手改，原值与推算边界见 [强化专题](../../../Docs/Development/EquipmentEnhancement.md)。

- `GET /api/inventory/equipment/enhancement-rules` 返回权威主属性/累计经验曲线、材料和单次互斥成功档；客户端运行时读取，无本地强化配置快照。
- `EquipmentEnhancementEngine.Calculate` 按配置品质处理五个里程碑，维持合法词条池、不重复主/副属性。+15 超额返粉使用包含成功倍率的实得经验，按装备或饰品粉末经验取整；扣费仍以完整配方的 gross 余额校验为准。
- `DungeonEquipFactory.CanGenerate(level,grade,slot,setId)` 只接受现目录支持组合；`Make(level,grade,slot,setId,random)` 返回合法 +0、初始副属性及完整 `EnhancementProfileId`。随机函数必须由调用方持有冻结种子；工厂不读数据库、不拥有 RNG、不写奖励。开场冻结生成结果，终局只使用冻结值，不临时重抽。
- `InventoryStore.InsertEquipment` 仍是同一入库边界，副本结算与现有背包写入共用调用方事务，并按本次INSERT顺序返回实际生成的实例GUID。副本直接将这些GUID与冻结装备一起写入同事务奖励收据，不再通过模板或来源序号事后猜身份；工厂不替代奖励审计、容量和幂等。

现工厂套装池仅 `speed/critical`。白绿新增时点、未公开的低档概率、初始数值复用强化分布及 75/78 炼金模板转用为明确项目推算；不宣称全 35 格原版规则逐一还原。未知组合早拒，不生成不可强化的装备。GM 配方接口保留其独立支持范围，不因副本扩档自动暴露新增 GM 能力。
