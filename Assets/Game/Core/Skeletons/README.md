# 稳定骨骼播放桥接

本轮骨骼自建GameObject显示名使用Core NodeLabel边界，原骨骼/bone/page/animation ID不变；节点查找与原资源纹理身份分别处理。规则与迁移进度见[实施记录](../../../../Docs/Plans/UiNameRepair.md)。

本目录独立 AOT 程序集 `AstralOath.Client.Skeletons`，静态引用隔离后的官方 Spine 2.1.25 / 3.8 core；无业务程序集引用，不装旧版 spine-unity。新增或修改本桥接能力需重新构建母包。

`SkeletonPlayerFactory.Create(source, parent)` 只根据 JSON 的 `skeleton.spine` 派发。source 包含标准 JSON、atlas 文本和以 atlas 页名为键的纹理映射。同一 SkeletonPlayerSource 缓存不可变解析数据；Prepare 可在进入交互前预解析。每实例仍有独立骨架、AnimationState、皮肤选择、变形和事件队列；不共享可变播放状态。源对象及借入纹理由调用场景持有，退出时释放，不使用全局静态缓存。坐标单位由 source.Scale 控制，默认每像素 0.01 Unity 单位。

资源调用方必须保持纹理资产句柄的 BindingScope 存活。播放器拥有自己的 GameObject、Mesh、Material；Dispose 不释放借入的纹理。创建失败回滚自有对象；Dispose 可重复调用。所有 API 在 Unity 主线程调用。没有自动 Update、异步任务或全局注册，Binder 在自己的生命周期内调用 Tick，并在关闭时 Dispose。

`SkeletonPlayerSource` 保留原五参构造，另有六参重载接收借入的 `Material template`，以只读 `TemplateMaterial` 暴露。模板用于原素材指定的特殊骨骼 shader；每个播放器按实际图集页与 blend 创建自己的材质克隆，保留模板 shader、附加纹理、属性、关键字和队列。克隆的 mainTexture 指向当前原图集，PMA／PmaSrgb／RGB 混合因子仍按既有播放参数设置。`OwnsMaterial` 只识别本播放器的克隆；Dispose 不改动或销毁借入模板及其纹理，调用方须将这些资产句柄保持到播放器释放。空模板沿用原默认 shader 和行为。本项稳定 AOT 接口能力需要后续新母包，不是仅替换热更程序集即可分发。

TryGetBonePose 返回官方内核计算后的只读局部位置（已按 source.Scale 缩放）、局部角度和缩放，用于镜头表现；全局 Flip 不改变局部 pose，查无骨骼返回 false，释放后查询抛 ObjectDisposedException。Play 接受动画名、循环及混合秒数；Pause 只阻止 Tick；Stop 清除轨道并回到 setup pose。Seek 取消当前混合、从 setup pose 计算指定时刻且不触发动画事件；循环动画时间按 duration 取模。事件只用于表现，禁止结算战斗或发奖；回调切换播放、停止或释放后，不继续派发先前播放批次的剩余事件。

2.1 使用原生 RegionAttachment/MeshAttachment/SkinnedMeshAttachment 的世界顶点与 Flip 继承。3.8 使用原生 RegionAttachment/MeshAttachment 和 SkeletonClipping；骨架 DrawOrder 原样进入连续材质段，A/B/A 不合并成 A/A/B。Atlas 的裁切和 0/90 度旋转 UV 来自原生 attachment，再将 V 坐标转成 Unity 坐标。固定 3.8 core 的 RegionAttachment 不支持其它旋转角度，桥接对此显式抛出 NotSupportedException，避免静默错图。

`Resources/AstralOathSkeleton.shader` 是母包内置 URP unlit shader，支持 straight/PMA atlas、normal/additive/multiply/screen、slot/attachment tint 和 3.8 two-color tint。PMA 由调用方显式指定，不从纹理内容猜测。Atlas 纹理导入器负责过滤、wrap、色彩空间；桥接不修改借入纹理。Linear 项目中对 sRGB PMA 输入先取消 sRGB 预乘，再在线性空间重新预乘。PMA 输入应保留源 RGB，导入器关闭 alphaIsTransparency。2.1 官方 core 的 normal/additive 字段仍由官方读取。SCSP 2.1 额外的 multiply/screen 槽位由桥接在同一份不可变解析缓存内读取命名 blend 字段，并复用 3.8 已有材质配置。席可的立绘实际包含 multiply 的 `1/hairs` 槽位。本次桥接变更需要重新构建 AOT 母包。

母包骨骼材质允许离屏特效给 RGB 与 alpha 分别指定混合因子。竞技场确认光在实例材质上启用，普通骨骼仍使用默认覆盖行为；加色层只累加亮度，避免后续 UI 合成把光误当作遮罩。竞技场源骨骼的 sRGB 颜色转换与粒子的柔光衰减也仅对该实例启用。

联机预载可以在主线程调用 `SkeletonPlayerFactory.PrepareAsync`。调用时先读取图集页的纹理引用和尺寸，之后只在工作线程解析托管骨骼数据。同一来源用同一份解析缓存。预载调用方保留资源句柄并管理并发与取消，实际网格、材质和动画播放仍在 Unity 主线程。Unity EditMode 验证 2.1 和 3.8 在图集页未声明尺寸时也能复用此缓存。新接口属于 AOT，交付需重新构建母包。

