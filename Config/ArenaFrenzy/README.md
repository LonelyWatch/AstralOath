# 模拟战战斗狂热

`Catalog.json` 是本项目当前模拟战阶段规则的唯一编辑入口，作为 `AstralOath.FrenzyCatalog` 嵌入 Host。它显式选择 `pack15.r4262.ss14.project-v1`，不按日期或赛季名字自动选择原作规则。普通竞技场、持有试战及其它未显式传入 profile 的共享战斗保持关闭。

阶段来源是只读原包 `pack-15-r4262` 的 `pvp_rta_penalty.db`，SHA-256 `c2067b2c1a84cf80de6b662a310dbf9698fe9b151d46c1bf4f67ab2a599aa97f`，组 `rta_penalty_ss14` 的33–39行。七个累计门槛为9、18、26、34、40、46、52，前两阶段五项修正均0。文件中数值使用万分比：正的攻击/效果命中增量及正的生命/治疗/护盾降低量。原 `pvp_rta_season` 表的 `ss18` 至 `ss21f` 指向这一组，`cs_storage` 的阶段类型为 hidden/field，并明确忽略效果抗性。旧组的回合0属性减伤、职业速度、烧伤/出血等赛季条目没有并入阶段。独立开战规则属于其它系统。本轮没有后台更新原包。

累计次数和数学顺序使用明确的项目策略标识：`completed-actor-opportunity-v1` 与 `final-panel-frenzy-v1`。额外、控制跳过、回合开始死亡各算一次；反击、夹攻及附加攻击不增加次数。攻击在既有修正后乘阶段倍率，效果命中直接相加；生命从已包含装备、觉醒与神器的最终永久面板先按比例向下取整再扣绝对伤口，最低1。阶段升级只夹取当前生命；治疗/新盾请求按降低量向下取整，旧盾不追溯缩减。原表能证明数值和作用类型，不能证明这些计数、运算顺序与取整细则，不能将项目策略称为原作完全还原。

`FrenzyCatalog` 校验 schema、策略标识、阶段连续性与门槛递增，复制为不可变规则，并以 JSON 紧凑 token 序列计算 SHA-256。回放序列化改变缩进时仍能重建同一身份；任何数值改变都会改变规则内容身份。模拟战内容哈希同时包含英雄目录和 profile 哈希，建局后的内存规则不随调用者数组变化。记录的 `configuration.frenzy` 冻结完整 profile；恢复时内容身份不符则沿现有房间规则拒绝/取消，不能静默套用新阶段。修改后重建服务端，规则版本变动由协调者统一处理；本轮已在第四批规则22基础上推进为规则23，尚未部署。

2026-12-04 新61项纯 .NET 合同与原回合、技能、计时及记录回归合计138/138、0跳过。配置、属性、时钟及元数据均有实际先失败证据，JSON缩进导致身份不一致的失败另有回归。Root 后续已实际运行隔离 MySQL：`HashGreen/FrenzySpectate.trx` 合计6/6，包括 `FrenzySqlTests` 的冻结 profile、双方操作等待、服务重启及回放分页，与五项观战权限/服务端推进合同；这不是完整角色实战。`WireGreen/FrenzyWireGreen.trx` 另6/6覆盖快照和最大生命的 hydration、非法阶段关系拒绝。模拟战组合内容哈希与客户端纯英雄目录哈希分开校验，不能拿组合 SHA 与纯目录 SHA 直接比较。客户端界面、实际视频效果、Player与打包分开验收。原表、录像和准确日志在 `.artifacts/FrenzyReview/`，上述 Root 实际测试在 `.artifacts/CommerceSpectate/`。


## 2026-12-05 模拟战狂热规则23

实际命令与原始TRX：`.artifacts/FrenzyReview/MinimalCommit/RunServer.ps1`、`Results/PureRule23.trx`；固定HEAD输入、候选SHA及依赖边界见同目录`Paths.json`、`ServerTreeManifest.json`。仅隔离MySQL验收，不触玩家库，未打包或部署。 独立最小树实际1456/1456、零跳过。上述138/138和规则21结果保留为历史，不能代替本次规则23验收。
