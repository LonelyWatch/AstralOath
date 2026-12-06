# 战斗资源工具

头像、状态和护盾纹理导入器按 Unity 2022.3 写入 `TextureImporter` 的五个空值字段，仅补齐缺少的冒号后空格。已有 GUID 和其他导入值沿用各入口原有规则。状态工具的 `--check` 同时接受已有的两种空值拼写，继续检查图标采样、压缩和原图哈希。

`ImportGardenStage.py` 按 `Config/BattleScene/GardenStage.json` 生成模拟战花园静态参考背景。先初始化 `Tools/ProjectEnvironment.ps1`，再用项目既有 Python 环境执行；只使用既有 NumPy、Pillow 与 SCT 解码器，不新增 OpenCV 依赖。`--check` 实际重新合成并检查 PNG/GUID，不改文件。读取11个已固定 SHA 的原文件；外部 `D:/sevenepic` 不写入，已有 meta 不重建。

4096×2048输出中间保留2464×1200核心原像素，PNG SHA256为 `ba3f25effe170ac8d1279c2b05c2fe3b755dcbd129260c77f0455f39d5127fa3`。正式入口已实际重算到同一 SHA；新建 meta 工厂与已采用源身份一致，既有 meta 仅核 GUID 后保留原文。入场/不同宽高比的参考区域由所属战斗表现配置管理，不改其它模式的镜头。

该背景目前为静态参考相位；原引擎镜头公式、前景/idle和CFX的未还原边界见 [表现源说明](../../Config/BattleScene/README.md) 与 [实施计划](../../Docs/Plans/CommerceSpectate.md)。工具通过不代表 Player、完整动画、音效或包已验收。
