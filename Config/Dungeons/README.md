# 副本配置

装备和饰品副本难度 6、7 的固定奖励分别包含 4、8 颗星辉熔晶（`reforge_crystal`）。按通关次数结算，手打与扫荡共用同一份配置。

装备强化石、饰品强化石、企鹅、精灵之花的入门、难度 1、难度 2 每场分别给 1、2、3 个基础材料，均耗 8 体力。两种强化石和企鹅难度 3 给 1 个基础材料和 1 个中阶材料，两种强化石难度 4 给 2 个基础材料和 1 个中阶材料。金币入门和难度 1 仍为 3,000 和 5,000。装备、饰品沿用原等级和品质区分，账号经验不变。

`Catalog.json` 是副本产出的唯一作者入口，`schema=1`。在 [BossWaves.json](BossWaves.json) 编辑末波首领、第二批守卫和逐档强度，再运行 [AuthorWaves.py](../../Tools/Dungeons/AuthorWaves.py) 生成 `Enemies.json`。`Squads.json` 管理队伍数量与名称模板。`Schema.json` 与 `Tools/Dungeons/Validate.py` 负责结构、跨字段关系、合法资源和敌阵引用校验。

七类各有入门和七档正式难度，共 56 关。`typeId` 表示类别，`difficulty` 表示类内难度，`unlockRank` 是可调账号等级门槛；当日解锁，低难度持续可选。`id` 为独立稳定ASCII身份，不从门槛动态生成：初始 `equipment_20` 改成18级解锁也不重命名。

- 账号 1 级即可进入各类的「入门」。关卡 ID 为 `<typeId>_starter`，排序值为 0。每次消耗 8 体力，通关获得 450 账号经验。守卫和首领均为 1 级。入门装备或饰品均为 30 级，普通、优秀、稀有的概率分别为 60%、35%、5%。金币关掉落 3,000 金币，另外四类各掉落 1 个对应的下级强化石、初始企鹅或下级精灵之花。原难度 1 的开放条件与通关进度独立保留。
- 单场账号经验由每关的 `accountExperience` 决定。七类副本的默认值相同，普通通关与扫荡共用。正式关按开放等级 1、10、20、30、40、50、60 依次给 900、1,000、4,200、11,500、15,500、20,000、25,000 经验。改动此项不会调整英雄经验或强化石的经验。
- `stages`：账号门槛、体力、账号经验、固定奖励、装备概率表和敌阵引用。同类正式难度完整1..7，门槛递增；初始1/10/20/30/40/50/60和8体力均可调。
- `types.equipmentSelection` 分开配置装备四部位、饰品两部位与各自的套装权重。两类的八档难度均可掉落 [allowedSets](../Equipment/EnhanceRules.json) 中全部 24 套。每个池独立抽取，各项为正整数且合计 10000。默认按配置顺序前 16 套各占 4.17%，后 8 套各占 4.16%。调整时可分别修改两池权重，保持 ID 完整且唯一。
- `equipmentDropTables` 按单件抽取等级和品质，每表合计 10000。装备副本每场等概率掉落 2 或 3 件。首件固定速度套，其余逐件按原套装池抽取，允许再出速度套。饰品副本仍为每场 1 件。件数和保底规则由 [DungeonStore](../../Server/Host/Dungeons/DungeonStore.cs) 执行，扫荡逐场计算。
- 装备副本的初始副属性从同等级、品质、词条最大值的 80% 向下取合法档，保留该档及以上的相对权重。没有更低合法档时取原最低档。主属性、饰品、后续强化不变。
- `rewardIdentities`：金币gold、企鹅ma_m8011/8021/8031、花ma_elemental_1/2/3、两族强化石ma_est2/4/6e/j。石的经验为1500/4500/13500，e适用武器/头盔/护甲/鞋，j适用项链/戒指；不猜图地址。
- `references`：从仓库根解析既有账号与库存来源，拒绝绝对、非ASCII和越界路径。`--verify-sources` 额外审计 `provenance.sourcePins` 和原始概率摘要。文本来源先统一为 LF 再计算 SHA256，日常调参不要求匹配历史摘要。有意更新来源后须复核审计依据。
- `accountModel`：离线仿真的半上限返体、自然恢复与结转模型，不是修改账号运行规则的接口。

