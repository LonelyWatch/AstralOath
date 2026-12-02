# 原版帮助系统：来源、设计与验证

2026-12-02。用户要求各页面左上角问号使用原版完整帮助，保留原文、图片、分类与翻页，不能以项目自写 FeatureNotice 代替。协调者负责所有入口接线、UIViewRegistry、collector、Unity生成、构建和分发；本子任务负责帮助目录、通用弹板、数据/最小图像导入及测试。取消关机要求继续有效。

## 实际参考与源数据

已经实际查看本轮 Original.mp4 的 132.800、136.600、140.800 秒原帧：帮助窗口内有左侧原图/正文、中列菜单标题与分类、右列大组；三列独立滚动。三次分别显示管理英雄、概要、英雄职业，均1/1页，上一页/下一页禁用。原帧2608×1200含左144黑边，有效画面2464×1200；版本与可见倍速未核实。原帧位于 `.artifacts/entry-filter-review/Native/Key*.jpg`。147.379秒关闭回装备页、148.120秒重开及149.107秒再次关闭由录像调查代理记录，具体淡变还需最终实机对照。

只读源基线为 D:/sevenepic/原始资源，不修改或整体导入该目录。复用既有严格 CDBM 结构验证方法，仅对以下五表导出：

- help_0_group.db：42组；其中type=all的18组与原片右列一致，其余为活动/模式专属上下文。
- help_0_shortcut.db：187行；help_category_id当前全部空，id保留原值，不能编造一套原版页面名称映射。
- help_1_menu.db：92菜单。
- help_2_category.db：373分类。
- help_3_contents.db：562内容页，513个去重图片标识。

解码逐项验证唯一PLPcK外层、完整头尾、无越界完整走表、声明行数/列数、schema列与严格UTF-8。最初调查在 `.artifacts/help-review/Decoded`，仅本次必要摘录；生产导入器另提供可复现入口，不依赖执行历史整批导出脚本。

中文来自既有本地 `text.zhs.json` 解码导出，五表需1498个原文key，覆盖1494个；另保留原公共上一页/下一页/页码/关闭四个key，最终目录共1498个可用原文key、缺4个旧活动组标题。原图片目前精确找到505张、总47,382,959字节，缺8张旧内容图。另有10个孤儿分类及7个孤儿内容页，按原行保留并列明，不自行拼造它们的父级或原图。此限制不隐藏原文字；默认帮助导航只沿原有效分组关系显示。内容表25个epic7://move只是原数据，本项目不执行外部跳转或代建未实现玩法。

原help_base.csb使用renew_popup_bg_alpha，框1100×688、底边16、居中；分隔线在Y632，宽1036。中列scrollview2为226×607，原点(682,24)，右列为252×607，原点(916,24)。左侧图片和页标题固定，正文单独使用520×153滚动区，前后页控件固定在底部，首尾页禁用。精确源层级保存在 `.artifacts/help-review/Source`，数据字段与实际原帧共同决定布局，不能用其它弹板比例替代。

## 采用的最小设计

采用Home内独立 `HelpPanel : UIPanelBase`，沿用Common淡入淡出、非按钮表面按压保护与scope生命周期，不修改Common来反向引用Home。面板只维护引用/显示；HelpPanelBinder负责原目录选择、页码、滚动及图片异步租约。HelpCatalog为可序列化配置模型，原id和原中文text key完整保留。

协调者消费接口约定：

```csharp
HelpCatalog.Parse(textAsset.text); // catalog address: home/help-catalog
new HelpPanelBinder(view, catalog, assets, scope, close, shortcutId);
// panel address: home/help
// image address: home/help-image/<original image id>
```

例如英雄入口使用原分类id infounit1_2，显示管理英雄。调用者选择哪个原分类由各页面上下文决定，不能把图片文件名或显示标题当协议身份。每次换页使用独立BindingScope，加载一张原图，替换/关闭即取消并释放；不让单个SO静态引用505张图并同时驻留。缺图保留原正文，不伪造同名图片。所有图片地址只指本地签名内容，不后台访问原作链接。

## 实施计划

- [x] 先写独立导入器失败测试：完整表结构、原id/中文key、父级关系与孤儿、仅必要图片、缺图记录、无外部读取/写入越界；再实现并实际执行红绿。
- [x] 先写HelpCatalog/导航失败测试：默认18组、按原分类定位、分组与分类顺序、跨页边界和未知入口回到原默认页；再实现纯模型。
- [ ] 先写HelpPanel真实预制/Binder回归：三ScrollRect、源frame/selected图和字号、上一/下一页首尾禁用、内部点击不关闭、换页图片取消释放；由协调者运行真实红后再生成实现。
- [x] 按原help*.csb和三原帧实现一个通用弹板生成器（最终截图待协调者）；已存在相同原图时复用控件/资源，局部样式采用实例覆盖，Runtime没有UI生成器依赖。
- [ ] 协调者将各页面问号接到同一窗口协调器/独立scope，加入目录与图片地址收集。最后实际截图、切页/滚动/关闭/重开，与原片及修改前一并交付HTML证据。

