# UIBaseView 与预制体 Binder

锚点复核按布局归属区分固定控件与动态视觉范围。`SafeAreaLayout` 持有屏幕安全区，`ArenaDraftPortrait` 持有角色RenderTexture扩面，`BattleUnitStatusPresentation` 与 `BattleTurnHudDetails` 持有血量/伤害/护盾的实时填充，`EntryScreen` 持有下载进度；这些范围不替换成固定设计尺寸。固定英雄、按钮和文字交由已有布局owner，启动页由稳定AOT的 `EntryLayout` 统一响应尺寸变化。生成器尾部必须保留对应配置入口，不能在随后调用中写回旧比例锚点。

业务界面类继承普通 C# `UIBaseView`，不挂在预制体上。预制体根节点保留通用 `BindingMap`，按 key 保存 GameObject 或 Component 引用；C# Binder管理可热更新的界面业务。

## 项目通用命名约束

以预制体的文件名（不含 `.prefab`）为唯一命名依据，文件名与 C# 类型名大小写一致。对 `InventoryWindow.prefab`：

- View 文件为 `Scripts/InventoryWindow.cs`，类型为 `InventoryWindow : UIBaseView`，不另加 View 后缀。
- 业务 Binder 名为 `InventoryWindowBinder`，文件为 `Scripts/InventoryWindowBinder.cs`。
- 业务 View 重写 `PrefabPath` 并由 `UIViewRegistry` 注册。资源地址可继续采用 `inventory/main-window` 等稳定地址，不要求等于物理文件路径。

此约束适用于项目所有业务 UI 的预制体、View 和 Binder。通用 `UIBaseView`、`UIViewRegistry`、`BindingMap` 及加载/桥接工具保留各自职责名称；静态美术预制体不因此新增业务脚本。重命名时同步调用点、生成器、资源收集路径和测试，并移动已有 `.meta` 保留 GUID。业务脚本仍不挂到预制体上。

## 制作界面

1. 在 Unity 中双击预制体，进入 Prefab Mode。在根节点添加 `BindingMap`，或用子对象 Hierarchy 右侧的 `+` 自动创建根 Binder。
2. 对需要使用的节点点击 `+`，绑定到最近的 Binder。已有 Binder 的普通场景实例也支持此操作。嵌套 Binder 各自管理自己的子树。
3. 选择 Binder 根节点。Inspector 顶部的“绑定总数”可编辑，按 Enter 或移开焦点后生效：增加时补充空绑定行，减少时从列表末尾移除，支持 Undo/Redo；总数包含尚未填写完整的行。绑定项每行展示 key、对象引用、类型选择和删除按钮，没有逐项折叠。类型可选 GameObject 或对象上的具体组件。
4. 修改 key 为稳定业务名称，例如 `title`、`confirm`。同名节点自动生成不同 key；手工重复 key、缺失对象和外部引用仍需修正。
5. Hierarchy 的 `−` 移除对应对象的绑定。Inspector 删除单个绑定项。操作支持 Unity Undo/Redo；保存预制体以持久化修改。
6. 已绑定对象在 Hierarchy 增删按钮左侧显示绿色 Key，取自最近的 Binder；同一对象绑定多个组件时按列表顺序显示全部 Key。修改 Key 后自动刷新。空间不足时文字截断，悬停可查看完整名称；空 Key 显示“未命名”，并继续由 Inspector 提示校验错误。

Hierarchy 的增删按钮仅在编辑状态显示，运行模式下不修改绑定。普通场景中不属于任何 Binder 的对象不显示按钮；制作新界面时先进入 Prefab Mode。

## 编写与注册 View

```csharp
using AstralOath.Client.Common;

public sealed class InventoryWindow : UIBaseView
{
    // YooAsset 的稳定资源地址；对应预制体必须加入资源收集配置。
    public override string PrefabPath => "inventory/main-window";

    public GameText Title => Bindings.Require<GameText>("title");
    public GameButton Confirm => Bindings.Require<GameButton>("confirm");

    public override void Validate()
    {
        base.Validate();
        _ = Title;
        _ = Confirm;
    }
}
```

在模块启动处注册 `registry.Register<InventoryWindow>()`，然后使用 `await registry.CreateAsync<InventoryWindow>(assets, parent, owner)`。注册表从 View 记录 `PrefabPath`，统一经 `IAssetService` 加载预制体、实例化并检查 Binder。`parent` 是 UI 容器；`owner` 是拥有该实例及资源的 `BindingScope`。窗口暂时关闭用 `Hide()`，重新打开可复用实例；销毁拥有者时释放实例和资源。

`UIBaseView` 提供显示和组件访问；订阅、按钮行为、网络请求等继续由C# Binder组织，并用当前窗口的 BindingScope 取消与解绑。不要把业务类重新挂到预制体上，也不要把层级名称当作运行时查找路径。

## 图片与尺寸适配

