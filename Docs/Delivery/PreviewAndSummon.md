# 技能预览与召唤资源报错

## 2026-12-08 调查依据

用户附件分别显示技能演出工具的「当前 Unity 缺少独立预览场景所需接口」与召唤页 `summon/skill-catalog` 的映射、加载、卸载错误。原附件副本保存在 [预览提示](../../.artifacts/PreviewApiFix/Before.png) 和 [召唤报错](../../.artifacts/SummonCatalogFix/Before.png)。这是工具与资源加载故障排查，不改变原版画面、技能时序或音效；原作视听对照不适用。

预览代码将 `EditorSceneManager` 别名指向项目的 `NameScenes`，五个内部接口因而向包装类反射，全部为空。主工程 Unity 2022.3.62f3／D3D11 实测 [首次四例失败](../../.artifacts/PreviewApiFix/MainRed/Results.xml)。反射改为 Unity 原生类型后，接口测试通过；另外三例实际加载继续暴露角色分包未初始化的 `KeyNotFoundException`，保留 [中间失败](../../.artifacts/PreviewApiFix/MainGreen/Results.xml)，不能把消除第一条提示当作预览完整恢复。

召唤日志明确激活资源版本 66，其签名清单只有 `summon/window`、`summon/presentation` 和 `summon/iseria-skill`；当前源码后来新增的目录与萝菲技能不在该签名内容中。当前源 collector 已注册目录，无须重复生成或修改旧签名文件。旧内容缺少可选目录时，现有 Binder 会回退到独立预览；但在异常被捕获前，SDK 已为无效地址创建失败句柄并输出三条日志。[来源、清单及代码核对](../../.artifacts/SummonCatalogFix/Investigation.json)

## 验收状态

召唤相关修复仅在 `YooAssetService.LoadAsync` 创建句柄前检查当前清单，地址缺失仍抛出 `InvalidOperationException`，不将必需资源错误改成成功或空值。当前 EditorSimulate 缺失地址与实际 R66 的 `summon/skill-catalog` 均已完成真实红绿：

- [首次测试设置失败](../../.artifacts/PreviewApiFix/YooRed/Results.xml)：计数器把 SDK 的 HashSet 当作非泛型 ICollection，尚未请求缺失地址；不计作业务 RED。回归改为读取其 Count，未修改 SDK。
- [目标错误 RED](../../.artifacts/PreviewApiFix/YooRed2/Results.xml)：2/2 均因 SDK 的无效地址 Error 失败，包含用户原 R66 的相同地址。
- [修后 GREEN](../../.artifacts/PreviewApiFix/YooGreen/Results.xml)：2/2 通过、零跳过。两种模式都保留失败异常，但没有 SDK Warning/Error；provider、loader、handle 均 1→1，既有资源仍可读，最后正常释放 runtime。

预览最终定向 [6/6 通过](../../.artifacts/PreviewApiFix/MainGreen2/Results.xml)，包括三张实际技能图的渲染、回退画面和独立场景数量恢复，以及目录解析两例。扩大到全部技能时间轴、角色共享源缓存与召唤目录，主工程 D3D11 [63/63 通过、零跳过](../../.artifacts/PreviewApiFix/EditRegression/Results.xml)。接口故障与后续分包初始化故障均已消除，不以反射字段非空代替真实演出测试。

最终 PlayMode 组合 [8/8 通过、零跳过](../../.artifacts/PreviewApiFix/PlayRegression/Results.xml)，涵盖缺失地址、取消中的延迟加载、关闭父 runtime 与回滚卸载失败后的重试；前述 2 项缺失地址包含在 8 项中，不重复累计。`node Tools/check-docs.mjs --staged` 检查 15 路径零错误，`node Tools/Validate.mjs --staged` 检查 25 程序集零错误。

旧 `.artifacts/UnityProject` 镜像还存在过时 Replay 接口编译错误，该次启动没有执行测试，不计作业务失败；随后均在主工程运行测试，保留原六份字体／材质／导入设置改动。没有打包、修改签名内容或部署服务。新增萝菲预览不因本次消除报错就自动加入旧 R66，仍需当前源码内容或新发行包。资源服务位于稳定启动层，Player 启用本次守卫须重新构建母包；本轮不自动打包。未人工操作完整召唤页或试听音效，本次验收范围为实际资源 API、独立预览渲染和生命周期。

## 修改位置

- [SkillTimelinePreviewSession.cs](../../Assets/Game/Modules/BattleScene/Editor/SkillTimelinePreviewSession.cs)：五个反射目标、NameMap 路径解析、选角资源作用域与释放顺序。
- [BattleHudPreview.cs](../../Assets/Game/Modules/BattleScene/Scripts/BattleHudPreview.cs)：仅 Editor 的 `PrepareEditorRoster`，复用分包与既有 `ReadRoster`，不运行权威战斗或等待未来帧。
- [YooAssetService.cs](../../Assets/Game/Bootstrap/YooAssetService.cs)：`LoadAsync` 的当前清单预检，不改公共服务接口。
- [BattleSkillTimelinePreviewTests.cs](../../Assets/Game/Tests/EditMode/BattleSkillTimelinePreviewTests.cs)、[SummonCatalogTests.cs](../../Assets/Game/Tests/EditMode/SummonCatalogTests.cs)、[YooLocationTests.cs](../../Assets/Game/Tests/PlayMode/YooLocationTests.cs)：原生接口、用户拉斯 S1、源目录与真实缺失地址回归；两个新测试带各自新 meta，既有 GUID 保留。
- Bootstrap、BattleScene、Summon 模块 README 和技能编辑器专题记录维护入口；ChangeLog、ProjectStatus 记录本轮范围。没有修改场景、预制、源演出图、collector、签名清单或业务规则版本。
