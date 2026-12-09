# 首页资源作者

`ImpHNavigatCover48AE.py` 仅派生已核准收起导航背景的 Linear 覆盖版本，保留原图几何、来源 SHA 和已有 GUID。它在实际读源前通过 `Tools/SourceOrigins.py` 解析 `ASTRAL_SOURCE_ROOT` 下的 `SevenEpicRaw/img/renew_glow_quick.png`，目录映射集中在 `Config/SourceOrigins.json`。缺少来源配置明确失败，纯模块导入不解析外部来源。

输出来源记录使用 ASCII 逻辑 ID；运行时贴图地址与原始图片身份不随外部物理根改变。使用项目已有 `.tools/character-assets/Scripts/python.exe -B`；对应像素对照测试仍独立保留，不把导入当作界面验收。
