# 英雄养成配置初值

## 日语升级台词

先构建 `Tools/Summon/AudioProbe/AudioProbe.csproj`，再从仓库根目录运行 `python Tools/HeroGrowth/ImportLevelVoices.py --probe <AudioProbe.dll>`。使用 `--check` 核对已生成的音频和导入设置，使用 `python Tools/HeroGrowth/TestLevelVoices.py` 检查事件筛选。

脚本按 CharacterLab 的 `Catalog.json` 中每个角色的 `/evt/lvup` 事件选取日语音频表键。多条台词取键名排序的第一条，输出到 `Assets/Game/Modules/Home/Res/Sounds/LevelVoices`。新增角色后重新运行导入和 Unity 的 `GrowthVoiceTests`。首次配置目录时执行 `AstralOath.Editor.UiAudioCollector.Refresh`。

养成接口同时返回当前等级上限和按一到六星排列的 `starLevelCaps`。升星前的预览可以直接显示目标星级的最新上限，升星后以同一张服务端表结算。

原片 01:56.176、02:28.880、03:05.616 的养成入口使用 `ui/unit_upgrade/enter`。企鹅升级 02:14.437、02:24.634 与花升星 02:42.767 均能对齐 `ui/hero_grow_02_levelup`；选材 02:03.067 对齐已存在的通用点击声。用 `ImportGrowthAudio.py --probe <AudioProbe.dll>` 从只读 FMOD 银行生成两段 PCM，`--check` 校验文件与[音源摘要](GrowthAudio.json)。[录音与源音并列](../../.artifacts/hero-growth-review/audio/matched-events.mp3)

养成界面和发放服务读取 MySQL 的 `hero_growth_*_config` 表。初次建库时运行 [031 表结构](../../Server/Host/Foundation/Migrations/031_hero_growth.sql) 和 [032 初始数据](../../Server/Host/Foundation/Migrations/032_hero_growth_seed.sql)。数据库已有的配置行在重跑初始脚本时保留。

[034 迁移](../../Server/Host/Foundation/Migrations/034_hero_growth_limits.sql) 建立 `hero_growth_star_limit_config(stars,level_cap)`。一至六星初值依次为 15、20、30、40、50、60。读取养成页面和执行强化均使用当前表值，六档须齐全且递增，任何等级不得超过共享模拟可表达的 60 级。调低上限后，已有英雄保留已取得等级，满足新上限即可升星。

用 `python Tools/HeroGrowth/BuildSeed.py` 重新生成 032，`--check` 检查 032 与数据来源一致。工具的 [观测记录](GrowthObservations.json) 用于复现 SQL，不参与游戏运行。`seedHeroIds` 固定 032 原有的 70 名英雄，新增角色通过追加迁移写入，默认检查继续针对已应用的 032。可用 `--import-pages <缓存目录>` 从保存的 `leveling.html` 和按英雄 ID 命名的 70 份英雄页重新提取。战斗英雄、技能和觉醒步数取自 [战斗表](../../Config/Tables)。

## 规则与来源

