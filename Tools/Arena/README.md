# 竞技场资源作者

## 神器图册

依照 [神器模板表](../../Config/Tables/artifact_templates.csv) 中的 `id` 与 `icon` 读取原包 `item_arti` 下对应的横图、竖图和战斗图标。先通过 `Tools/Config/Generate.ps1` 同步配表，然后在仓库根运行以下命令。原包总根可通过 `--source` 或 `ASTRAL_SOURCE_ROOT` 配置。新增模板时，`--text-zhs` 提供同版本简中词典，工具核对名称后从 `<id>_desc` 补入缺失的背景，保留已有译文。

```powershell
python -B Tools/Arena/ImportSummoningArt.py --artifacts-only --text-zhs <简中词典JSON路径>
python -B Tools/Arena/ImportSummoningArt.py --artifacts-only --check
```

作者同步登记 `Config/NameMap.json`、`SourceKeys.json`、`ArenaZhHans.json` 和素材来源清单，保留已有 GUID。运行 Unity 的 `AstralOath.Editor.ArtifactArtAuthor.Generate` 仅保存图册。最后运行 `python -B Tools/Arena/TestArtifactArt.py`，离线核对来源哈希、命名映射、三组精灵引用顺序及各星级文案。

## 组合召唤选人素材

在仓库根运行 `python -B Tools/Arena/ImportSummoningArt.py --source <原包根> --pair-only --check`，仅校验选择页背景、配对槽、限定徽章、推荐底板和远征图标，以及 PairSources.json 中的布局摘要。初次导入去掉 `--check`，随后在 Unity 中执行 `SummonPresentationBuilder.BindSelectionArt`。暗角和紫色缎带沿用项目已有素材。缎带中文取自本地化，取样需扣除图集裁掉的透明边距。

## 月光召唤界面

`ImportSummoningArt.py` 按 `banner/gacha_bg_moonlight.png` 和 `banner/banner_moonlight_summon.png` 的来源记录生成独立星云大图和面板页签。用 `--source` 传入只读素材总目录，加 `--check` 只核验。Unity 中执行 `AstralOath.Editor.SummonMoonAuthor.Generate` 为已有召唤窗口补齐绑定。底部沿用既有渐变图与通用透明度校正材质，剩余次数下方使用 `_grow_c`。简中美术字默认核对已归档字图的 SHA-256。需要重新生成时增加 `--moon-recording` 并指定[简中录屏](../Summon/README.md#月光召唤美术字)。同一份录屏也用于誓约页签的选中和未选中标题。先核验 `BannerGachaWish` 底图，分离文字时需要该图作为背景参考。

## 竞技场防守配置

编译器同时校验 [Ranks.csv](../../Config/ArenaTower/Ranks.csv) 的起始段位、积分顺序、八组共 41 档的完整顺序及奖励范围。传说从 VI 到 I，其余从 V 到 I。只有铜牌 V 的晋阶奖励为零。每档的两项周奖 `weeklySkystones` 和 `weeklyMedals` 均须填写 1 至 1,000,000 间的整数。段位积分与每胜发放的征服点分开配置。

运行 `python -B Tools/Arena/BuildTowerCatalog.py` 编译[关卡源表](../../Config/ArenaTower/README.md)。`--check` 只比较输出。第 1–100 关各使用一条独立历史对照，第 101–200 关为新增阵容，历史行号填 0。运行 `python -B Tools/Arena/TestTowerCatalog.py` 核对第 1–130 关完整快照、新增 70 关阵容多样性、金牌 V 在内的四档晋阶奖励和速度词条上限。生成器离线校验英雄开放时间、四人阵容去重、等级、觉醒、六槽 +15 装备和套装分组。`Formations.csv` 的 `reward` 列填写每次胜利的基础征服点，取值为 1 至 1,000,000 的整数，连胜额外奖励由服务端结算。技能最高阶由 Host 从实际战斗表读取。修改套装件数时核对共享 `EquipmentSets.Pieces` 与生成器 `PAIR_SETS`，以服务端载入回归复核。

导出速度计入 `BattleSpecialties.csv` 的转职速度。神器按 `Formations.csv` 的 `artifacts` 列依次对应四个站位，`artifactLevel` 指定共同等级。生成器核对神器目录、职业和等级，未装备时省略两项输出。改表后运行 [TowerDefenseTests](../../Server/Tests/TowerDefenseTests.cs)，通过实际入场快照核对 400 个位置的速度、末关属性及旧快照兼容。

本目录按明确白名单导入竞技场及关联页面的原始素材，记录来源与输出哈希，保留已有资源 GUID。来源只读；资源转换、元数据和配表的编辑入口分别由所属作者管理。

跨竞技场／副本使用的编队、筛选小图与HP条统一归Common，物理路径由NameMap解析，原始文件名／素材身份和GUID保持。`existing_shared_formation` 核对已存在的原始HP纹理内容与导入类型；重导入复用共用文件，不在BattleScene另造副本。共享编队源由Editor `TeamFormAuthor` 抽取现有作者结果，两页嵌套同一预制。

## 战报与特殊召唤

在仓库根运行 `python -B Tools/Arena/ImportHistory.py --source <原包根> --check` 校验战报两侧弧线、先选气泡、气泡箭头和回放图标。使用同样参数运行 `Tools/Arena/ImportSummoningArt.py` 校验召唤底图、头像光圈和面板素材。去掉 `--check` 才写入目标目录。只改样式时先复用项目已有资源，重新导入后保留原有 GUID。

## 来源根

物理来源总根由 `ASTRAL_SOURCE_ROOT` 配置，逻辑来源与相对目录映射见 `Config/SourceOrigins.json`，作者通过 `Tools/SourceOrigins.py` 解析，不依赖固定盘符。

- `ImportArenaArt.py`、`ImportDraftFeedback.py` 的 `--source` 指总来源根；省略时读取环境配置，再解析 `SevenEpicRaw`。
- `ImportFilterList.py` 的 `--source-root` 直接指原始资源根；省略时解析环境配置下的 `SevenEpicRaw`。
- `ImportFilterSets.py`、`ImportFilterStar.py` 从环境配置解析对应的原始资源子目录。

共享 `SOURCE_FOLDER` 保留物理相对目录语义，供既有作者与显式总根拼接；不能把逻辑 ID 直接作为物理文件夹。来源审计中的机器绝对路径或旧中文根前缀写为逻辑 ID，已有原生相对来源值保持不变。使用作者提供的 `--check` 检查模式核对现有资源；没有配置来源根时明确失败，不回退到本机目录。

`InspectDraftLayout.py`、`ImportArenaStickers.py` 的 `--source` 继续指总来源根，省略时使用 `ASTRAL_SOURCE_ROOT`；分别解析 `SevenEpicRaw` 与其 `emoticon_chat` 子目录。`ImportReviewArt.py`、`ImporEnhancDigitB644.py` 和 `EquipmentResultEffect/Bake.py` 在实际读源前解析对应逻辑来源；Bake 的显式 `--source` 仍直接指原始资源根。上述作者的纯模块导入与 `--help` 不解析物理来源，缺少配置不触发媒体写出。

`ImportHeroGrowthArt.py` 的 `hero_dedi_type2` 使用原来源名读取，只将目标写入Common/Formation/Controls的 `HeroDediType2.png`，供成长页与共用阵位说明复用；该精灵和原meta成对移位、GUID与导入设置保持。不可在旧Growth目录再次复制同源精灵。
