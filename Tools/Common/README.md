# 通用表现资源作者

`ImportInventoryAudio.py` 从清单内 FMOD 事件生成既有通用交互音；`UiTouchPulse/BakePulse.py` 取样既有触摸骨骼与图集。原始来源只读，输出与临时数据位于项目或 `.artifacts`，不能将整套外部解包目录导入工程。

两者使用 `Tools/SourceOrigins.py` 和 `Config/SourceOrigins.json`，省略 `--raw` / `--source` 时在实际读源前解析 `ASTRAL_SOURCE_ROOT` 下的 `SevenEpicRaw`。显式参数继续直接指原始资源根；缺少配置明确失败。纯模块导入与 `--help` 不要求外部来源。使用项目已有 `.tools/character-assets/Scripts/python.exe -B`，已有媒体、元数据与播放验收由所属模块管理。

### 配队和副本声音

ImportInventoryAudio.py 在通用声音目录内维护 UiTeamAdd、UiTeamSwitch、UiDungeonStart 的 PCM 与来源。使用 --check 复核导出，再由 ArenaUiBuilder.InstallFormationSounds 更新场景引用。
