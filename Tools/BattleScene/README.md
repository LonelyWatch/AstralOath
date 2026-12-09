# 战斗资源工具

头像、状态和护盾纹理导入器按 Unity 2022.3 写入 `TextureImporter` 的五个空值字段，仅补齐缺少的冒号后空格。已有 GUID 和其他导入值沿用各入口原有规则。状态工具的 `--check` 同时接受已有的两种空值拼写，继续检查图标采样、压缩和原图哈希。

`ImportGardenStage.py` 按 `Config/BattleScene/GardenStage.json` 生成模拟战花园静态参考背景。先初始化 `Tools/ProjectEnvironment.ps1`，再用项目既有 Python 环境执行；只使用既有 NumPy、Pillow 与 SCT 解码器，不新增 OpenCV 依赖。`--check` 实际重新合成并检查 PNG/GUID，不改文件。读取11个已固定 SHA 的原文件；外部配置来源不写入，已有 meta 不重建。

4096×2048输出中间保留2464×1200核心原像素，PNG SHA256为 `ba3f25effe170ac8d1279c2b05c2fe3b755dcbd129260c77f0455f39d5127fa3`。正式入口已实际重算到同一 SHA；新建 meta 工厂与已采用源身份一致，既有 meta 仅核 GUID 后保留原文。入场/不同宽高比的参考区域由所属战斗表现配置管理，不改其它模式的镜头。

该背景目前为静态参考相位；原引擎镜头公式、前景/idle和CFX的未还原边界见 [表现源说明](../../Config/BattleScene/README.md) 与 [实施计划](../../Docs/Plans/CommerceSpectate.md)。工具通过不代表 Player、完整动画、音效或包已验收。

## V2 图集目录输入

`ImportReplayArt.py` 的图集同步只写原 Replay 目录的 GUID 引用，不再写固定的逐 Sprite 列表；`--check` 同时核对原图、来源记录及这个目录输入。脸、技能、状态与 HUD 一般小图也使用各自独占目录，HUD 一般图在 General。完整骨骼 atlas、字表源和逐帧采样页不按 UI 图集机械迁移。导入器仍通过 NameMap 解析原逻辑路径，文件与 `.meta` 移动必须成对并保留原 GUID。

## 可配置来源与 ASCII 清单

来源清单使用 `Config/SourceOrigins.json` 中的 `SevenEpicRaw` 等逻辑 ID；实际文件由 `Tools/SourceOrigins.py` 以显式参数或 `ASTRAL_SOURCE_ROOT` 总根解析。原始目录身份可逆，源 SHA、目标文件、GUID、稳定 Yoo/FMOD 地址与图像转换规则不变。来源记录转换不等同于重导入媒体。

HUD、反馈、状态、音效、入场及花园工具的 `--source` 总根／raw 目录语义沿用各入口：原先接受总根的入口仍接受总根，原先接受 raw 目录的 Damage、Readiness、Replay、OnlineHud 仍接受 raw 目录；省略时由共享配置解析，保留显式相对参数的工作目录语义。`ImportGardenStage.py` 的 `sourceDirectory` 由来源 ID 指定。

`ImportActionFeedback.py` 按逻辑来源 ID 验证旧源与旧输出哈希，仍只增量转换新依赖；`PreparePreviewArt.py` 在验源 SHA 前把逻辑 ID 解析为只读物理输入，不把 ID 当文件路径。不要改写原始 CFX／STG／Spine 内部的相对引用，也不要将源身份与运行时资源地址混用。
