# 原版帮助导入

`ImportHelp.py` 只读取 `SevenEpicRaw` 来源下的五个 help 表、严格解码所需的既有 `equip_stat.db` 样本、help 引用的 tutorial PNG 和七张帮助布局精灵。它不写外部来源、不联网、不执行原作跳转，也不导入整个解包目录。

首次更新中文使用已解码的原版文本字典：

```powershell
.tools/character-assets/Scripts/python.exe Tools/Help/ImportHelp.py --locale .artifacts/roster-data/text.zhs.json
.tools/character-assets/Scripts/python.exe Tools/Help/ImportHelp.py --check
.tools/character-assets/Scripts/python.exe Tests/Help/ImportHelpTests.py -v
```

后续不传 `--locale` 时读取现有 `HelpCatalog.json` 中保存的必要原始 `sourceText`，再次从原 DB 和 PNG 验证重建；目录外的新文案须提供原始中文导出，不能自拟代替。`--output-root` 仅接受当前工作区或其 `.artifacts` 内路径，供隔离生成与验证。已有 meta GUID 保留；新资源名可读 PascalCase 且不超过 20 字符，原始图片 ID 则留在目录记录和稳定内容地址中。

生产输出为 Home 的 `Configs/HelpCatalog.json`、`Res/Help/Pages` 和 `Res/Help/UI`。505 张内容图各自保存源 SHA-256；七张帮助 UI 原图保留原字节、无压缩，框与选中条分别使用 help_base/help_card 原始 cap 的 54/16 像素边界。不能把其它公共窗口已经使用的不同 cap 改成帮助窗口 cap。

第八张UI图 `HelpScrollThumb.png` 来自 [Cocos2d-x v3官方ScrollViewBar](https://github.com/cocos2d/cocos2d-x/blob/v3/cocos/ui/UIScrollViewBar.cpp) 内嵌的12×6圆头与12×1直身，导入器只拼接原像素成12×13、下圆头翻转，不新画图片。catalog的uiImages保留原链接/两片段SHA及派生图SHA；没有把上游引擎分支冒称已确认的游戏二进制提交。来源、连续帧和实际色差见 [HelpScrollbar](../../Docs/Delivery/HelpScrollbar.md)。运行导入器时跳过字节未改变的既有输出，已有GUID保持。

目录保留 42 组、92 菜单、373 分类、562 内容页和 187 原快捷键。18 个普通组按原排序呈现；8 张缺失原图、4 个缺失旧活动组标题、10 个孤儿分类和 7 个孤儿内容页均在 `issues` 列明。原 DB 的 `help_category_id` 本次全部空，入口实际选择由调用者传原 category/menu/group ID，未匹配时进入原默认 `contents_1`。

`ArenaUiBuilder.GenerateHelp()` 生成一份 `HelpPanel.prefab`。Runtime Binder 只为当前页按 `home/help-image/<source image id>` 加载一张图，换页和关闭释放其 scope，15 秒超时不让迟到图片覆盖新页。Collector 必须消费目录的 `images[].assetPath/address`，不能用 Unity Object.name 猜回原 ID。

原片和源结构、验证回执及已知缺口见 [HelpSource](../../Docs/Delivery/HelpSource.md)。Python 实际红绿与 CLI 检验在 `.artifacts/help-review`；Unity 生成、Player、截图/音效与分发结论由本轮协调者补充，脚本测试不能替代这些验收。

## 来源配置

省略 `--source-root` 时，工具在实际读源前通过 `Tools/SourceOrigins.py` 解析 `ASTRAL_SOURCE_ROOT` 下的 `SevenEpicRaw`；显式参数仍直接指原始资源根。映射集中在 `Config/SourceOrigins.json`，缺少来源配置明确失败。模块导入和 `--help` 不要求存在外部来源，`derive_key`、`read_table` 与 `build_catalog` 继续使用调用方提供的显式输入。
