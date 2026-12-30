# 英雄卡保护锁验收

2026-12-30 · 本机 Unity 与本地测试服 · 等待验收

## 验收结果

锁定英雄后，横卡头像右上方显示一枚白色闭锁。解锁后标记立即消失。保护状态属于玩家实际持有的英雄实例，持有多份同名英雄时互不影响。受保护的英雄可以正常上阵和参加选人。

| 场景 | 检查结果 |
| --- | --- |
| 英雄列表、展开名册 | 锁定、关闭重开和解锁均随当前实例刷新。原有收藏、代表英雄和刻印档位同时可见。 |
| 英雄传送、刻印素材 | 保护状态和禁止作为素材的规则保留，锁随卡片一起变暗。刻印素材页不重复叠放旧锁。 |
| 副本与竞技场备战 | 同一份保护状态随队伍切换、战力刷新和滑动复用更新。锁图不接管点击。 |
| 模拟战基本规则 | 只在本人候选横卡显示开局时入选实例的锁。己方回合仍可选，等待对方时随卡片变暗。重连保持冻结状态。 |
| 全图鉴、公开选人信息 | 不借用玩家背包的锁。预禁用网格、已选站位、观众和对手均不显示私人保护状态。 |

## 图像核对

本机打开 `.artifacts/RosterLock/Report.html` 可切换 14 个场景与 77 个全幅视图。图像指标在同目录的 `Metrics.json`。每组对照使用同尺寸画面，叠图取通道均值，差分取 RGB 逐通道绝对差。完整保留背景、字体、立绘、边距和动画相位的差异，不将整页差分计为锁标匹配率。

