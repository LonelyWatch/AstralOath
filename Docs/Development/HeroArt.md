# 角色美术目录与加载

角色专属 UI 图片位于 `Assets/Game/Modules/CharacterPresentation/Res/Characters/C####/Ui`。`List` 保存列表小头像，`Wide` 保存横向头像，`Card` 保存横卡，`Detail` 保存已有独立详情图，`Skills` 保存专属技能图。原文件名、原名映射、切片和 GUID 保留。共享技能图只保存一份，不按角色复制。

目录、图集、资源包和持有范围是四个不同约束。小头像按 `(角色数值 ID - 1) / 32` 固定分组；追加角色不会重排旧组。Wide、Card、Detail 独立收集；多张专属技能图按角色组成小图集，单图保持独立。目录本身不保证加载或显存减少。Unity 对图集中素材的加载关系见[官方图集工作流](https://docs.unity3d.com/2022.3/Documentation/Manual/SpriteAtlasWorkflow.html)。

## 生成入口

维护角色、技能及原始媒体清单，执行既有角色、战斗 HUD 与竞技场素材导入器后，在 Unity 执行 `AstralOath.Editor.HeroUiAuthor.Generate`。该入口生成字符串索引 `character/ui/index`、缩略图组、Model／Portrait 描述和 Foundation 采集配置；不从已瘦身的 Home／Arena 目录反推原资源。

一次性搬迁使用 `HeroUiAuthor.Migrate` 读取 `ASTRAL_HERO_UI_MOVES`，也可使用 Unity 菜单 `Tools > Characters > 迁移角色 UI 资源（选择审计清单）`。清单逐项包含源路径、目标路径、GUID、资源与 meta 的 SHA-256。所有输入先校验，再由 `AssetDatabase.MoveAsset` 搬迁，最后生成索引。已在目标位置的资源也必须符合清单中的内容及 meta 哈希；图集经作者重生成后，旧迁移清单会被拒绝，不能借重试覆盖后续人工修改。Play Mode 不允许迁移。正常追加角色只执行生成，不反复执行历史搬迁。

每个 Sprite 内部地址使用原 GUID，公开消费入口使用角色 ID 与用途。不要从中文角色名、文件名规律或目录扫描猜测运行地址。更新 `NameMap` 与来源清单后，重导入不得复建旧路径副本。

## 使用与释放

登录拥有 `CharacterUiArt` 的轻量索引；窗口、可见行、选中项分别拥有显示租约。Home／Arena 元数据仅保留文字、数值和共用装饰，不再直接引用全体角色图片或骨骼。

- `AcquireThumbnailsAsync(ids, owner)` 在单次请求中按缩略图组去重。同组的多个显示租约由 YooAsset 共享底层提供器。
- `AcquireSpriteAsync(id, use, owner)` 区分 Wide、Card、Detail。
- `AcquireSkillIconAsync(id, skillId, owner, variant)` 使用索引登记的技能与变体。
- `AcquireSkeletonAsync(id, use, owner)` 区分 Model、Portrait，保留原页名、PMA 和 scale。

租约不得以登录级静态缓存保留纹理。关闭、换人或滚出后，先清理 Image、RawImage、模型和材质，再归还句柄。`BeforeRelease` 同时覆盖资源提供器先关闭的路径；通过 `CharacterArtBinding.IsCurrent(request)` 判断具体请求身份，避免 A→B→A 时旧 A 清掉新 A。不要仅比较 Sprite 或角色 ID。异步请求同时遵守窗口取消与提供器超时，迟到结果不得重新显示关闭窗口。

战斗 HUD 的玩家头像通过 `BattleOnlinePlayers.OwnArtwork` 交给 `BattleOnlineLaunch`。返回页面不会提前归还；场景成功卸载后统一释放，卸载失败则保留到重试成功。交接前被拒绝的请求仍由调用者释放。

## 构建边界

Foundation 继续保持 CharacterPresentation 为 AOT；独立 CharacterLab profile 的热更清单保持原有隔离。新提供器、租约和 ScriptableObject 类型属于本次新增的 CP 定义，必须随新母包发布。现有 R70 的实际裁剪 CP DLL 不包含这些定义，补 AOT 元数据不能创造缺失的代码。不得把本轮代码和资源作为兼容 R70 的普通热更分发。

后续平台母包应执行原有 HybridCLR 生成、缺失元数据检查、裁剪后归档和原生冷启动验证。EditorSimulate、构建图、编译或资产依赖通过均不能替代 Player 结论。母包构建与分发状态见[热更文档](HotUpdate.md)，设计依据见[架构决策](../Architecture/Adr/HeroArtAssets.md)。
