# 配置表

夏绿蒂双刀的强化分支通过 `battle_skill_effects.csv` 中的 `presentation_from_slot` 选择第 2 槽的演出标识。条件沿用 `caster_buffed_non_dual`。即使场上只剩一个目标也使用强化演出，伤害和斗志仍由第 1 槽结算。

Luban 表以所属 `Config/Schema` 和 `Config/luban.conf` 定义为准，使用 `Tools/Config/Generate.ps1` 生成并校验；输出与客户端快照不手改。领域 JSON 配置的作者入口及各自导入方式见上级 [配置说明](../README.md)。

普通装备强化的 `EquiEnhancProfil5ED7.csv`、`EquipEnhanceRollC21C.csv`、`EquiEnhanMateriaCEA4.csv` 与 `EquiEnhancSourceBF24.json` 是 [EnhanceRules.json](../Equipment/EnhanceRules.json) 的生成输出，不是第二套作者源，也不属于 Luban 客户端快照。修改数值后执行 `Tools/Config/GeneratEquiEnhan3CEA.py`；`--check` 验证这些输出及服务端生成 C# 一致。来源收据中的 `sourceCanonicalSha256` 使用 JSON 键排序、紧凑 ASCII 表示计算，区别于文件字节 SHA。

原表值、官方概率与无法恢复部分的推算边界见 [装备配置](../Equipment/README.md) 和 [强化专题](../../Docs/Development/EquipmentEnhancement.md)。不读取或复制整个外部解包目录，不以装备表的原始 `price` 字段代替强化费用。
