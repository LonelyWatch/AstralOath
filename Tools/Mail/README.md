# 邮件来源导入

`ImportMailAssets.py` 只从固定只读来源导入清单内邮件图、音效与表现数据，维护现有 GUID 与原始来源哈希；先初始化 `Tools/ProjectEnvironment.ps1`，再使用项目已有 Python 环境执行。音频导入依赖已提取的固定源 WAV，不能把缺失源音频替换为合成声。原 `D:/sevenepic` 始终只读。

物理路径由 `Config/NameMap.json` 与 `NamePaths` 解析。`MailSource.json` 的 `id` 保留原逻辑身份，`path` 通过 `project_path` 写当前物理位置；同一货币可迁入 Common ItemIcon 而不改变业务 `art_` 绑定。Unity 邮件作者使用该来源清单生成 Artwork，覆盖 Rewards 子目录与共享货币。

V2 图集只引用其独占目录；源骨骼 atlas、字体页与手动取样帧表不是普通 UI 图标。生成与视觉、音效、Player 验收由协调者串行执行，导入完成本身不代表实际视听效果通过。

`ImportMailBadge.py` 将原Dinmed字源写入Common `Res/Fonts/MailCount.ttf`，邮件角标与编队战斗力共用此字源；保留原meta/GUID及TMP字体资产，不在Mail目录再生成另一份字源。

## 来源根配置

邮件、角标、物品提示和单项奖励作者在实际读源前通过 `Tools/SourceOrigins.py` 解析 `ASTRAL_SOURCE_ROOT` 下的 `SevenEpicRaw`，唯一目录映射位于 `Config/SourceOrigins.json`。缺少配置明确失败，纯模块导入不解析外部根。来源清单中的原生相对 ID 与现有输出 GUID 保持，来源逻辑 ID 只记录可追溯来源，不作为运行时资源地址。