本桥接不是 Canvas Graphic，Root 使用 MeshRenderer，需要场景 Camera，或由上层将相机 RenderTexture 显示到 UI。EditMode 测试验证动画/几何/生命周期/材质配置；shader 最终像素、真实资源画面及 Windows IL2CPP 播放另做验收，不以编译或合成测试代替。

## 2.1 动画状态约定

零混合时间的 Play 从所选皮肤的 setup pose 开始，清除前一个动画未覆盖的骨骼、附件和 FFD；显式正混合时间由官方 AnimationState 求值，并通过实例私有补充时间线让目标遗漏的骨骼、颜色、FFD 和 IK 按混合权重收敛到 setup；附件、翻转、绘制序在中点离散切换（项目桥接策略，并非原作时长证据）。原始已键曲线不修改。已有轨的迟首 key 只在进入首轮前补 setup，后续循环保留源尾帧保持语义。Seek 从 setup pose 求目标时刻，附件时间线从起点参与计算，跳过的事件不补发。皮肤和全局翻转在这两条路径中保留。

切换皮肤保留当前骨骼姿态、混合进度、颜色、绘制顺序和显式隐藏状态。同一附件对象（包括共享 default 回退）保留已有变形；不同对象按当前有效动画重新计算该网格的变形。新网格不回放换肤前的逐帧混合历史，也不继承已经退出的历史动画未被当前动画定义的跨网格变形。播放结束后切换皮肤仍保持末帧，不重新启动播放或再次触发完成事件。

2.1 的缺失命名附件在源对象解析结果中使用不可变、不可渲染标记，与动画显式设置的 null 区分；补全 skin 查询时复用原附件对象，不修改导出的 JSON、图集、第三方源码或用户可选皮肤列表。新网格变形在临时 Skeleton 求值，不把同一混合权重再次应用到当前骨骼。

针对性回归见 `SkeletonAnimationIsolationTests`，覆盖实际三角色的全部 1,017 组动画切换、定位、皮肤、翻转、混合和事件边界。54 帧 GPU 前后对照工具为 `CharacterAnimationVisualTests`；详细结果与局限见 `Docs/Delivery/AnimationCorrectness.md`。
2026-11-13同源解析复用见 SkeletonSourceReuseTests；来源相同的实例需要验证不同播放时间、翻转、换肤和一方释放不影响另一方。该变更与源预热接口需重新构建AOT母包。


2026-11-13：非循环片段自然完成后保留可混合的尾轨，公开动画时长保持原值，Complete 只发一次；Seek 清除混合且不伪造事件，Play/Stop 可替换尾轨。缺键元数据按实例/片段缓存，每次播放的轻量包装绑定自己的 TrackEntry，使用实例 DefaultMix 避免唯一包装的 pair 字典持续积累。Dispose 清理缓存，不能向共享 ParsedData 写入播放状态。真实三角色尾姿态、双版本合成源、迟首 key 循环、FFD 和重复播放事件回归见[战斗表现修复](../../../../Docs/Delivery/BattPresentatiFiB2B9.md)。此适配属于 AOT，发布需新母包。


正混合期间，2.1 前轨末帧可反复施加旧附件。桥接按目标当前有效 key 保持附件/翻转，只在附件身份不同时赋值，避免同对象重复赋值清空 FFD；原 key 跨越和事件仍使用真实 lastTime。必须以多帧推进检查收敛，不允许用一次大 Tick 或最终 Seek 作为唯一验收。

2026-11-13：shader增加默认1的 `_PresentationBrightness/_PresentationOpacity`，只由实例PropertyBlock控制，不改共享材质。normal/additive/multiply/screen需要实际GPU像素回归，GPU夹具必须提供真实骨骼所需UV1暗色顶点流。死亡精确绑定当前Renderer，复活不扫描延迟销毁对象。原挂点局部pose继续供镜头解释；骨架空间挂点应包含父骨平移/旋转/缩放并再由Root变换到Unity世界，不能用局部X/Y替代。此类契约与shader改变需要新母包，详见[血条与死亡交付](../../../../Docs/Delivery/HealDeaPresentatA93E.md)。

Spine 2.1 的重复插槽颜色、骨骼缩放与旋转轨分别用 `astralOathSlotColorTracks`、`astralOathScaleTracks` 和 `astralOathRotateTracks` 保留源顺序。旋转角度不随模型缩放，每条轨道自其首个关键帧起独立混合。载入旋转扩展前，母包需要包含支持版本 6 的 Spine21Json。标准轨先应用，额外轨按相同权重逐条生效。母包中 AstralOath.Client.Skeletons 须具备相应读取能力。[第 41–50 名角色验收](../../../../Docs/Delivery/Roster4150Assets.md)

战斗技能的角色淡入淡出使用实例属性 `_SkillBodyOpacity`，默认 1，与 `_PresentationOpacity` 相乘，同时作用于预乘 RGB 与 alpha。这样原有隐身、死亡渐变能与技能源图的角色可见性同时生效。缪伊所用的 200 毫秒目标淡出见[源图与实战验收](../../../../Docs/Delivery/Ros4150Presentat602F.md)。
