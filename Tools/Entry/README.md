# 启动与账号表现资源作者

`ImportRankUp.py` 按固定清单导入原账号 Rank 动画、图集、粒子与音频，保留来源 SHA 和已有 GUID；不生成账号数据或发放升级奖励。

`--source` 直接接受原始资源根。省略参数时，实际读源前通过 `Tools/SourceOrigins.py` 解析 `ASTRAL_SOURCE_ROOT` 下的 `SevenEpicRaw`，唯一映射位于 `Config/SourceOrigins.json`。纯模块导入和 `--help` 不依赖来源环境，缺少来源配置时不执行写出。使用项目已有 `.tools/character-assets/Scripts/python.exe -B`，`--audio-probe` 指已有音频捕获工具，`--check` 验证既有输出；工具检查不代替真实播放验收。