## 当前验证边界

已完成源表严格解码、行数和中文key覆盖/图片精确闭包盘点、源CSB解析及三原帧实际观看。协调者已取得HelpAudio.xml中HelpCatalog五项/HelpPanel三项通过，重复ID已实际验证为FormatException。最终Player、签名包或分发仍以协调者本轮交付回执为准。新增帮助不新增玩法；未实现模式仍可查阅原作说明，但查阅不意味着本项目已实现该模式。音效/开关动态需沿用项目已核原通用UI音并由协调者实听，不在静态数据通过后虚写已试听。

## 已落实现与本地回执

编辑入口为 `Tools/Help/ImportHelp.py`，数据为 `Assets/Game/Modules/Home/Configs/HelpCatalog.json`，图为 `Res/Help/Pages` 与 `Res/Help/UI`；只新建资源，不修改旧GUID或其它面板的精灵切片。三普通类位于Home/Scripts：HelpCatalog负责原表校验/原始ID查询；HelpPanel仅引用与显示验证；HelpPanelBinder负责分类、翻页和单页图scope。独立生成器为 `Assets/Game/Editor/ArenaUiBuilder.Help.cs`，协调者调用GenerateHelp后把同一预制接入各入口。

Python初始导入器缺失8/8红，严格隔离生成曾真实发现metadata输出路径假设并补回归，公共翻页key追加单项红后修复；当前 `ImportGreen.log` 10/10通过。实际主目录ImportHelp导入与不带locale的 `--check` 均退出0，证明中文必要原文快照和505张图/7张UI图可重建且字节一致。日志在 `.artifacts/help-review/ImportRed.log`、`ImportBoundaryRed.log`、`PaginationRed.log`、`ImportGreen.log`、`ImportCheck.log`。

协调者真实Unity红回执为 `.artifacts/entry-filter-review/SharedUiRed.xml`：HelpCatalog五项和HelpPanel三项均因缺model/view而失败。重复ID那项当时先被缺模型阻挡，不能说已单独证明重复数据缺陷；最终必须再次确认重复ID触发FormatException。另增 `HelpLifetimeTests` 覆盖真实prefab/registry、1/1与5页首尾、面内点击、当前页单图加载、跨页取消/关闭解绑和迟到图片隔离，属于实现后补的行为覆盖，尚不冒称已跑。

有效原分类和中文目录的完整对应在 `.artifacts/help-review/ShortcutTargets.json`。原视频英雄入口为infounit1_2；升级growth_1，觉醒growth_2，刻印growth_3，技能强化growth_4；背包概览infoinve1_1，杂物infoinve1_5，消耗品infoinve1_8，普通竞技场infoaren_1，世界竞技场inforta_1。除英雄视频入口外，页面如何选择对应原分类是本项目接线规则，不能声称五表提供了这些页面映射。

## 首次当前截图复核后的细节修正

本轮实际查看 `entry-filter-review/PanelAfter/help-hero.png` 与原帧132.8秒：左图与外框相符，但右组列表首行高约57像素，中列首行高约20像素，右白字过细、标题三角方向相反。因此不能把前八项字段通过称为视觉相符。新增HelpPanelTests记录首行留白和字体/三角方向；协调者OwnershipHelpRed.xml实际失败（padding应51却0）后才改生成器。进一步读取原TextOptions确认：help_card实际fontSize50（框高52）×.41=20.5、help_card2内容fontSize24（框高26）×.75=18、index24×.79=18.96；此前把框高误记为原字号，现明确纠正。当前预制21.32/19.5/20.54是按原片中文墨迹与项目SDF字体拟合的实例字号，不是CSB原字号。类别RGB180，分组白色。粗体依实际原帧；两个首行留白为按录像720高拟合的34/12单位，不将其冒称静态CSB属性。Cocos clockwise90的三角转换到UGUI为-90；首版误设+90现纠正。更新后重生成、绿灯及截图仍待协调者本轮实测。

同次查看还发现目录「战斗副本」与录像「战斗内容」的文字差异。现catalog保留原解包中文来源，不悄悄把视频和解包版本冲突抹平；最终报告应标明此源版本文字差异，后续按明确源版本统一，不能声称每处文字逐字相同。


实际原132.8帧右大类列有蓝色滚动提示条。追加查看136.6/140.8帧后确认已消失，不能以不同时间静帧断言它常驻。已新增原引擎图片来源和滚动短显/淡退修复，字段与真实行为用例先取得失败后才实施；最终绿灯与实拍仍待协调者执行。原图、时序依据及未确认项见[HelpScrollbar](HelpScrollbar.md)。三ScrollRect独立滚动通过不能替代该提示的验收。

12月2日13:54重新查看help-hero实图，首行间距和白字粗细的修正已可见；UiCaptureRound2/PlayMode.xml中的OriginalPagesStayBoundedAndLateImagesCannotChangeAnotherPageOrClosedPanel实际通过，覆盖真实显示/翻页/关闭生命周期。源版本目录词和滚动提示的上述限制仍然保留；字段与生命周期通过不等于任意帮助页逐像素或音效已验收。
