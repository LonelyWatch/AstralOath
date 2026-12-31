# 商店导入与窄生成

`ImportCommerce.py --catalog-only` 生成来源清单时识别已移到公共 `ItemIcon` 目录的知识罐商品纹理。两处均存在时中止，避免重复收集。图框及预制引用由[知识罐作者](../../Assets/Game/Editor/README.md#知识罐)维护。

## 2026-12-05 可复现生成与采用

完整生成顺序为QuantityUiBuilder.Generate、CommerceUiBuilder.GenerateDialogs、ShopUiAuthor.Generate及EnhanceQuantity.Generate。ShopUiAuthor的ConfigureNew负责购买角色绑定，不能只执行GenerateLook。CashPurchaseArt/RegularPurchaseArt只改所属实例，现金复用Common卡，三种energy商品取原大图。CommerceCollect只向既有收集器追加11地址并拒绝冲突，保留全部旧字段。

最终17个商店/共用输出、既有meta与依赖闭包均按SHA/GUID采用；不回写运行态字体缓存或其它meta格式。原图源、动效原内部身份与未完成视觉边界见[验收](../../Docs/Delivery/CommerceSpectate.md)。


新增 `ImportMotion.py` 只转换 `uieff_shop_iap_crystal_deco` 四件闭包，保存每件原SHA及原内部身份，输出 `Shop/Res/Effects/Motion`。协调者执行 `ShopMotionAuthor.Generate` 创建ShopMotionArt/PMA材料并窄接当前ShopWindow；地址为 `shop/motion`。不扫描或导入全effect目录，不把候选位置当已验证原版行为。ShopCapture可用 `ASTRAL_SHOP_MOTION_CAPTURE=1` 连续自然推进9秒，额外46帧不使用Seek或假时间，输出仍明确为固定报价fixture。

`ImportCommerce.py` 是本次原图与数量/购买文案的生成入口。先初始化 `Tools/ProjectEnvironment.ps1`，再执行 `.tools/character-assets/Scripts/python.exe -B Tools/Shop/ImportCommerce.py`。它只复制清单内原PNG字节、首次创建对应meta并保留已有GUID；逻辑来源 `SevenEpicRaw` 始终只读。`Config/Shop/Labels.json` 是41个稳定key编辑源，工具逐行更新 `ArenaZhHans.json` 的所属key，其余文案保持原文。

Unity作者由协调者顺序执行：`QuantityUiBuilder.Generate` → `CommerceUiBuilder.GenerateDialogs` → `ShopUiAuthor.Generate` → `EnhanceQuantity.Generate`。只生成新共享条和购买弹层、更新当前商店两预制、窄替换强化数量区；不要调用整套HeroInventory生成。新界面以用户1/88截图和2026-12-03录像00:00–01:40为依据，现金支付保持未接入。生成不代表实际截图或动画验收通过。

## 通用货币与图集目录

`ImportCommerce.py` 将 Friendship、Skystones、Flags、Energy、Gold 的原图写到 Common ItemIcon，CashFrame 写到商店 Standalone/Commerce；其他商品图保留商店归属。工具先沿用现有文件与 `.meta`，来源记录输出实际物理路径，不能因目录调整新造 GUID。对应 V2 图集收集独占目录；新增大背景、整图或帧表应保持各自取样用途。迁移后的旧逻辑路径由 `Config/NameMap.json` 保留。

## 来源根配置

`ImportCommerce.py`、`ImportMotion.py` 与 `ImportCash.py` 使用 `Tools/SourceOrigins.py`，从 `Config/SourceOrigins.json` 解析 `ASTRAL_SOURCE_ROOT` 下的既有来源；没有配置时不回退到固定本机目录。Motion 使用 `SevenEpicRaw/effect`，其余清单使用 `SevenEpicRaw` 的原始子目录。三者属于执行即生成的离线作者，不应作为纯解析模块导入；来源记录使用 ASCII 逻辑 ID，原生事件、资源地址与 GUID 保持。
