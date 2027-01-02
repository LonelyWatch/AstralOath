# Core

线性空间的骨骼预乘贴图在半透明边缘逐像素还原颜色再插值，避免眼、鼻和嘴附近的白边。不透明区继续单次采样。[着色器](Skeletons/Resources/AstralOathSkeleton.shader) 随内置 Resources 发布，编辑器验证后还需随下次母包在目标图形接口复测。

[LoginReturn](LoginReturn.cs) 是一轮登录独占的确认信号，停止旧业务后即作废。所有者及释放顺序见[会话生命周期](../../../Docs/Architecture/Adr/SessionReturn.md)。

骨骼播放器可选实现 `ISkeletonRegionModifier`。每帧在求出当前附件顶点后回调槽名、骨骼空间坐标缓冲和有效长度。调用方只在回调内原位调整指定槽位，不能保留缓冲、改动源附件或 UV。传入 `null` 或释放播放器时清除回调。

CurrentPresentation 保存当前表现归档标识。只有编辑器编译提供 Workspace 工厂和 IsWorkspace，业务层据此区分本地资源与签名归档。

骨骼来源 `SkeletonPlayerSource` 保留原五参数构造，另以可选材质模板构造支持原怪物的遮罩Shader。`TemplateMaterial` 是来源所有者借出的资源；每个播放器按纹理／混合方式克隆自己的材质，关闭时只销毁自有克隆，不修改或销毁借入模板。普通英雄不传模板，仍沿默认材质路径。模板身份纳入消费端缓存键；模板与纹理须在播放器释放后才归还资源作用域。该公共构造／属性属于稳定Core的AOT边界，后续发行必须匹配新母包，不能只上传业务热更程序集。

骨骼播放器通过可选的 `ISkeletonBoneMatrix`、`ISkeletonMaterialOwner` 提供只读矩阵与材质所有权证明。`SkeletonBoneBind` 保留完整仿射变换，`SourceLayerOrder` 仅管理调用者明确拥有的特效排序租约；业务自身持有并释放调用作用域，不把身体、共享或持久化材质转交给排序器。没有过场所有权的模型环境不提供外部 plane。接口与 shader 的母包边界见[源 CFX 决策](../../../Docs/Architecture/Adr/SourceCfxLayer.md)。

场次作用域释放后，业务通过可选的 `IAssetCleanup` 交由资源提供者收尾。提供者跟踪尚未完成的场景回滚和迟到资源释放。仅 EditorSimulate 增加 Unity 未用资源清理。当前实现、场景回收和母包边界见 [ADR 019](../../../Docs/Architecture/Adr/AssetCleanup.md)。

本轮增加不可变 `CurrentPresentation`、只读 `IReplayArchives` / `IReplayArchiveLease` 与 `IAppShutdown`。身份来自当前已验签内容；公共层不读取业务配置、不执行历史业务 DLL。`ServiceRegistry.AddBorrowed` 显式借用启动层拥有的资源服务，避免业务作用域结束时先销毁仍被战斗场景使用的包。正常退出先等待业务清理；强制 Editor Stop 有同步停显与所有权回收路径。失败卸载保留句柄允许重试，不以取消后的待机帧代替卸载成功。真实回归及尚未执行的原生验证见[本轮记录](../../../Docs/Delivery/EntryUiReview.md)。

Core 提供绑定生命周期、资源接口、窗口协调和项目节点名称边界，不引用业务模块。骨骼播放位于独立 Skeletons 程序集；它只通过 Core 的 `NodeLabel` 规范自建层级标签，不改变原版骨骼、动画或图集内部身份。

`NodeLabel.Format/Path/Original` 使用 `Resources/NodeLabels.json` 的持久映射；SubsystemRegistration 清空缓存。相同原名在各生成器和运行时入口产生同一规范名，BindingMap key 不改。动态身份只能格式化后成对比较，不能依赖 Original 反解未知 GUID。原节点、规范节点及 C# View 精确保留表随命名迁移同步，见 [ADR018](../../../Docs/Architecture/Adr/ResourceNaming.md)。

本轮 NodeLabel 26项、来源桥接集中59项已通过；真实运行时两张表和项目路径表另有完整数据校验，物理迁移及最终 Player 状态见 [实施记录](../../../Docs/Plans/UiNameRepair.md)。

2026-12-02稳定启动层UISkeletonPortrait在释放自有RT前先清除自有stage内匹配的Camera.targetTexture（包括inactive），随后禁用/销毁stage并释放RT。此修复来自普通Editor登录到主页后停止Play的实际错误，PortraitTargetTests覆盖正常OnDisable、直接Release及重复调用。属于AOT，旧母包签名成功不能承载该修复，须重编新母包再验。

## 国际服缺失英雄首批十人接入

本批随角色加载接入可选IAssetCleanup接口，由具体资源提供者持有收尾任务。调用者取消等待不丢弃底层清理，加载、卸载和资源释放按同一所有权串行。接口属于AOT，分发需新母包。见[接入记录](../../../Docs/Delivery/HeroReleaseBatch1.md)。
