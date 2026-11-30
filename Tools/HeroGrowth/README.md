# 英雄养成配置初值

养成接口同时返回当前等级上限和按一到六星排列的 `starLevelCaps`。升星前的预览可以直接显示目标星级的最新上限，升星后以同一张服务端表结算。

原片 01:56.176、02:28.880、03:05.616 的养成入口使用 `ui/unit_upgrade/enter`。企鹅升级 02:14.437、02:24.634 与花升星 02:42.767 均能对齐 `ui/hero_grow_02_levelup`；选材 02:03.067 对齐已存在的通用点击声。用 `ImportGrowthAudio.py --probe <AudioProbe.dll>` 从只读 FMOD 银行生成两段 PCM，`--check` 校验文件与[音源摘要](growth-audio.json)。[录音与源音并列](../../.artifacts/hero-growth-review/audio/matched-events.mp3)

养成界面和发放服务读取 MySQL 的 `hero_growth_*_config` 表。初次建库时运行 [031 表结构](../../Server/Host/Foundation/Migrations/031_hero_growth.sql) 和 [032 初始数据](../../Server/Host/Foundation/Migrations/032_hero_growth_seed.sql)。数据库已有的配置行在重跑初始脚本时保留。

[034 迁移](../../Server/Host/Foundation/Migrations/034_hero_growth_limits.sql) 建立 `hero_growth_star_limit_config(stars,level_cap)`。一至六星初值依次为 15、20、30、40、50、60。读取养成页面和执行强化均使用当前表值，六档须齐全且递增，任何等级不得超过共享模拟可表达的 60 级。调低上限后，已有英雄保留已取得等级，满足新上限即可升星。

用 `python Tools/HeroGrowth/BuildSeed.py` 重新生成 032，`--check` 检查 032 与数据来源一致。工具的 [观测记录](growth-observations.json) 用于复现 SQL，不参与游戏运行。可用 `--import-pages <缓存目录>` 从保存的 `leveling.html` 和按英雄 ID 命名的 70 份英雄页重新提取。战斗英雄、技能和觉醒步数取自 [战斗表](../../Config/Tables)。

## 规则与来源

- 2026-11-30 取六条按原生星级区分的经验曲线。每条 59 次升级，六十级封顶。二至五星各 59 次升级及累计经验与独立记录逐项一致，三星、四星、五星到六十级分别共用 833,510、1,110,500、1,384,450 经验。三种企鹅 `ma_m8011/ma_m8021/ma_m8031` 每只给 5,500、16,500、49,500 经验，收费 600、750、900 金币。[经验及晋升数据](https://epic7tools.dev/tools/leveling/) · [逐级对照](https://epic7x.com/promoting-characters-to-6-star-guide-enhancing-awakening-leveling/) · [企鹅费用实测](https://www.reddit.com/r/EpicSeven/comments/nnr97o/)
- 二升三用 2 朵下级花和 10,000 金币，三升四用 12 朵下级花和 20,000 金币，四升五用 16 朵上级花和 40,000 金币，五升六用 20 朵最上级花和 150,000 金币。三个物品依次为 `ma_elemental_1/2/3`。[晋升表](https://epic7tools.dev/tools/leveling/)
- 各英雄的三个技能分别对照其公开技能页。现有 70 英雄包括 1,046 个已实装的升级步骤。保留每级金币和四、五星的魔罗戈拉数量。原作三星用雌蕊圣叶，项目按每 500 雌蕊圣叶折合 1 个魔罗戈拉并向上取整；每级仅消耗金币和同签到共用的 `ma_moragora1`。本次未对席可 S2 写入升级费用，公开资料列四组费用但各行重复完整被动文案，现行战斗强化表也没有相应四项。以上数字来自已保存的逐英雄公开页，未将未解码的原包 `skill_upgrade.db` 作为已核证数据。[席可](https://epic7tools.dev/heroes/silk/) · [拉斯](https://epic7tools.dev/heroes/ras/)
- 六阶觉醒共 420 项。每位英雄第三阶的技能与效果取自已导出的原始简体中文文本，源技能 ID 以 `u` 结尾。资源来源是项目只读 `pack-15-r4262`。飞翔的灵药 `ma_gradejump_1` 直接升六星并保留等级，觉醒的灵药 `ma_awakenjump_1` 将符合六阶条件的英雄觉醒到六阶，两者目标值都为 6。基础属性取自热更觉醒表。[觉醒属性](../../Config/Tables/battle_awakening_steps.csv) · [文本索引](../../Config/BattleText/original-zhs.json)
