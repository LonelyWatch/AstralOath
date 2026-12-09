# 竞技场资源作者

本目录按明确白名单导入竞技场及关联页面的原始素材，记录来源与输出哈希，保留已有资源 GUID。来源只读；资源转换、元数据和配表的编辑入口分别由所属作者管理。

## 来源根

物理来源总根由 `ASTRAL_SOURCE_ROOT` 配置，逻辑来源与相对目录映射见 `Config/SourceOrigins.json`，作者通过 `Tools/SourceOrigins.py` 解析，不依赖固定盘符。

- `ImportArenaArt.py`、`ImportDraftFeedback.py` 的 `--source` 指总来源根；省略时读取环境配置，再解析 `SevenEpicRaw`。
- `ImportFilterList.py` 的 `--source-root` 直接指原始资源根；省略时解析环境配置下的 `SevenEpicRaw`。
- `ImportFilterSets.py`、`ImportFilterStar.py` 从环境配置解析对应的原始资源子目录。

共享 `SOURCE_FOLDER` 保留物理相对目录语义，供既有作者与显式总根拼接；不能把逻辑 ID 直接作为物理文件夹。来源审计中的机器绝对路径或旧中文根前缀写为逻辑 ID，已有原生相对来源值保持不变。使用作者提供的 `--check` 检查模式核对现有资源；没有配置来源根时明确失败，不回退到本机目录。

`InspectDraftLayout.py`、`ImportArenaStickers.py` 的 `--source` 继续指总来源根，省略时使用 `ASTRAL_SOURCE_ROOT`；分别解析 `SevenEpicRaw` 与其 `emoticon_chat` 子目录。`ImportReviewArt.py`、`ImporEnhancDigitB644.py` 和 `EquipmentResultEffect/Bake.py` 在实际读源前解析对应逻辑来源；Bake 的显式 `--source` 仍直接指原始资源根。上述作者的纯模块导入与 `--help` 不解析物理来源，缺少配置不触发媒体写出。
