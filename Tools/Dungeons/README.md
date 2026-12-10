# 副本校验与仿真

Python3.12标准库工具。路径从所属仓库根或明确资源根解析，不依赖当前目录。运行前初始化 `Tools/ProjectEnvironment.ps1`；不下载依赖、不启动Unity/SDK/服务、不读取密钥或写数据库。

```powershell
python -B Tools/Dungeons/TestCatalog.py
python -B Tools/Dungeons/TestEnemies.py
python -B Tools/Dungeons/TestSquads.py
python -B Tools/Dungeons/Validate.py
python -B Tools/Dungeons/Validate.py --verify-sources
python -B Tools/Dungeons/Simulate.py --mode rank --days 4 --battle-seconds 60
python -B Tools/Dungeons/Simulate.py --mode budget
python -B Tools/Dungeons/Simulate.py --mode stages --format csv
python -B Tools/Dungeons/BuildSeed.py --output .artifacts/DungeonBalance/DungeonSeed.sql
```

`Validate.py` 读取Catalog、Schema和Enemies；成功exit0，结构/关系/身份/敌阵非法exit1，输出Catalog SHA。默认允许合法门槛、XP、费用、奖励与概率编辑；`--verify-sources` 才核历史来源SHA和原始概率。`--catalog` 可检查同schema候选，其引用仍从所属仓库根解析。Schema只使用本地支持的词汇，扩词汇须同步读取器。

`Simulate.py` 默认summary，可选rank/budget/stages，执行前语义校验。`--format csv` 仅stages导出49行审阅表，不是另一配置入口；CLI非法exit2，配置非法exit1。`serverIntegrated` / `battleIntegrated=false` 说明这次离线模型没有执行联网、战斗或事务，**不表示现项目没有这些能力**。产品状态见[服务端模块](../../Server/Host/Dungeons/README.md)与交付证据。

账号模型每次选择最高已解锁经验难度，全胜并立即结算或按给定单场时长；不计任务、竞技场和购买体力。一天从建号算86400秒，240秒回复一点，到自然上限暂停；升级半上限返体逐级向上取整，溢出及日末余额结转。0秒为理论上界，60秒模型才计战斗占时和自然回复损失。检查点为该时刻结算后、下一场前。

强化预算以两件已有85传说、分别来自装备和饰品家族为基准，枚举满足+15的喂法，再在**同一360体力**内分配石本与金币本。金币包含在内，不计随机大成功，不把未喂材料或返粉重复算成已消耗。该基准不外推低档；低档已可强化，但原值/推算边界见[装备源](../../Config/Equipment/README.md)。

`BuildSeed.py` 校验Catalog/Enemies后，向显式输出路径写确定性 `dungeon_config` INSERT，UTF-8 JSON以十六进制写入ASCII SQL。初始realm/revision以输出为准；它不连库、不应用迁移，也不是覆盖运营配置的UPDATE。输出只允许项目.artifacts或显式D盘路径。054/055已应用迁移不重写，后续配置更新须同事务保持catalog/enemies/revision一致。`Squads.json` 为独立队伍单源，不混入目录种子。

回归覆盖49关完整性、整万概率、可调门槛与稳定ID、合法资源/家族、可选历史审计、路径边界、布尔冒充整数、全部敌阵定义与引用、半返体、有限战斗时长和低档持续可选。默认校验、来源审计与数据库/客户端验收分开；纯Python通过不能替代权威发奖、回放或Native验证。职责见[配置模块](../../Config/Dungeons/README.md)。
