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
python -B Tools/Dungeons/BuildSeed.py --wave-upgrade --output .artifacts/DungeonBalance/DungeonWaves.sql
```

`Validate.py` 读取Catalog、Schema和Enemies；成功exit0，结构/关系/身份/敌阵非法exit1，输出Catalog SHA。默认允许合法门槛、XP、费用、奖励与概率编辑；`--verify-sources` 才核历史来源SHA和原始概率。`--catalog` 可检查同schema候选，其引用仍从所属仓库根解析。Schema只使用本地支持的词汇，扩词汇须同步读取器。

`Simulate.py` 默认summary，可选rank/budget/stages，执行前语义校验。`--format csv` 仅stages导出49行审阅表，不是另一配置入口；CLI非法exit2，配置非法exit1。`serverIntegrated` / `battleIntegrated=false` 说明这次离线模型没有执行联网、战斗或事务，**不表示现项目没有这些能力**。产品状态见[服务端模块](../../Server/Host/Dungeons/README.md)与交付证据。

账号模型每次选择最高已解锁经验难度，全胜并立即结算或按给定单场时长；不计任务、竞技场和购买体力。一天从建号算86400秒，240秒回复一点，到自然上限暂停；升级半上限返体逐级向上取整，溢出及日末余额结转。0秒为理论上界，60秒模型才计战斗占时和自然回复损失。检查点为该时刻结算后、下一场前。

强化预算以两件已有85传说、分别来自装备和饰品家族为基准，枚举满足+15的喂法，再在**同一360体力**内分配石本与金币本。金币包含在内，不计随机大成功，不把未喂材料或返粉重复算成已消耗。该基准不外推低档；低档已可强化，但原值/推算边界见[装备源](../../Config/Equipment/README.md)。

`BuildSeed.py` 校验 Catalog、schema2 Enemies 与其引用的独立 MonsterCatalog 后，向显式路径写确定性 `dungeon_config` INSERT，三个 UTF-8 JSON 以十六进制写入 ASCII SQL，并记录三份输入哈希。`--wave-upgrade` 输出新增 monsters 列和原子更新 catalog/enemies/monsters/revision 的升级候选；MySQL DDL 不能冒称可事务回滚。工具不连库、不应用迁移，输出只允许项目 .artifacts 或显式 D 盘路径。054/055已应用迁移不重写。`Squads.json` 为独立队伍单源，不混入目录种子。

`AuthorWaves.py` 是当前七类两波编排作者，读取实际 MonsterCatalog 定义并保留表中逐关的数值模板以及相同波次和站位的模板引用；只改 Catalog 的 enemyRef，深比较其余经济字段必须完全相同。`EnemyConfig.py` 逐行校验所有定义、原身份、波次、槽位及配置路径，未知内容不能回退为其他单位。改变编排策略时同时维护作者、消费者与实际波次验收。

回归覆盖49关完整性、整万概率、可调门槛与稳定ID、合法资源/家族、可选历史审计、路径边界、布尔冒充整数、全部敌阵定义与引用、半返体、有限战斗时长和低档持续可选。默认校验、来源审计与数据库/客户端验收分开；纯Python通过不能替代权威发奖、回放或Native验证。职责见[配置模块](../../Config/Dungeons/README.md)。

队伍源 `Squads.json` 现含 `squadCount/maxSquadCount/namePattern`：初始数量与可新增上限分离，最大值不得小于初始数量，均须落在 SQL 正 SMALLINT UNSIGNED 范围。`TestSquads.py --sync-seed` 只从该源正规生成新增 `057DungeonSquadEdit.sql`，不会改已经应用的055；默认只校验源、边界与确定性迁移。057添加按玩家保存的数量、自定义名及规则最大值，并保留旧队伍/选择。运行工具不连接数据库。

### 仅更新敌人强度

BuildSeed.py --balance-upgrade --output .artifacts/Dungeons/DungeonBalance.sql 输出相对 056 原始配置的限定更新，仅允许调整 stats、平衡说明和同等级同级别怪物的模板拆分。校验通过后仅对目标区服写 enemies，内容相同时不增加 revision。入口只生成文件，不连数据库，不能与 --wave-upgrade 一起用。
