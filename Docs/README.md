# 项目文档

## 项目使用与协作

- [免责声明与素材使用说明](../Notice.md)：项目身份、代码及第三方资源的权利边界、使用与分发注意事项。
- [参与协作](../Contributing.md)：问题反馈、功能与合作申请、贡献流程及使用许可申请。

## 首次运行

- [R88 竞技场 200 关与强更验收](Delivery/Tower200.md)涵盖段位、模拟对照、升级与本地入口。

- [双端上线检查](Delivery/ShipPrep.md)涵盖签名、服务器、管理页、容量与回退。
- [根 README](../README.md)：获取资源、初始化工具、启动服务端和运行 Unity。
- [服务端开发与运维](Development/Server.md)：数据库、监听、HTTPS、备份与 Windows 服务。
- [角色实验室](Development/CharacterLab.md)：离线角色预览与专用构建。
- [本机资料与缓存](Development/LocalStorage.md)：项目缓存位置和已有迁移说明。

## 架构与开发规范

- [客户端](Architecture/Client.md)、[服务端](Architecture/Server.md)、[配置与内容](Architecture/Content.md)。
- [架构决策](Architecture/Adr)：HybridCLR、UI、战斗、回放和生命周期等选型。
- [项目约定](../AGENTS.md)、[通用规范](Development/ProjectStandards.md)。
- [UI View/Binder](Development/UiBinder.md)：预制命名、绑定与界面业务分层。
- [开发工具与 MCP](Development/AiWorkflow.md)、[任务记录模板](Development/TaskTemplate.md)。
- [排障与交付流程](Development/ExecutionFlow.md)：最小复现、针对性验证、证据复用和发行范围。

## 功能模块

- [服务端接口](../Server/README.md)：账号、背包、养成、召唤、竞技场、邮件与公共频道。
- [主页](../Assets/Game/Modules/Home/README.md)、[竞技场](../Assets/Game/Modules/Arena/README.md)、[战斗场景](../Assets/Game/Modules/BattleScene/README.md)。
- [资源副本界面](../Assets/Game/Modules/Dungeons/README.md)、[权威副本接口](../Server/Host/Dungeons/README.md)、[产出数值与仿真](Plans/DungeonEconomy.md)。
- [配置源与生成](../Config/README.md)、[英雄开放与缺失列表](../Config/HeroRelease/README.md)。
- [英雄养成初值](../Tools/HeroGrowth/README.md)、[战斗属性与等级](Development/BattleGrowth.md)、[战斗力](Development/CombatPower.md)。
- [装备系统](Plans/EquipmentSystem.md)、[装备强化](Development/EquipmentEnhancement.md)、[装备界面参考](Development/EquipmentUiReference.md)。
- [邮件](../Server/Host/Mail/README.md)、[资料与公共频道](../Server/Host/Social/README.md)、[普通竞技场](../Server/Host/ArenaTower/README.md)。
- [角色资源导入](Development/CharacterAssetImport.md)、[角色表现模块](../Assets/Game/Modules/CharacterPresentation/README.md)、[实验室模块](../Assets/Game/Modules/CharacterLab/README.md)。
- [战斗配表](Development/BattleCharacterData.md)、[演出编辑器](Development/BattSkiTimeliEdi41F1.md)、[回放契约](Architecture/Adr/BattleReplay.md)。

## 检查、构建与运维

- [热更与强更](Development/HotUpdate.md)：母包、签名内容、平台构建和发布步骤。
- [服务端开发与运维](Development/Server.md)：独立测试库、部署、备份和恢复。
- [依赖锁](../Tools/dependencies.lock.json)与 [Unity 包清单](../Packages/manifest.json)：工具和包版本的编辑入口。
- [操作留痕](Development/OperationAudit.md)：审计范围和数据约束。

## 现状与历史

- [当前状态](ProjectStatus.md)：当前源码、分发版本、未完成项与已知限制。
- [变更日志](Development/ChangeLog.md)：模块变更与相关文档索引。
- [交付记录](Delivery)：特定版本的原片对照、执行结果和产物证据。
- [神器强化石、金币补偿、竞技场与护盾转换](Delivery/ArtifactTrial.md)汇总战斗规则 47 的本机验收和补偿操作边界。
- [计划](Plans)：设计及实施计划；完成情况以对应状态和交付记录为准。

模块 README 说明职责和使用入口；开发规范与 ADR 记录现行约定。历史验收只证明其记录的版本和范围，不替代当前版本验证。
