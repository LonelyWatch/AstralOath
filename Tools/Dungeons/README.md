# 副本校验与仿真

## 装备熔晶增量

用 `python -B Tools/Dungeons/BuildSeed.py --reforge-upgrade --output .artifacts/DungeonValidation/107ReforgeChance.sql` 导出[装备熔晶迁移](../../Server/Host/Foundation/Migrations/107ReforgeChance.sql)。生成器对照 105 的作者目录，校验此次仅改变装备本两档奖励。导出历史迁移时恢复原始固定奖励与配置摘要。运行 `python -B Tools/Dungeons/Simulate.py --mode stages` 检查各档奖励和触发概率。

## 神器强化石与金币升级

运行 `python -B Tools/Dungeons/BuildSeed.py --artifact-upgrade --output .artifacts/105ArtifactGold.sql`，与[已登记迁移](../../Server/Host/Foundation/Migrations/105ArtifactGold.sql)逐字节比对。此脚本只导出 SQL。升级时锁定第一次生效的区服配置修订号，按原有金币数值翻倍，追加独立的神器强化石关卡与敌阵。验证命令包括 `TestCatalog.py`、`TestEnemies.py`、`TestArtifact.py`。历史迁移通过各自的原始目录投影复建，禁止用新目录覆盖旧迁移。

当前副本使用 100% 预算。运行 `python -B Tools/Dungeons/AuthorWaves.py` 生成敌阵，运行 `python -B Tools/Dungeons/BuildSeed.py --stat-upgrade --output .artifacts/096DungeonStats.sql` 复核 [096](../../Server/Host/Foundation/Migrations/096DungeonStats.sql)。从 092 提取原默认值，按模板 ID 和召唤物等级逐项比较。完整种子和迁移均恢复 056 召唤属性，保留共享目录和已冻结的旧战斗。历史 092、094 仍按当时 120% 预算生成。

从仓库根目录运行 `python Tools/Dungeons/BuildSeed.py --reward-upgrade --output .artifacts/094DungeonRewards.sql` 可复核 [094](../../Server/Host/Foundation/Migrations/094DungeonRewards.sql)。生成器按关卡 ID 对照旧默认奖励与当前目录的 13 项调整，旧版迁移仍使用当时的奖励。用 `python -m unittest discover -s Tools/Dungeons -p "Test*.py"` 验证新旧迁移、相邻档位收益及基础配置。

在 [BossWaves.json](../../Config/Dungeons/BossWaves.json) 修改首领、二波守卫或逐档强度后，先运行 `AuthorWaves.py`，再用 `BuildSeed.py --boss-upgrade` 重建 [092 迁移](../../Server/Host/Foundation/Migrations/092DungeonBoss.sql)候选。已应用的迁移不得改写。工具从 056、058、066、080 的历史配置恢复 091 前后未变的数值基线，每次都从同一份预算计算。历史导出校验本期敌阵来源后按当期怪物和波次投影，避免把新首领写进旧脚本。

使用 `--xp-upgrade` 生成 [091 迁移](../../Server/Host/Foundation/Migrations/091DungeonXp.sql)。工具按关卡 ID 读取 056 和 080 的原始经验，将当前目录的经验暂时还原后核对 080 的目录摘要，拒绝夹带费用、奖励等改动。生成的 SQL 只更新仍匹配旧值的关卡。导出早期迁移沿用当期经验，完整种子直接使用当前目录。

`--starter-upgrade` 按 `_starter` 和 `tier_0_` 标识分离出新增目录与阵容，校验原有数据并生成 080 迁移。导出历史 066、067 时，工具仅投影当期的 49 个正式关卡，同时还原竞技场 88 级扩表前的两个装备来源摘要。当前配置使用扩表后的来源摘要做审计。常规校验要求每类都有独立的账号 1 级入门关。

`Simulate.py --mode stages` 的单场奖励区分装备副本（2–3 件，至少一件速度套）与饰品副本（1 件）。每件使用关卡引用的等级与品质表。初始词条和保底的实际验证由服务端 `DungeonLootTests` 与 `DungeonHttpTests` 覆盖。

Python3.12标准库工具。路径从所属仓库根或明确资源根解析，不依赖当前目录。运行前初始化 `Tools/ProjectEnvironment.ps1`；不下载依赖、不启动Unity/SDK/服务、不读取密钥或写数据库。

```powershell
python -B Tools/Dungeons/AuthorWaves.py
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
python -B Tools/Dungeons/BuildSeed.py --level-upgrade --output .artifacts/DungeonBalance/DungeonLevels.sql
python -B Tools/Dungeons/BuildSeed.py --set-upgrade --output .artifacts/DungeonBalance/DungeonSets.sql
python -B Tools/Dungeons/BuildSeed.py --starter-upgrade --output .artifacts/DungeonBalance/080DungeonStarter.sql
python -B Tools/Dungeons/BuildSeed.py --xp-upgrade --output .artifacts/DungeonBalance/091DungeonXp.sql
python -B Tools/Dungeons/BuildSeed.py --boss-upgrade --output .artifacts/DungeonBalance/092DungeonBoss.sql
```

