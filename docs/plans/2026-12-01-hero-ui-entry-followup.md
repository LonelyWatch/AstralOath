# 英雄页交互与 Unity Play 启动修订

依据：12 月 1 日用户本轮五组截图及明确行为说明，原片沿用 11 月 30 日录屏 01:43、01:54、03:14。截图已实际查看；技能源图与 `unit_detail` / `hud_skill` 布局仅从 D:/sevenepic 只读调查。R59 修前证据不覆盖。

## 可观察验收

- 主页进入英雄页，默认第二项（装备）高亮；切第一项后才改变选中状态。
- 第一、第二项共用一份角色属性、星级、等级上限与经验栏，显示服务端实际值，切换时无位移。
- 两个入口打开刻印说明均保持原页签；卡内点击、滚动不关闭且不触发底页，外围点击关闭，淡变和按压亮度保持。
- 长按技能说明按按钮竖直中心定位；屏幕边缘保持整组可见，关联说明卡整体跟随，松手照常退场。
- 总览技能图按原片及源节点恢复可见尺寸、边缘间距；强化页图、铜框和选中框按源图透明边界补偿对齐，不重裁原图。
- 普通交互式 Unity Play 从 GameHome 进入正常资源检查与登录；正确连接本机服务，不受批处理跳入口变量影响。本地 Editor 资源为零下载时如实显示，不伪造远端下载或在 Editor 加载远端 C#。

## 实施与验证顺序

1. 新增失败回归，保留 R59 页签切换、内部点击穿透、图标墨迹和弹板定位的实际失败。
2. 在 Binder、热更说明适配层和预制生成入口修正；不修改母包玩家代码、第三方或已有 GUID。
3. 生成受影响的共享预制，执行定向及相邻入口图形回归，并保存原片/R59/修后的截图与交互证据。
4. 单独验证 Editor 普通 Play 与批处理测试入口隔离。涉及分发时按兼容签名热更处理，未实际分发不称已升级。
5. 同步模块 README、变更日志及 HTML 验收报告；区分通过、失败、未执行与原片证据边界。

文件所有权：协调者负责 Home Binder、HeroGrowth/HeroSkillButton 生成器、HeroInventory 预制、在线页签/点击测试及交付文档；skill_tooltip_alignment 仅负责 InspectionPanel 和独立定位测试；skill_size_reference 仅负责原图量测及 SharedItemAlignmentTests；editor_entry_flow 仅负责经确认的 Editor 专用启动类和独立测试。只有协调者生成资源、运行 Unity、处理 Packages/ProjectSettings、提交和发布。

## 已定位

R59 `OpenGrowth("imprint")` 主动调用 `ShowRosterTab(false)`；关闭按钮覆盖整个模态层，而卡片缺少点击处理边界。首次绑定只隐藏第一项内容，遗漏装备高亮。说明母包布局用按钮底缘定位，热更适配可在不改 AOT 的前提下整体平移主卡与关联卡。强化页原图透明边界不对称，矩形几何居中并不等于可见墨迹居中。

Unity 正式场景默认服务地址仍为 localhost:7728，本机实际服务为 7852。正常 Play 与自动化测试模式须分开，不通过静默跳过入口掩盖服务地址错误。

## 12 月 1 日追加：菜单生命周期与数字字体

用户新增两项要求：右上菜单展开后点 X，主页竞技场/召唤/商店必须继续可点；等级及截图中 CP/速度不能逐位创建 Image，应使用原图合成艺术字字体，一个 GameText 显示整串。

菜单已真实复现：`HomeWindowBinder.HideArenaWhile` 停用导航组，`GameButton.OnDisable` 解绑普通 Bind；恢复 active 只恢复音效。采用既有 BindBack 的窗口作用域语义保留该组业务监听，不修改 GameButton 基类。修前 `.artifacts/home-menu-followup/red.xml` 首轮竞技场期待计数 2、实际 1；修后 green.xml 1/1 通过，实际 UGUI 射线点击三入口，连续三轮开关及窗口释放回归。截图为实际 prefab/Binder 的 Editor harness，回调计数不等于在线 API 导航；单独报告尚在整理，Player 未验证。