服务端已接独立MySQL目录的逐请求读取、权威HTTP、Start冻结/扣体幂等、终局同事务发奖和云回放；五队持久化与规则独立于关卡目录，见[服务端说明](../../Server/Host/Dungeons/README.md)。`enemyRef` 必须解析到有效阵容才可开战，不能用空引用冒充玩法。已开场使用冻结值，不因新目录误配而无法继续。

普通装备现支持30/44/58/70/75/78/85五品质；白绿时点、未公开低档随机及75/78普通模板借用仍明确区分原值与推算，见[装备配置](../Equipment/README.md)。`Enemies.json` 的 schema2 通过 `monsterCatalog` 从 Config 根解析独立怪物目录。普通卫兵与首领采用不同怪物定义。关卡搭配与数值预算为项目设计。完整UI Native、音效和发行包验收独立记录。觉醒药剂不掉落；不含符文、催化剂、魔罗或活动加成。

从仓库根初始化 `Tools/ProjectEnvironment.ps1` 后，用已配置的Python3.12执行：

```powershell
python -B Tools/Dungeons/Validate.py
python -B Tools/Dungeons/Validate.py --verify-sources
python -B Tools/Dungeons/Simulate.py --mode stages --format csv
```

[BuildSeed工具](../../Tools/Dungeons/README.md)只向显式路径输出SQL，不连库、不部署。默认输出四项配置的 INSERT；`--wave-upgrade` 输出056的 schema2 升级候选。`--set-upgrade` 输出 067 的套装池增量。`--starter-upgrade` 输出 080 的入门关增量。已应用054/055迁移不原地修改，后续变化使用新迁移或受控配置事务，同时维护 `catalog/enemies/monsters/revision`。数值与来源边界见[计划](../../Docs/Plans/DungeonEconomy.md)，不要维护第二份运行时数值源。

`Squads.json` 的 `squadCount` 为新玩家初始队伍数，`maxSquadCount` 为项目可调扩队上限（当前5/20），`namePattern` 为未自定义名队伍的默认名。数量按玩家独立保存；改初始数不重置既有玩家，调低上限不隐藏已保存队伍。作者验证及新增057迁移由 `Tools/Dungeons/TestSquads.py` 维护，旧055不得重写。扩队不引入费用，不能将项目上限标为原版数值。

`Presentation.json` 独立配置战斗环境：presentations保存逻辑id/address、从BattleScene/Res/DungeonStages解析的相对asset及相机校准参数；stages显式绑定56个稳定stageId。装备八档保留已核原暗祭坛damed，其余六类绑定 `Backdrops.json` 声明的同名静态环境；每类各难度固定同图，拒绝未知、缺失、重复或跨类错绑。配置与对应WaveArt进入同一资源归档，回放按同档stageId映射，不读取本机路径。绝对原相机与原滚动时基未恢复，默认校准参数不得写成原作事实。

`Backdrops.json` 是七类菜单／六类静态战场的单一选图入口。sourceDirectory用来源ID，sourcePrefix集中保存原目录，每行只保存有变化的原PNG叶名、SHA、原尺寸、短Pascal输出名与用途。七张互不相同的原宽图按本项目主题固定分配为岩洞／遗迹／晶洞／冰湖／沙漠／森林／花园；这是用户允许的项目场景选择，不冒称已找到原困难页巨树。原图按完整文件字节导入Common独占DungeonBackdrops，保比例cover，不横拉或重绘。先运行 `ImportDungeonBg.py` 与 `ImportDungeonStage.py`，再由正式UI／Wave作者分别调用 `DungeonBgAuthor.SynchronizeUi()` 和 `BuildStages()`；后者仅生成六个静态StageArt，装备仍由原Damed作者生成。sourcePixel及combatBrightness共用配置，runDistance为静态环境固定0，不伪造原动态层。