预制体及其生成器按 [UI 通用规范](ProjectStandards.md#ui-与交互)制作。普通精灵用 Canvas 下的 `Image`。输入面板、底栏和弹窗以各自容器作为锚定基准，在 Prefab Mode 改变父容器尺寸就能检查拉伸与对齐。固定宽高、间距和偏移用设计参考单位。View 或可复用的布局组件负责计算显示位置，Binder 继续管理业务。

例如，选禁卡片的头像、等级和标记用 `Image`，独立相机渲染的阵型模型放到 `RawImage`。战斗血条和可点击的目标按钮留在 HUD，由显示代码把角色挂点投到 HUD 的局部坐标。舞台背景和角色地面阴影用 `SpriteRenderer`，随世界相机和场景排序。涉及自定义适配时，验收窗口缩放、4:3、16:9、长屏和刘海安全区，检查可见范围与点击位置。

## 页面、浮层与交互反馈

正式页通过 Core `WindowCoordinator.ShowPageAsync` 打开。窗口协调器负责替换时先关闭浮层，再解绑旧页面并取消请求。每次打开都获得新的 `BindingScope`。`ShowOverlay` 和 `CloseOverlay` 操作当前页面的命名浮层，页面、筛选、搜索、创建和密码都走同一入口。UIBaseView 继续只负责组件和显示，Binder 将恢复、轮询与事件注册到本次的 scope。

根 Canvas 配置 `GameUiFeedback` 后，触点共用点击泛光和音频输出。普通 `GameButton` 自动使用默认音色，确认、取消和返回使用对应姿态设置。TMP 输入、标准选择组件使用相同反馈。不要在业务按钮回调里再次播放通用点击声。通用预制体的独立运行可使用其既有音频引用。`OnScreenKeyboardInset` 可用于底部输入条。真机键盘具体行为需按平台复核。

业务需要留痕时按[留痕规则](OperationAudit.md)在语义操作中调用，通用运行组件不上传点击。架构边界见 [ADR 016](../Architecture/Adr/N016WiFeedOperaACB74.md)。

## 演示与内容兼容性

演示使用 `FoundationWindow.prefab`、`FoundationWindow.cs` 和 `FoundationWindowBinder.cs`。View 地址为 `foundation/foundation-window`，由 `FoundationEntry` 注册并加载。签名内容使用 schema 3，协议版本为 1。发布命令见[热更与强更构建](HotUpdate.md)。

以下三次复验记录的是 HybridCLR 迁移前的 UI 和编辑器改造。

> 下述旧 schema 2 / Lua 迁移前记录只保留历史证据；现行更新使用 schema 3 和 C# Binder，最新控件记录见 Docs/Delivery/UiControls.md。

## 预制体解耦改造验证（2026-11-11）

- Unity 2022.3.62f3：EditMode 35/35、PlayMode 6/6 通过，覆盖绑定、Undo/Redo、预制体持久化、取消与释放、激活前校验及布局保留。
- Windows IL2CPP 构建通过，实际 Player 加载界面并收到本地服务器回显（序号 105）。本次未重新验证 Android 构建。
- Inspector 已实际目检为单行展示。Hierarchy 增删有编辑器行为测试；用户正在操作预览窗口，未继续进行人工点击验收。
- ReleaseSmoke、真实 Windows YooAsset 资源包的 schema 2 签名与验签通过（8 项载荷、5 个 bundle）；Content 行为测试 10/10 通过。本地来源路径支持 TMP shader 的空格及中文，发布载荷路径的限制保持不变。
- 独立代码审查通过。本次未部署云主机或发布正式更新资源。

## 命名统一复验（2026-11-11）

基类统一为 `UIBaseView`，示例 View/Binder 按预制体名同步重命名，保留四组资产 GUID、资源地址与内容 schema 2。新增命名契约检查后 EditMode 36/36、PlayMode 6/6 通过，后者启用本地服务器回显；模块验证器 4/4 通过，依赖检查与独立代码审查通过。此次仅命名调整，未重新构建 Windows/Android Player。

## 数量与参数名显示复验（2026-11-11）

编辑器新增可编辑绑定总数与 Hierarchy 绿色 Key。回归先确认 6 项预期失败，再完成实现，最终 EditMode 41/41 通过，覆盖新增空行、尾部缩减、Undo/Redo、Prefab 覆盖与保存、同对象多 Key、重命名及最近 Binder 隔离。独立审查通过。已实际观察到 Hierarchy 绿色参数名；用户按 Escape 停止了界面操作，因此未继续人工修改总数字段。此次只修改 Editor 工具，未重跑 PlayMode 或构建 Player。

## 项目文本与按钮

在 Hierarchy 空白处或目标父节点上右键，选择 `UI/项目文本 (GameText)` 或 `UI/项目按钮 (GameButton)`；顶部 `GameObject/UI` 也有相同入口。菜单会创建可用的显示组件、设置父节点，并按需要补 Canvas / EventSystem，支持撤销与重做。Prefab Mode 创建内容限定在当前预制体内。

`GameText : TextMeshProUGUI` 本身就是 TMP 文本，`GameButton : Button` 本身就是按钮；不再额外挂原版组件。Inspector 保留官方文本排版和按钮导航/状态设置。通过 Add Component 也可添加 `UI/Game Text` / `UI/Game Button`；该入口只添加组件，不生成按钮背景和子文本，完整控件应使用右键 UI 菜单。

View 继续绑定 GameText / GameButton，普通 C# Binder 继续调用 Bind。GameText 绑定仅更新文本和语言订阅，保持 Inspector 中的换行、溢出和富文本选择；新建文本默认不阻挡射线。菜单的 New Text / Button 仅是编辑器占位内容，业务界面必须通过稳定文案 key 设置本地化内容。

关闭/销毁控件会解绑事件、取消所属操作，并执行原生 TMP / Selectable 的生命周期清理。更换通用控件代码需要按 Common/AOT 边界重新构建母包，不能只推资源热更。决策见 [ADR 009](../Architecture/Adr/N009UiControls.md)。

`GameButton` 默认不压暗底图和子项。`ColorTint` 使用默认悬停或选中色时保持正常亮度，自定义悬停和选中色仍生效。确认需按下变暗的样式在预制体上启用 `dimOnPress`，生成器使用 `GameButton.DimOnPress`。派生的纯图标按钮若无需变暗，应显式覆盖继承值。正常和按下贴图可独立切换，专用按下图不重复压暗。按钮带独立箭头等装饰时，在 `GameButton` 中为装饰指定按下贴图，共用同一原生状态，避免单独叠加事件监听。点击泛光素材与验证见[竞技场界面复核](../Delivery/ArenaUiFidelity.md)。

### 全屏子页、透明浮层和返回
同一窗口里互相替换的全屏子页交给窗口持有的 `UIPageLayers`，每页用一个铺满容器的根。只有当前页参与绘制和点击。确认、说明等浮层显式挂到当前页的浮层栈，取消后恢复该页。独立渲染的场景背景在窗口缩放时先保留上一帧，再将新纹理交给 Canvas。应在连续改变宽度的过程中验证层级和纹理首帧。
左上角返回使用 `Common/Res/Prefab/HeaderBackButton.prefab`，其 66×66 的热区与标题分开。通过 `GameButton.BindBack` 将返回动作绑定到窗口作用域；先处理最上层浮层或局部详情，再执行页面返回。各业务窗口传入自己的导航回调。顶部各币种复用 `TopBarToken.prefab` 的图标、附加标记和数值槽。

## 弹板的生命周期与按压

热更弹窗以具体 View 类型或 `UIPanelBase` 类型调用 `Show()`、`Hide()` 即会渐变；需要等待过渡时调用 `await view.SetVisibleAsync(visible)`。独立创建的弹板默认自行管理过渡。外层容器已统一控制透明度时，通过 `UseContainerTransition()` 交给该容器，例如社交弹窗的 `SocialPanel.CreateViewAsync` 和邮件窗口。AOT 的 `UIBaseView.Show/Hide` 为非虚方法，将热更弹窗上转为 `UIBaseView` 再调用会直接切换激活状态。

独立弹窗 View 可继承热更层 `UIPanelBase : UIBaseView`。页面 Binder 为父页面创建一次 `new UIPanelBase.Panels(pageScope.Token)`，每次开窗用自己的 `BindingScope` 调用 `view.OpenScoped(panels, opening)`。已有预制内的弹层用同一个控制器的 `panels.OpenScoped(panelRoot, opening)`；受状态驱动的提示用 `SetVisibleAsync(panelRoot, visible)`，判断是否正在显示用 `IsOpen`。控件输入在开始退出时禁用，遮挡层保留到淡出完成。旧开窗作用域释放时只关闭自己打开的那一代，快速重开可从当前透明度反向过渡。

默认入场 0.18 秒、退出 0.16 秒，使用不受游戏暂停影响的时钟。整板点击关闭和空白拦截区保持原亮度，内部确认按钮保留局部反馈。运行时可用 `GameButton.KeepBrightnessOnPress = true` 抑制已启用的按压暗化。该属性不会序列化，设回 `false` 后按预制体的 `dimOnPress` 配置执行。由外层窗口容器统一调透明度时，内容不再叠一重相同的整板渐变。长按技能或道具在松手时启动退出，期间不接收操作。业务生命周期结束会马上释放弹层和订阅。

2026-12-03 BannerAnchorAuthor 同步 FeatureNotice/SourceConfirmation 两生成入口的正文布局：保存只合并已测5个Rect四向量及原GO上的2个通用布局组件，不重建GUID或整个预制。默认正文区域随实际父宽高变化，标准拉伸/中心Y；独立源和Mail/Shop消费者四比例节点实测2/2通过，未改文字、按钮或原淡入业务。