- 2026-11-30 取六条按原生星级区分的经验曲线。每条 59 次升级，六十级封顶。二至五星各 59 次升级及累计经验与独立记录逐项一致，三星、四星、五星到六十级分别共用 833,510、1,110,500、1,384,450 经验。三种企鹅 `ma_m8011/ma_m8021/ma_m8031` 每只给 5,500、16,500、49,500 经验，收费 600、750、900 金币。[经验及晋升数据](https://epic7tools.dev/tools/leveling/) · [逐级对照](https://epic7x.com/promoting-characters-to-6-star-guide-enhancing-awakening-leveling/) · [企鹅费用实测](https://www.reddit.com/r/EpicSeven/comments/nnr97o/)
- 二升三用 2 朵下级花和 10,000 金币，三升四用 12 朵下级花和 20,000 金币，四升五用 16 朵上级花和 40,000 金币，五升六用 20 朵最上级花和 150,000 金币。三个物品依次为 `ma_elemental_1/2/3`。[晋升表](https://epic7tools.dev/tools/leveling/)
- 各英雄的三个技能分别对照其公开技能页。现有 70 英雄包括 1,046 个已实装的升级步骤。保留每级金币和四、五星的魔罗戈拉数量。原作三星用雌蕊圣叶，项目按每 500 雌蕊圣叶折合 1 个魔罗戈拉并向上取整；每级仅消耗金币和同签到共用的 `ma_moragora1`。本次未对席可 S2 写入升级费用，公开资料列四组费用但各行重复完整被动文案，现行战斗强化表也没有相应四项。以上数字来自已保存的逐英雄公开页，未将未解码的原包 `skill_upgrade.db` 作为已核证数据。[席可](https://epic7tools.dev/heroes/silk/) · [拉斯](https://epic7tools.dev/heroes/ras/)
- 六阶觉醒共 420 项。每位英雄第三阶的技能与效果取自已导出的原始简体中文文本，源技能 ID 以 `u` 结尾。资源来源是项目只读 `pack-15-r4262`。飞翔的灵药 `ma_gradejump_1` 直接升六星并保留等级，觉醒的灵药 `ma_awakenjump_1` 将符合六阶条件的英雄觉醒到六阶，两者目标值都为 6。基础属性取自热更觉醒表。[觉醒属性](../../Config/Tables/battle_awakening_steps.csv) · [文本索引](../../Config/BattleText/OriginalZhs.json)

## 英雄详情的刻印资料

`ImportHeroImprints.py` 从逻辑来源 `SevenEpicRaw` 读取 `character_player.db` 和 `devotion_skill.db`。角色的 `devotion_skill_slot` 决定阵位，`devotion_skill` 与 `devotion_skill_self` 分别引用团队释放和自身集中，按 `eff_grade_d` 至 `eff_grade_sss` 输出各阶数值。零值阶级隐藏，百分比使用 Decimal 保留原精度，未知属性和无效阵位拒绝生成。

导出名单与 `Config/Tables/battle_heroes.csv` 一致，输出 `Assets/Game/Modules/Home/Configs/HeroCatalogImprints.json`，供通用英雄资料生成器读取。新增英雄时先补权威表，再运行以下命令，保留已有资源的 `.meta`。

```powershell
& ./.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/HeroGrowth/ImportHeroImprints.py
& ./.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/HeroGrowth/ImportHeroImprints.py --check
& ./.tools/character-assets/Scripts/python.exe -X utf8 -B Tests/CharacterAssets/TestHeroImprints.py
```

本批国际服时间线十人接入后共 80 条刻印资料，原有 70 条逐字段与固定源一致并保留。该文件提供详情显示资料，战斗效果继续由共享权威规则和正式配置结算。

## 英雄批次的追加养成配置

国际服时间线首批十人由 [041HeroReleaseGrowth.sql](../../Server/Host/Foundation/Migrations/041HeroReleaseGrowth.sql) 追加 150 项技能强化费用和 60 个觉醒步骤。本次已直接解码固定 r4262 的 `db/skill_upgrade.db`，四星与五星各 1–7 段的14组费用曲线逐级与既有观测值完全一致，源哈希和摘录保存在本批 `GrowthCostSource.json`。生成复用 `BuildSeed.py` 的星级、强化步数费用曲线与觉醒技能文案，只写明确批次的英雄；SQL 重跑保留已有配置值，原 032 字节保持。

```powershell
& ./.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/HeroGrowth/BuildSeed.py --hero-batch .artifacts/HeroRelease/NextTen.json --output Server/Host/Foundation/Migrations/041HeroReleaseGrowth.sql
& ./.tools/character-assets/Scripts/python.exe -X utf8 -B Tools/HeroGrowth/BuildSeed.py --hero-batch .artifacts/HeroRelease/NextTen.json --output Server/Host/Foundation/Migrations/041HeroReleaseGrowth.sql --check
```

独立 MySQL 33582 的失败用例显示新英雄觉醒配置为零行。应用 041 后，`HeroReleaseGrowthTests` 两项通过，实际为十名英雄升级技能并升至六阶觉醒，重复执行种子时全部已有养成行逐值保持。此次没有切换现用试玩 Host 或玩家库。

## 第二批十人成长接入

本批生成90条刻印并保留旧80，逐项核对150强化费用、60觉醒和4新增成长模板。追加042HeroReleaseGrowth.sql，既有032/041不改；跨副本CRLF/LF不作为旧迁移业务改动采用。RulesVersion 19最终隔离MySQL定向16/16及全984/984通过，两集合包含而不相加，现用试玩库未切换。


## 2026-12-04 第三批十人接入（Rules20）

新增八个原始属性身份和本批150技能费用/60觉醒的043追加迁移；同职业/星座/星级但属性不同的茱迪丝与米勒莎不能合并预设。旧032/041/042及实例不覆盖；隐藏技能不生成强化价格。固定calc.source继续按既有模型使用，不称原执行公式已解出。 采用、提交和发布状态及完整证据见[第三批记录](../../Docs/Delivery/HeroReleaseBatch3.md)。本批源码接入与现用试玩分开记录；未打包或切服。
## 2026-12-05 第五批十名英雄（源码与验收）

第五批已向主干追加8组成长系数身份、150步技能强化、60阶觉醒及10份刻印；047HeroReleaseGrowth.sql只写本批费用与觉醒，44份既有迁移保持。三星Stigma沿既有ceil(Stigma/500)政策折算；两级技能仅c3051.s2、c3054.s3，三阶觉醒强化槽仅c3043/c3052为S2，其余为S3。

独立金值与私有HTTP/MySQL已覆盖逐步扣费、重试幂等、重复047及同名多实例；冷却修复前私有树的定向121包含于该树完整1893，不累加。主干完整MySQL实际结果见[第五批记录](../../Docs/Delivery/HeroReleaseBatch5.md)。未向现用玩家库应用迁移，未发布Player。

## 来源根配置

`ImportHeroImprints.py --source` 和 `ImportGrowthAudio.py --raw` 继续直接接受原始资源根。省略参数时仅在实际读源前通过 `Tools/SourceOrigins.py` 解析 `ASTRAL_SOURCE_ROOT` 下的 `SevenEpicRaw`，目录映射集中在 `Config/SourceOrigins.json`；不回退到固定本机目录。模块导入和参数帮助不要求配置外部来源，音频捕获仍须显式提供既有 `--probe` 工具。
