# 角色美术资源实施计划

> 执行方式：在本会话分配独立文件所有权并行实施，协调者统一接口、集成、Unity、Packages／ProjectSettings 与 Git。用户已要求按推荐方案执行且后续不再提问，疑点记录最终文档。使用 subagent-driven-development 的任务／审查流程；保留审计证据，不因流程收尾删除工作区。

**目标：**角色专属图片按 ID 归档；列表小头像固定分组；轻量角色目录不再引用所有角色图片和骨骼；各页面按用途取得及释放资源。

**架构：**复用 CharacterPresentation、IAssetService 和 BindingScope。Foundation 的 CharacterPresentation 保持 AOT，新增类型需要新母包；独立 CharacterLab 的热更 profile 保持隔离。生成的索引只包含 ID／用途／地址；缩略图组仅引用本组小图，立绘与模型各有自己的资源描述资产。现有战斗、骨骼渲染和权威结算继续复用。

**技术栈：**Unity 2022.3.62f3、UGUI、Sprite Atlas V2、YooAsset、现有 SkeletonPlayerSource、现有固定 SDK 与源表工具；不升级依赖。

**设计：**[HeroArtLayout](HeroArtLayout.md)。基线为 `25739cccd442c39eca6e4ea867f8d09e5425f186`；私有原始 Git 镜像及实际输入 SHA 见 `.artifacts/HeroRelease/HeroArtReview20261210/BaseExport.json`。

## 约束及取舍

- Main 只在逐文件实时 CAS 核对后采用。既有 12 份工作区改动保留，禁止整文件覆盖共享脏改；Main Unity 仅在确认编辑状态后刷新源码并调用已审计迁移菜单，不进入 Play、不保存或关闭用户场景，不跨聊天协调。
- 使用 `.artifacts/HeroRelease/HeroArtReview20261210/Work` 进行源代码集成；Unity 只使用本任务的 `.artifacts/UnityHeroRelease`，先同步明确基线与媒体身份。
- 原模型／图集内容、资产 GUID、切片、现有图片叶名和原名映射保持。迁移在角色根增加 Ui，不把 UI 输入混进原模型导入 manifest。
- 固定组为 `floor((数字角色ID-1)/32)`，组名 `g0031` 等；追加新 ID 不重排旧组。组成员只含 `_s`，不含宽头像。
- Wide／Card／Detail 单图独立；同角色至少两张独占技能图才合技能图集。共用技能图不复制。独立源内部地址为 `character/ui/sprite/{GUID}`，业务仍经角色 ID＋用途查询。
- 模型与立绘描述资产分别只引用自身原文、atlas 和页；角色依赖分 Model／Portrait／Effects，防一个用途依赖整个角色演出。目录、图集、包与租约分别验证。
- 不引入静态／全局角色缓存，不修改 Common／Core 稳定 AOT 接口。初版复用 YooAsset provider，零闲置角色资产缓存。
- 不自动打包、签名、切服务或关机。每批十名继续用中文提交并推送；未确认音效、录像或平台项不能写为通过。

## 接口

新增在 `Assets/Game/Modules/CharacterPresentation/Scripts/`：

- `CharacterArtIndex`：`Parse(string json)` 校验 schema1 和唯一 hero ID；`Get(string heroId)` 取条目。条目有 `id, thumbnailGroupAddress, detailAddress, wideAddress, cardAddress, portraitAddress, modelAddress`，`skills` 保存 `id, variant, address`；variant 使用 `normal/speedUp/alternate`。索引无 Unity 图片／模型对象引用。
- `CharacterThumbGroup : ScriptableObject`：`Entry[] heroes`，每项为 `id, Sprite sprite`。只含本桶小头像。
- `CharacterSkeletonArt : ScriptableObject`：`TextAsset skeleton, atlas`、`string[] pageNames`、`Texture2D[] pages`、`bool premultipliedAlpha`、`float scale`；创建所选用途的原 `SkeletonPlayerSource`，保留页名。
- `CharacterUiArt`：`CreateAsync(IAssetService assets, BindingScope lifetime)`；`AcquireThumbnailsAsync(IEnumerable<string> heroIds, BindingScope owner)`；`AcquireSpriteAsync(string heroId, CharacterSpriteUse use, BindingScope owner)`；`AcquireSkillIconAsync(string heroId, string skillId, BindingScope owner, string variant="normal")`；`AcquireSkeletonAsync(string heroId, CharacterSkeletonUse use, BindingScope owner)`。两个 use 枚举分别为 Detail／Wide／Card、Portrait／Model。
- `CharacterArtLease<T> : IDisposable` 暴露 `Value`；`CharacterThumbLease : IDisposable` 暴露 `Get(string heroId)`。租约创建子 scope，注册到 owner 与提供者生命周期；提前释放时解除登记并清空持有值。失败、取消与迟到完成都收尾，整次请求有明确总超时。
- 索引地址为 `character/ui/index`；缩略组为 `character/ui/thumbs/g####`；骨骼为 `character/ui/skeleton/{heroId}/{portrait|model}`。

## 重点回归输入

- A→B 乱序完成：A 不得回填 B；关闭／滚出时取消并释放迟到句柄。
- 多角色共图、技能变体和 Detail 缺图：生成时明确共享及现有 Card 回退，不靠运行时猜名。
- 一个角色跨多个用途：请求 Card 不引入 Wide／Skills，Portrait 不引入 Model／Effects。
- 目录迁移后重导入／重生成：不抹 UI，不重建旧 GUID，不再生成旧路径副本，不重复收集源 Sprite。
- 相同角色多库存实例、BP 全目录和观战：身份分开，图片按模板共享，只有可见行／选中项持有资源。