字体沿用 `EquipmentEnhancementDigits` 的既有 TMP 彩色 bitmap 流程。橙字 `HeroLevelDigits` 取 Common/HeroRoster 的 21×30 原图，0–9 加原斜杠支持单串 1/30；白字沿用 26×34 的现有字体。保留原描边、透明边、纹理像素与实例字距，不使用 SDF 重新拟合。TMP 需要的下划线支持字形只用于底层契约。Badge 保留 01/09 的 D2；其他等级与速度维持原无前导零，CP 无千分位；Lv.、Rank.、MAX 静态素材保留。

范围包含共享头像/等级徽章、宽卡等级/CP/速度、背包行、主页 Rank、总览/信息板等级上限、编队位、竞技场防守头像、战场头顶等级以及强化角标。HP/伤害与一般物品数量已是独立正确文字体系，不混换字体。Common 的 HeroLevelBadge、HeroRosterCard、NotificationBadge 契约会变，因此本次数字重构需要新母包，不能冒称 R52 母包兼容热更。无服务端数值/迁移变化。

红灯：number-fonts-red.xml 18 项 1 通过/17 失败；number-bindings-actual-red.xml 19/19 失败。前次 number-bindings-red.xml 0 项不是通过，因新增测试 meta 手写 GUID 33 位被 Unity 忽略，已只修正从未有效导入的新增 meta，既有 GUID 不变。前次 interaction-green.xml 中在线失败来自服务停止，布局零宽来自测试未激活真实入口；这些回执保留，不作为实际通过。

新增分工：skill_size_reference 负责字体生成器与字体像素测试；editor_entry_flow 负责 Common/Home/Arena/Battle 运行时数字绑定；skill_tooltip_alignment 负责共享预制生成器和结构测试；协调者负责总览/信息板、旧契约测试迁移、集中 Unity、截图自检、文档/Git 及强更包。当前整体仍未完成，后续须集中生成全部消费者，实际比对原片/修前/修后，并验证普通 Editor Play 和对应新母包。

## 材质与图形回归调查

`numeric-edit-revised.xml` 50/50 通过仅证明字体原始 RGBA/度量、绑定、预制合同和 Editor 入口隔离，不代表像素一致。严格 `SourceNumberVisualTests` 在 .855 源缩放下发现白字 +15 边界差 1px，alpha>127 覆盖少 76 像素。调查本地 TMP Bitmap Custom Atlas shader 的 UnityPixelSnap 和 alpha 混合后，保持同一字体/网格/UV，仅给测试文本换 UI/Default：mask 差 0、边界完全相同、最大 RGBA/alpha 差 1、alpha MAE 0.01575。恒定 alpha128 探针原 UI/Default 读回 128，而 TMP bitmap 为 64。原始失败与实验分别保存在 `number-visual` / `number-visual/ui-default-experiment`，不覆盖失败。两份正式字体拟采用 UGUI 标准材质，就地修改原材质 shader 保持字体、atlas、subasset ID 与 GUID；还需实际验证 Mask/RectMask2D。

`ui-isolated.xml` 27 项 24 通过，包含两项截图后坐标异常及上述字体失败。前两项的原因是截图工具从 ScreenSpaceCamera 恢复 Overlay 后未立即刷新 Canvas，修复测试恢复步骤后 `layout-after-capture.xml` 两项通过（共享头部坐标不变、卡内三处真实点击不关闭、外围真实点击关闭）；不能据此把旧回执重标为全绿。此前含完整战场的 `interaction-final` 因 Unity 原生 OOM/设备重置未产出 XML，GFX 峰值约 7.1GB；去掉整场演出的 UI 批次 GFX 约 .55GB。保留崩溃日志，完整战场和 Player 须单独验证。

本轮字体不新增音效或演出；技能说明位移、框图与菜单生命周期不改变原声音引用。音频实播不因测试按钮回调而自动视作已验。

12 月 2 日补完：直接 UI/Default 在 TMP fallback 子材质读取父 `_CullMode` 时失败；新数字适配 shader 仅 UsePass 原 UI/Default，补 `_CullMode=0`、`_Padding=-1`，不重复编写混合/fragment 程序。SVC 显式保留该 shader 四种 UI clip/alpha clip 变体。`numeric-edit-verified.xml` 55/55、`ui-verified.xml` 29/29 通过。未裁切和 stencil 对照保留原 bbox/mask；RectMask 仅把精确127↔128、差1的像素记为量化边界，原始差异照常写指标，所有 RGBA/alpha 最大误差仍限定1个8位色阶。普通 Play 与新母包仍待实测，不能外推。
