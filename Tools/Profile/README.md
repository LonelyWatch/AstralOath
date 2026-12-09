# 个人资料与首页头像资源作者

`ImportProfileAssets.py` 与 `ImporHomHeadAsse91FE.py` 按各自清单导入既有资料面板和首页头像装饰，保留来源与输出 SHA、原生相对身份及已有 GUID。实际读源前通过 `Tools/SourceOrigins.py` 解析 `ASTRAL_SOURCE_ROOT` 下的 `SevenEpicRaw`，唯一目录映射位于 `Config/SourceOrigins.json`。没有配置时明确失败，不回退到固定本机目录。

纯模块导入及 `dark_coverage` 等数值函数不解析来源，供其他作者和合成测试复用；`layout_metadata` 读取真实布局时才要求来源配置。使用项目已有 `.tools/character-assets/Scripts/python.exe -B`，实际导入与视听验收分别记录。