## 任务一：提供器、数据类型与租约

**文件：**新建上述 CharacterPresentation 类型及 `Assets/Game/Tests/EditMode/CharacterUiArtTests.cs`、`CharacterArtIndexTests.cs`。

- [ ] 先测非法索引、重复 ID／用途、非法地址、组去重及用途隔离；使用受控异步资产服务测试取消、迟到完成、owner 提前关闭和提前 Dispose。
- [ ] 在独占 Unity 镜像实际取得目标失败结果，再实现提供器。复用既有资源服务及 scope，不新增共享 AOT 能力。
- [ ] GREEN 后核原骨骼页名／scale／PMA 构造，读取请求集合与句柄释放数量；独立审查该增量。

## 任务二：迁移作者、轻索引、图集与包所有权

**文件：**新建 `Assets/Game/Editor/HeroUiAuthor.cs`、`HeroUiCollect.cs`、`HeroUiFilter.cs`、`HeroPartPackRule.cs`；改 `UiAtlasPackRule.cs`、`HotUpdateBuilder.cs`、两个图片导入器及其来源记录、`Config/NameMap.json`。不新造第二套映射。Home／Arena 元数据 Editor 作者归本任务，运行时消费者任务不改这些作者文件。

- [ ] 先测旧全目录重引用、Ui 双收集、错误分组／追加重排、重复源、Card→Wide 依赖和重导入幂等，留真实 RED。
- [ ] 按已核 UsePlan／GUID／源哈希迁移图片及 meta；补核已有 Fu 独立立绘及同用途回退。共享来源只有一份。
- [ ] 生成索引、ThumbGroup 与两类 SkeletonArt；信息来自固定角色表、源 manifest、已有原地址及基模表，逐项校验，不读取已被清空的运行时表作为唯一再生成来源。
- [ ] Packed Sprite 在所属图集 owner 中提供唯一 MainAssetCollector＋GUID 地址；独立 Sprite／描述资产只收一次。Characters 与 Shared 普通依赖排除 Ui，普通模型依赖按使用部位分包。
- [ ] 真实 Unity 检查完整索引、所有权、GetDependencies／BeginCollect、原图绑定、GUID／内容身份和重生成幂等；独立审查。

## 任务三：Home、背包、成长和召唤

**文件：**Home 的 `HomeHeroArt.cs`、`HeroInventoryBinder*.cs`、`HeroInformationBinder.cs`、`HeroRosterPortrait.cs`、`HeroPortraitSources.cs`、`SummonWindowBinder*.cs`、`SummonResultCard.cs`、`SummonPresentation*.cs`；Editor `ArenaUiBuilder.Inventory.cs` 对应元数据作者；Home asmdef。

- [ ] 将总目录保留为成长、文字、筛选及公共资源元数据，去除角色专属强引用；技能按稳定 skill ID 取图。
- [ ] 先测试现有行池、选中面板、详情／成长／结果的换项与关闭，再接异步 lease；退役登录级含纹理的骨骼解析缓存。
- [ ] 保持原 renderer、相机、构图与布局，只替换资源取得入口；可见行只持自身图像，骨骼清理先于 lease 释放。
- [ ] 召唤只加载当前精选、结果及真正展示的小模型，当前完整日语台词逻辑保留。回归原背包、召唤、领奖及立绘合同。

## 任务四：Arena、塔战、启动与旁路

**文件：**Arena 的 `ArenaDraftArt.cs`、`ArenaDraftBinder*.cs`、`ArenaDraftPortrait*.cs`、`ArenaPrebanReveal.cs`、`ArenaTowerBinder*.cs`；Foundation 的 `HomePagePreparation.cs`、`StartupNavigation*.cs` 和实际头像旁路；对应 asmdef 与测试夹具。

- [ ] Arena 元数据去除全员原图／模型与 SO 缓存，保公共特效及统计。名单只对 viewport 可见项加一行缓冲取得图片；其他槽位按实际展示持有。
- [ ] 塔战沿用现有可见行池，编队只加载实际位置的 Model；观战沿用原页面及只读模式。
- [ ] 登录预备只取得轻量表与索引。聊天、资料、回放、排行榜及奖励图标先按当前数据取得缩略组，再传给原同步头像回调，保持 Common 合同。
- [ ] 真实回归普通／观战 BP、换人、名单滚动、详情关闭、战斗往返和请求失败。编译检查抓出所有旧强引用读取，不保留空字段掩盖遗漏。

## 任务五：集成、性能与受限提交

- [ ] 用同状态／平台记录改前后加载集合、包依赖、纹理、DrawCalls／SetPass、切换时间及退出后持有量；区分 Editor 与实际 bundle／Player，未执行如实列出。
- [ ] 通过源检查、文档门禁、相关 Unity／SDK 回归及准确暂存树门禁；原场景／预制布局不因资源改造被整写。
- [ ] CAS 采用 Main，保留非本任务脏改；中文提交推送并确认固定提交的远端 CI。仅相应模块 README 写维护入口，任务过程和测量写 Delivery／ChangeLog／ProjectStatus。
- [ ] 在本次入口上继续第九批；原表歧义、未定位录像和声音边界留最终文档，不向休息中的用户追问。

独占镜像测试入口使用已有 `Tools/InvokeUnity.ps1 -Mode EditMode/PlayMode -ProjectName UnityHeroRelease -NoSync -Graphics -TestFilter '<实际类名正则>'`；`NoSync` 前由协调者同步明确的 Work 源与实际媒体，不能让工具重新带入 Main 脏树。仅相关测试先 RED／GREEN，组合及暂存树门禁在集成时执行。