- 只读原始布局 `wnd/unit_bar.csb` 的卡底为 361 × 112，闭锁图为 23 × 26。锁中心距卡底左上角向右 302、向下 38。复用工程的 `CmIconEtclock`，与原始 `img/cm_icon_etclock.png` 字节一致。图标 GUID 为 `0881250da98c518cb2ba4048a5d6f9bd`。生成入口复跑无差异。
- 名册原图位于 `.artifacts/inventory-reference` 下的 `hero-page.png` 和 `hero-roster-grid.png`。1565 × 720 四列网格中，前后仅两处闭锁分别改变 420 个像素，其余位置逐像素相同。原图与本地账号、设备安全区和队伍不同，原版网格整体起点也有偏移。
- 同时显示上阵勾、代表皇冠、保护锁和刻印时，分别验证 1280 × 960、1920 × 1080、2560 × 1080。十字名称“自由自在的佣兵赫尔嘉”完整显示，文字与上阵勾之间保留 4 个设计单位，未改变字高。报告中对应的前图是加入锁标但尚未避让长名称的中间版本。
- 备战参考来自 `.artifacts/DungeonReference/Keys/Frame09m35s0.png` 和 `.artifacts/arena-visual-rework/reference/formation.png`。素材列表参考 `.artifacts/ImprintRevision/Evidence/Ref124p1.png`。传送页仅对照通用条布局及修改前后的同一份测试数据，未取得相同角色组合的原版截图。
- [模拟战录像第二段 04:29](https://www.bilibili.com/video/BV1n7x96DETN/?p=2&t=269)用于核对己方候选卡和公开槽位。原流为 1920 × 1080、30 帧、有限范围 BT.709，按该矩阵和范围解码为全范围 RGB。选人用例只放入两名候选英雄，背景、英雄数、计时和阵位与录像不同。仅验收锁定标识和可选状态。

## 实现位置

下表路径从仓库根算起。模块行中的脚本路径相对于该模块的 `Scripts` 目录。

| 位置 | 改动 |
| --- | --- |
| `Assets/Game/Common/HotUI/HeroGradeStars.cs` 第 16、28、43 行 | 统一创建、复用和清除徽标，根据可用宽度水平收窄名称。 |
| `Assets/Game/Common/HotUI/TeamFormationBinder.cs` 第 20、251、699、718、736、751 行 | 按实例读取保护图，在队伍、战力和焦点变更时排布上阵勾及皇冠。 |
| `Assets/Game/Editor/ArenaUiBuilder.Inventory.cs` 第 170 行与 `Assets/Game/Modules/Home/Configs/HomeHeroArt.asset` 第 16 行 | 生成已有白锁的单一引用。 |
| `Assets/Game/Modules/Home` 下的 `HomeHeroArt.cs` 第 11 行、`HeroInventoryBinder.cs` 第 719–723 行、`HeroInventoryBinder.ImprintPage.cs` 第 395 行 | 先绑定名称和代表状态，再按保护状态绘制。移除单独生成的素材锁。 |
| `Assets/Game/Modules/FoundationDemo` 下的 `StartupNavigation.Dungeons.cs` 第 334 行、`StartupNavigation.TowerRoster.cs` 第 31 行、`StartupNavigation.cs` 第 648、661 行 | 向备战和本人模拟战选人提供锁图。 |
| `Assets/Game/Modules/Dungeons` 下的 `DungeonDtos.cs` 第 51 行、`DungeonReadyBinder.cs` 第 106 行 | 备战实例与锁标关联。 |
| `Assets/Game/Modules/Arena` 下的 `ArenaTower.cs` 第 53 行、`ArenaTowerBinder.Formation.cs` 第 141 行 | 普通竞技场向公共名册传入按实例索引的锁图。 |
| 同一模块的 `ArenaDraftState.cs` 第 40 行、`ArenaDraftArt.cs` 第 22–30 行、`ArenaDraftBinder.cs` 第 21、1304–1311、1460 行 | 识别本人选人快照中的保护状态并刷新名册。 |
| `Server/Host/Arena/ArenaStore.Draft.cs` 第 217–230 行、`ArenaDraft.cs` 第 284、315、323、343 行 | 将保护状态与持有实例一起冻结。同模板仅保留入选实例的标记。未锁定时省略字段。 |

回归位置位于 `Assets/Game/Tests/PlayMode` 下的 `HeroSkillEnhancementStyleTests.cs` 第 202 行、`HeroInventoryOnlineTests.MemoryPage.cs` 第 300 行、`HeroActionUiTests.cs` 第 257 行、`RosterLayerTests.cs` 第 330、390 行、`ArenaTowerPageTests.cs` 第 146、595 行、`TeamFormationLife.cs` 第 231、342、370 行和 `ArenaDraftPreviewTests.cs` 第 793 行。服务端用例在 `Server/Tests/ArenaDraftTests.cs` 第 32、112、157–207 行。

同步说明位于 Common、Home、Arena、Dungeons、FoundationDemo、Editor 与服务端 Arena 的 `README.md`，以及 `Docs/Development/ChangeLog.md` 和 `Docs/ProjectStatus.md`。本报告保存在 `Docs/Delivery/RosterLock.md`。

## 测试记录和交付范围

- 先用修改前的代码确认列表和网格缺锁、模拟战个人快照缺字段，以及多标记下长名称遮挡。截图基线为 `66b4ce314`，另列的中间版本及解锁前后状态除外。
- Unity 2022.3.62f3 图形模式专项 45/45，含日常登录入口。独立 MySQL 测试库服务端 39/39。记录见本机 `.artifacts/RosterLock/Checked/PlayMode.xml`、`DraftFinal.trx`。24 个测试用客户端文件与主工程逐一核对一致。
- 扩大回归 49/50。`EverySkillStepHasTextAndVioletListsEachEvasionIncrease` 检出 `c1073.s3` 在英雄页缺少“消耗 30 点斗志。”。以旧版源码复测得到相同差异，见 `Final/PlayMode.xml` 与 `SkillBaseline/PlayMode.xml`。本轮未修改技能文案或战斗规则，后续需单独同步英雄说明生成源。
- 本地服务已更新，进程使用的程序集与本轮发布目录摘要相同。日常入口、存活、就绪和版本接口复核通过。未改数据库结构或重置玩家进度。旧模拟战快照没有保护字段，既有对局不补写，开始新对局时读取。
- 全程仅本项目静音，未引入新音效或特效。未做安卓真机、独立客户端包或线上联调。未修改启动层，未制作正式包，未上传或切换正式服。验收后发布时需同步客户端热更与服务端。
