# 副本配置

`Catalog.json` 是副本产出的唯一作者入口，`schema=1`。`Enemies.json` 独立维护敌方定义、数值模板和阵容；`Squads.json` 是队伍数量与名称模板的单源。`Schema.json` 与 `Tools/Dungeons/Validate.py` 负责结构、跨字段关系、合法资源和敌阵引用校验。

七类各七档难度，共49关。`typeId` 表示类别，`difficulty` 表示类内难度，`unlockRank` 是可调账号等级门槛；当日解锁，低难度持续可选。`id` 为独立稳定ASCII身份，不从门槛动态生成：初始 `equipment_20` 改成18级解锁也不重命名。

- `stages`：账号门槛、体力、账号经验、固定奖励、装备概率表和敌阵引用。同类难度完整1..7，门槛递增；初始1/10/20/30/40/50/60和8体力均可调。
- `types.equipmentSelection`：装备四部位、饰品两部位各自权重池，另有speed/critical套装池。各池合计10000、独立随机，不要求玩家选择部位或套装。扩套装池须先扩实际消费者。
- `equipmentDropTables`：等级×品质联合概率，每表合计10000，每场一件。当前数值保持原规格；合法运营改值不受历史概率摘要锁死。
- `rewardIdentities`：金币gold、企鹅ma_m8011/8021/8031、花ma_elemental_1/2/3、两族强化石ma_est2/4/6e/j。石的经验为1500/4500/13500，e适用武器/头盔/护甲/鞋，j适用项链/戒指；不猜图地址。
- `references`：从仓库根解析既有账号与库存来源，拒绝绝对、非ASCII和越界路径。`provenance.sourcePins` 与原始概率摘要只用于 `--verify-sources` 额外历史审计；默认运行语义不以旧SHA锁死调参。有意更新来源后须复核审计依据。
- `accountModel`：离线仿真的半上限返体、自然恢复与结转模型，不是修改账号运行规则的接口。

服务端已接独立MySQL目录的逐请求读取、权威HTTP、Start冻结/扣体幂等、终局同事务发奖和云回放；五队持久化与规则独立于关卡目录，见[服务端说明](../../Server/Host/Dungeons/README.md)。`enemyRef` 必须解析到有效阵容才可开战，不能用空引用冒充玩法。已开场使用冻结值，不因新目录误配而无法继续。

普通装备现支持30/44/58/70/75/78/85五品质；白绿时点、未公开低档随机及75/78普通模板借用仍明确区分原值与推算，见[装备配置](../Equipment/README.md)。敌方当前为既有Slime单波替代素材与表驱动数值，不是原Boss/两波还原。完整UI Native、音效和发行包验收独立记录。觉醒药剂不掉落；不含符文、催化剂、魔罗或活动加成。

从仓库根初始化 `Tools/ProjectEnvironment.ps1` 后，用已配置的Python3.12执行：

```powershell
python -B Tools/Dungeons/Validate.py
python -B Tools/Dungeons/Validate.py --verify-sources
python -B Tools/Dungeons/Simulate.py --mode stages --format csv
```

[BuildSeed工具](../../Tools/Dungeons/README.md)只输出显式指定的SQL INSERT，不连库、不部署。已应用054/055迁移不原地修改，后续变化使用新迁移或受控配置事务。数值与来源边界见[计划](../../Docs/Plans/DungeonEconomy.md)，不要维护第二份运行时数值源。
