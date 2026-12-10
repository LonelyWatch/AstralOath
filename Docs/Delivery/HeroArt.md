# 角色美术按用途加载

本轮以 `25739cccd442c39eca6e4ea867f8d09e5425f186` 的 150 名角色为输入，将专属 UI 图片归入角色 ID 目录，保留图片叶名、原名映射、内容、切片和 GUID。列表小头像使用按 ID 固定的最多 32 人一组图集；宽头像、横卡和独立详情图单独收集。技能共图保留一份来源；模型与立绘分别持有依赖。[维护入口](../Development/HeroArt.md)、[设计](../Plans/HeroArtLayout.md)、[母包决策](../Architecture/Adr/HeroArtAssets.md)。

## 输入与资源身份

实际隔离 Unity 中搬迁 865 项，包括 864 张 PNG 和一份既有图集。原 PNG 与全部 meta 字节及 GUID 保持，目标无重复，旧路径无残留。300 份模型／立绘描述的 900 个外部引用与原描述中的对象 GUID、fileID、页名、PMA 和 scale 一致。原始输入及逐项审计保存在 `.artifacts/HeroRelease/HeroArtReview20261210/BaseExport.json` 和 `Home/MigrationAudit.json`。这些是隔离工程证据，主工程采用状态在最终回执中单独记录。

早期复用的 Library 含有与物理 meta 不符的历史导入身份，影响金币图集与 collector GUID。将本任务自己的 Library 可逆移入隔离区、重新导入后，两个金币 Sprite 均可正常绑定；未修改金币图片、meta、Sprite ID 或按钮来绕过问题。按真实 GUID 重生成角色采集配置后，相关合同恢复通过。

## 行为验证

已实际观察并修正乱序回填、窗口先关闭、provider 先关闭、A→B→A 迟到失败，以及跨战斗场景的头像持有问题。记录行的第一轮失败曾选错测试对象，未作为行为失败证据；更正后取得真实失败再修复。

- `Native/Runs/CollectorsFreshFinal/Tests.xml`：25 项通过，零跳过，覆盖采集、图集归属与资源合同。
- `Native/Runs/CharacterArtFlowsA/Tests.xml`：23 项通过，零跳过，覆盖头像交接、行池、资料／聊天、成长、领奖与骨骼显示释放。
- `Native/Runs/YooRealA/Tests.xml`：1 项通过，真实 YooAsset EditorSimulate 及构建依赖图。索引、头像组、横卡、立绘、模型和技能关闭后 provider／loader 归零；共享技能的两个持有者分别释放，最后归零。
- `Native/Runs/AtlasGuardRed/Tests.xml`：两项真实失败；修正已移图集的校验遗漏后，`AtlasGuardGreen` 的七项作者合同全部通过，零跳过。
- `AdoptionSafetyTests/Receipt.json`：六项临时仓库演练通过，覆盖采用前冲突、字节损坏、竞写、中断与安全回滚；没有用该演练修改主工程。

主页启动的 `HomeStartupG` 实际 16/17 通过，剩余 GM 战斗往返夹具在退出动画尚未结束时读取失活状态。改为同帧验证禁交互、等待实际关闭信号后，`UiScreensA` 中该 GM 用例通过；同轮背包筛选、召唤立绘、小模型和预禁揭示也通过。新增的资料页截图用例先暴露旧测试对动态节点名的错误反解，修正为实际 DTO 身份匹配后，`InfoScreensB` 1/1 通过并输出资料、技能和神器页面。上述修正均在夹具，没有改变产品退出动画或节点身份。

以上路径均相对 `.artifacts/HeroRelease/HeroArtReview20261210`。陈旧 Native 输入的 HomeStartupE／F 已记录为无效修后证据。实际查看了 `Native/UiScreensA/Inventory/hero-roster-filter.png` 与 `Native/UiScreensA/Summon/stage.png`，角色行与小模型有真实显示；截图不作为同姿势前后逐像素比较。资料页图在 `Native/InfoScreensB/02-hero.png`，原 PNG、布局测量和各轮 XML 保留。

## 主工程采用复验

214 份源码经实时 CAS 采用，完整操作日志位于 `MainSourceAdoption/20261210T044315d6b4bcbb`。主工程 Unity 在编辑状态手动刷新并编译，再通过已审计清单执行一次 `AssetDatabase.MoveAsset` 迁移；没有进入 Play、保存或关闭用户当前场景。独立审计确认 865 个旧路径及其 meta 撤出，864 张 PNG 与全部 865 份 meta／GUID 保持；唯一既有图集仅变更 packables 的文件夹 GUID。6 个场景、93 个预制体及其 meta 保持字节。采用前保留的 12 个路径均未被迁移过程改写；随后在两份共享状态文档中只追加本任务段，既有工作段保留在工作区并从本次索引排除。

主工程实际生成的 1,826 个新增文件、1,730 个移动后资源／meta 和 3 个既有作者输出逐 SHA 同步到隔离工程；没有使用隔离工程的旧派生 GUID 回写主工程。以这些输入执行 `MainDerivationEditA` 60/60、`MainDerivationRuntimeA` 主页17/17、`MainDerivationYooA` 真实Yoo1/1，均为零跳过。主工程移动与派生白名单见 `Arena/MainAudit.json`、`Arena/MainDerivation.json`，同步收据为 `Native/MainDerivationSync/Receipt.json`。

## 发行与测量边界

提交前将暂存树 `e538ec27f87dee1dac8b12b4526fbda807e5fa15` 导出为独立目录，逐 SHA 验证 41,555 个文件，其中 4,572 个 LFS 实体全部来自本机已核输入。正式 `Tools/CheckFoundation.ps1` 的 13 个门禁均退出 0；服务端 2,902 项中 2,755 通过、147 因未配置独立 MySQL 8.4 跳过、零失败，Node 54/54 通过。结束后所有已跟踪输入无变化、无缺失、无额外非忽略文件。首轮工作目录错误的中止记录保留，正式结果来自纠正目录后的完整 Run2。回执为 `Commit/StageCI/Run2/GateAudit.json`；本段记录在这些实测完成后补入，不改变业务输入。

本轮目标是资源目录、依赖及生命周期，现有 renderer、相机、预制布局和战斗结算继续复用。没有因为改变目录便宣称显存、DrawCalls、SetPass 或帧耗时减少。Editor 加载和依赖隔离不能替代真实打包 Player、GPU 性能和原生冷启动验证；未取得同状态前图的页面也不能声称逐像素不变。原片音画还原不因本轮资源重构被重新认定为通过。

Foundation 的 CharacterPresentation 是 AOT；本次新增类型不在现有 R70 裁剪归档内。后续分发须构建新的同源母包，不将本次代码作为兼容 R70 的普通热更。此次任务不打包、不部署、不关机。
