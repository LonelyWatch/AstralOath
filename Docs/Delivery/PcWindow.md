# PC 默认窗口与等比缩放

用户在2026-12-10明确要求默认2348×1320，拖动窗口只允许等比，全屏除外。本项以这组尺寸和交互规则为依据，不属于原游戏界面美术还原；界面素材、字体、预制节点和服务器均未修改。

## 最终行为

- Windows Player 启动时请求2348×1320的游戏客户区，标题栏／边框另计。工作区不足则按587:330等比缩小并居中；显式尺寸启动参数优先，仍受窗口比例约束。
- 四边和四角拖动固定对应对边，按整个拖动起点选择主轴，不按每帧重新选轴。最大化、恢复及程序改尺寸沿用同一限制。
- 比例基准是587:330，不能直接替换为16:9；任意整数尺寸按最近像素取整，允许求值轴半像素内的舍入。2348×1320默认值本身无误差。
- 全屏／无边框全屏不锁比例，回到普通窗口后恢复约束。Editor 不创建窗口钩子，Game视图分辨率仍由编辑器自身选项管理。

## 原状态与修改后证据

修前项目默认1280×720。独立真实Win32自有窗口在没有策略时，从默认形状改为1234×777，实际客户区仍为1234×777，比例错误；这是实际原生行为RED，不是缺类编译错误。[基线数据](../../.artifacts/PcWindow/NativeProbe/BaselineRed.json)

固定最终产品源码的真实Win32窗口22/22通过、0漂移。实测Windows 11、x64、DPI144、工作区3840×2088，默认客户区2348×1320，外框2370×1376；1234×777请求修正为1234×694。八边、最大化恢复、吸附尺寸、额外12像素非客户区、全屏1001×700自由尺寸、WndProc归还和后接挂钩链均实际检查，测试自有窗口和进程已退出。[逐项原生数据](../../.artifacts/PcWindow/NativeProbe/ProductFinal.json) · [源码与命令指纹](../../.artifacts/PcWindow/NativeProbe/ProductFinalReceipt.json)

纯几何实际NUnit先43失败／3通过，后46/46通过；中途重复取整导致2500→2499的失败已针对修复。Unity 2022.3.62f3实际读取项目配置，修前48通过／1失败（默认宽度1280），修改两个配置值后49/49、0跳过，包含46几何例和3配置／Editor隔离例。[Unity RED](../../.artifacts/PcWindow/UnityRed.xml) · [Unity GREEN](../../.artifacts/PcWindow/UnityGreen.xml) · [几何记录](../../.artifacts/PcWindow/Math/Completion.json)

检查现有消费者时还发现Common的F11首次回退仍写1280×720。新增初始回退合同测试取得真实1例失败后，同步为2348×1320；最终Unity组合50/50通过、0跳过，不将前后多轮数量累加。该用例核初始字段合同，不声称在Editor实际按F11切换了Player全屏。[F11回退RED](../../.artifacts/PcWindow/F11Red.xml) · [最终Unity结果](../../.artifacts/PcWindow/UnityFinal.xml)

另按`UNITY_STANDALONE_WIN;ENABLE_IL2CPP`条件直接编译三份实际源码并引用本机UnityEngine.CoreModule，0警告／0错误。该检查确认条件分支和回调属性可编译，不等同于IL2CPP Player运行。[编译日志](../../.artifacts/PcWindow/RuntimeCompile/Build.log) · [只读风险审查](../../.artifacts/PcWindow/RuntimeReview.json)

以上窗口尺寸用原生GetClientRect／GetWindowRect测量；自有窗口没有游戏画面，未把几何数据称为完整游戏截图或视听验收。本项没有音效或动画资源，音效／美术对照不适用。

## 修改位置

- `ProjectSettings/ProjectSettings.asset`：仅defaultScreenWidth、defaultScreenHeight两值。
- `Assets/Game/Common/DesktopDisplayMode.cs`：保留现有F11所有权，同步首次返回窗口的两项回退值。
- `Assets/Game/Bootstrap/PcWindow.cs`：Windows Player进程所有者、10秒有界发现、全屏状态与退出清理。
- `Assets/Game/Bootstrap/WindowsAspect.cs`：进程内WndProc、客户区与边框换算、原生窗口约束、链式归还。
- `Assets/Game/Bootstrap/WindowAspect.cs`：纯几何与默认常量。
- `Assets/Game/Tests/EditMode/PcWindowTests.cs`、`WindowAspectTests.cs`：项目配置、Editor隔离与几何回归；以上新源均带新meta。
- 同批维护Bootstrap README、HotUpdate、ChangeLog、ProjectStatus；准确位置、SHA和提交回执见`.artifacts/PcWindow/Files.json`与`Completion.json`。

实现采用[WM_SIZING](https://learn.microsoft.com/en-us/windows/win32/winmsg/wm-sizing)的外框矩形，保留[SetWindowLongPtr](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowlongptrw)的前序窗口过程及生命周期；不在原生回调调用Unity API。

## 发布与未验范围

本轮不打包、不签名、不分发，不控制现用Editor／客户端／服务。配置和新Bootstrap AOT能力须随下一次新母包生效。尚未运行最终Unity IL2CPP Player、真实Alt+Enter异步切换、人工鼠标拖动和跨显示器DPI迁移；这些不能由本次Editor、原生自有窗口或编译通过替代。下一次用户要求打包时须对同源Player执行这些检查，当前R70不含本修订。
