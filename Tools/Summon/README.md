# 召唤表现资源作者

`ImpoSumPresentat4CF8.py` 按明确闭包导入原召唤编排、图形与 FMOD 轨道，保留原始哈希、事件身份和已有 GUID，不接入账号抽卡或发奖逻辑。

`--source` 继续接受总来源根。省略参数时，在实际读源前通过 `Tools/SourceOrigins.py` 和 `Config/SourceOrigins.json` 解析 `ASTRAL_SOURCE_ROOT` 下的 `SevenEpicRaw`。纯模块导入和 `--help` 不需要外部来源；缺少配置明确失败。使用项目已有 `.tools/character-assets/Scripts/python.exe -B`，`--probe` 指既有音频捕获工具；`--check` 只检查既有输出，`--visual-only` 仍保留已归档音频。媒体生成与实际召唤播放验收分开执行。