`Validate.py` 读取Catalog、Schema和Enemies；成功exit0，结构/关系/身份/敌阵非法exit1，输出Catalog SHA。默认允许合法门槛、XP、费用、奖励与概率编辑；`--verify-sources` 才核历史来源SHA和原始概率。`--catalog` 可检查同schema候选，其引用仍从所属仓库根解析。Schema只使用本地支持的词汇，扩词汇须同步读取器。

`Simulate.py` 默认summary，可选rank/budget/stages，执行前语义校验。`--format csv` 仅在 stages 模式导出 64 行审阅表，不是另一配置入口；CLI非法exit2，配置非法exit1。`serverIntegrated` / `battleIntegrated=false` 说明这次离线模型没有执行联网、战斗或事务，**不表示现项目没有这些能力**。产品状态见[服务端模块](../../Server/Host/Dungeons/README.md)与交付证据。

账号模型每次选择最高已解锁经验难度，全胜并立即结算或按给定单场时长；不计任务、竞技场和购买体力。一天从建号算86400秒，240秒回复一点，到自然上限暂停；升级半上限返体逐级向上取整，溢出及日末余额结转。0秒为理论上界，60秒模型才计战斗占时和自然回复损失。检查点为该时刻结算后、下一场前。

强化预算以两件已有85传说、分别来自装备和饰品家族为基准，枚举满足+15的喂法，再在**同一360体力**内分配石本与金币本。金币包含在内，不计随机大成功，不把未喂材料或返粉重复算成已消耗。该基准不外推低档；低档已可强化，但原值/推算边界见[装备源](../../Config/Equipment/README.md)。

`BuildSeed.py` 校验 Catalog、schema2 Enemies 与其引用的独立 MonsterCatalog 后，向显式路径写确定性 `dungeon_config` INSERT，三个 UTF-8 JSON 以十六进制写入 ASCII SQL，并记录三份输入哈希。`--wave-upgrade` 输出新增 monsters 列和原子更新 catalog/enemies/monsters/revision 的升级候选；MySQL DDL 不能冒称可事务回滚。工具不连库、不应用迁移，输出只允许项目 .artifacts 或显式 D 盘路径。054/055已应用迁移不重写。`Squads.json` 为独立队伍单源，不混入目录种子。

`AuthorWaves.py` 按关卡开放等级生成两波或三波，40 级及以上加入第二波守卫，末波固定一名已登记的精灵首领。各档预算生成后按 `statPercent` 统一缩放八项属性，按模板处理一次。修改倍率时同时核对怪物目录的独立召唤物属性。脚本只输出敌阵和本地校验收据，不写关卡经济字段。`EnemyConfig.py` 逐行校验所有定义、原身份、波次、槽位及配置路径，未知内容不能回退为其他单位。改变编排策略时同时维护作者、消费者与实际波次验收。

`TestEnemies.py` 用 100% 配置重建上调前的 100 个模板并核对原始摘要，再逐项检查恢复后的属性、召唤配置和历史迁移。测试不读取本地快照。两项旧养成标定保留原断言及默认运行行为，可通过 `Category=DungeonBalance` 单独筛选。

回归覆盖 64 关完整性、整万概率、可调门槛与稳定ID、合法资源/家族、可选历史审计、路径边界、布尔冒充整数、全部敌阵定义与引用、半返体、有限战斗时长和低档持续可选。默认校验、来源审计与数据库/客户端验收分开；纯Python通过不能替代权威发奖、回放或Native验证。职责见[配置模块](../../Config/Dungeons/README.md)。

队伍源 `Squads.json` 现含 `squadCount/maxSquadCount/namePattern`：初始数量与可新增上限分离，最大值不得小于初始数量，均须落在 SQL 正 SMALLINT UNSIGNED 范围。`TestSquads.py --sync-seed` 只从该源正规生成新增 `057DungeonSquadEdit.sql`，不会改已经应用的055；默认只校验源、边界与确定性迁移。057添加按玩家保存的数量、自定义名及规则最大值，并保留旧队伍/选择。运行工具不连接数据库。

### 仅更新敌人强度

`BuildSeed.py --balance-upgrade --output .artifacts/Dungeons/DungeonBalance.sql` 在新等级表上仅允许调整 `stats` 和平衡说明。历史 056 到 058 的导出仍支持同等级、同级别模板拆分。此命令会生成替换目标区服敌阵配置的 SQL，应用前需核对线上配表差异。

`--level-upgrade` 用于生成 066 迁移。导出前比对 058 敌阵与 056 经济和怪物目录，仅接受 98 个模板按难度和波次调整等级。SQL 对 `undying-memory` 使用 `JSON_SET` 保留现网的其他字段，等级相同时不重复增加 `revision`。模板数量、ID 或顺序不匹配时跳过该行，应用前需核对模板是否仍与 058 对应。三种升级参数互斥，工具只生成文件，不连接数据库。

`--set-upgrade` 生成 067 的两组套装池增量。导出前核对 056、058 和 066 的已安装内容，只允许套装权重和作者来源引用变化。来源摘要统一按 LF 计算。SQL 仅改两类旧套装池和目录版本，保留区服的关卡参数。重新导出 066 时，目录摘要会反映新作者源，模板等级 SQL 不变。