各条显式 `battleScale`／`battleAnchorY` 只控制战场整图取景，默认1／.5；有限范围分别为1..2、0..1，拒绝缺失、非数值与NaN。冰湖1.4／0及花园1.8／0为本项目原宽图地面构图校准，底边固定而上方裁切，原图内容和人物坐标不修改。菜单保持未放大的完整原图适配。完整Native脚线复验与字段验证分别记录。

`cameraOrigin` 为源像素的项目相机参考，作者从每层x/y扣除其与原per_x/per_y的乘积；`projectionScale` 同比缩放原层几何、重复间隔和位移。当前(-228,430)／1.942依据原12:00和12:40的不同原岩纹配准；此前600仅满足脚带，完整画面已证实错误。14:00结算另有缩放，不强套战斗。`sourceProjections` 集中列有限原source的anchor／相机／倍率例外，保负骨骼偏移，不改原bones或alpha；参数可调但不是原引擎事实。`cameraOffset` 是归一后的世界偏移，不能与前者互相抵消。数值必须显式有限，未知source和重复profile严格拒绝。

`anchorMode=SetupBounds` 默认将原anchor_y应用到实际Core setup框；`SourceOrigin` profile保留原骨架原点。复合CFX仍用原primitive范围的合并框，不改变子项相对布局。雾的相机例外用真实idle网格上界校准，不用透明度掩盖位移错误。`viewportFillLayers=[1]` 只允许唯一不透明渐变底层填充，禁止机械伸展地面等有形美术。完整视觉仍需对应Native原帧校准。

前景静态雾 `bg/damed6.png` 用独立cameraY700源profile；它与Spine fog不是同一层，不能只验后者的动态网格。所有source例外集中在同表，原alpha／图片与全局岩壁投影不变。

`combatBrightness` 为必填有限0..1的sRGB表现校准，当前.5来自连续录像的阶段配准，不是原表常量。经正式Source导出和Stage作者传给运行时；运行时负责仅战斗阶段的暗化及Linear转换，入场／跨波／战后恢复亮度，原alpha不变。不能用此字段给所有页面常驻加黑。

### 逐关怪物强度

按关卡的 `unlockRank` 生成波次。35 个低于 40 级开放的关卡为三名守卫接一名首领。21 个从 40 级起开放的关卡有两波各三名守卫，然后进入首领波。高等级玩家回刷低级关时仍是两波。变更门槛后须重新生成敌阵，并同步更新运营库的关卡及敌阵。

装备、饰品、装备强化石、饰品强化石、金币、企鹅、精灵之花依次使用火、冰、暗、风、光、冰、风精灵。暗精灵保留原身份。冰和风分别出现在两类副本中，各自采用不同守卫搭配。[首领定义](../Monsters/SpiritBosses.json)提供首领白名单，独立怪物目录提供技能、形态与属性身份。

`rosters` 各项的 `strengthPct` 对应难度 1 至 7。基线取 091 时各档暗精灵属性，攻击按该百分比调整，生命按该百分比与 100 的均值调整，四舍五入。第三波出现时，两批守卫各自使用此前本关普通怪物模板的 72% 攻击和 65% 生命，向下取整。入门以 1 级无装备预算为基线。难度 1 至 7 的普通怪等级依次为 20、35、50、65、80、95、110，首领分别高 10 级。

当前 `statPercent=100`，覆盖入门、所有守卫和首领。096 将 100 个模板的攻击、生命、防御、速度、暴击率、暴击伤害、效果命中和效果抗性恢复到上调前的整数，并恢复 7 档副本召唤属性。共享怪物目录保留既有规则身份。新副本使用当时生效的服务器配置，已冻结的对局继续使用原始快照。详见[数值记录](../../Docs/Delivery/DungeonTuning.md)。
