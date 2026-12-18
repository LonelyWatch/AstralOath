# 2026-12-19 好友、资料卡、英雄和誓约召唤画面复核

本轮以 `e3e7014fb` 为修改前基线。视频取自用户提供的 `E:/2026-12-19 01-50-26.mp4` 和 `E:/2026-12-19 02-15-36.mp4`，按 BT.709 限幅转全范围 RGB，使用 2348 × 1320、60 帧的时间轴。项目画面由 Unity 2022.3.62f3 渲染。工作机可打开 `.artifacts/Review/Detail.html`，在 18 组画面中切换原片、旧版、新版、叠图与差值。独立宽窄屏和查找方式没有同尺寸原片，缺失的旧图在页面中标明。原片、截图、日志、临时数据库均留在提交范围外。

## 画面和操作

- 第一段 12 分 13.5 秒至 12 分 38.5 秒。好友目录重排头像、问候框、搜索栏、申请数与方向键。头像金边移到圆形遮罩之外，气泡尖角接入底板，长问候单行省略。左右键明确设定升序或降序，重复点同一方向保持顺序，点行文字可切换。滚动提示短暂停留并淡出。宽屏和窄屏分别检查 2464 × 1200、1280 × 1024。
- 第一段 12 分 32 秒。按 1280 × 720 坐标等比采样，右侧 (1020,480) 至 (1240,669) 的平均 RGB 由 (16,40,71) 调至 (15,33,61)，原片为 (15,33,61)。搜索框由 (249,249,249) 调至 (244,244,241)，原片为 (243,243,241)。问候底色为 (252,247,239)，原片为 (252,247,240)。没有统一压暗所有页面。
- 第一段 12 分 22 秒、12 分 35 秒及第二段 2 分 36 秒。对方名片上已发申请显示勾选，撤回入口在已发出的好友申请中。查尔斯默认名片面部中心换算至 1080p 由 (251,130) 移至 (244,142)，原片约 (244,144)。
- 第二段 1 分 41 秒和 1 分 46 秒。传送筛选图标由 50 × 50 调至约 73 × 72，原片约 72 × 72。收起底栏时消除约 170 像素的无效裁切，返回恢复原有滚动区域。不可选卡片绿色通道的第 98 百分位从 154 降到 79，和样本一致。保留受保护英雄不可选规则。
- 第二段 3 分 14 秒。技能说明行距从 32.73 调到 36.64，参考约 38。按排版结果定位灵魂燃烧分隔线和图标，检查长文案。第一段 6 分 34 秒。誓约召唤调整七个斜栏的立绘上缘和姓名描边，测试画面顶部 100 像素内的立绘侵入从 9771 像素降到 0，压低靠右两栏的硬切边。

## 启动和回归

单独加载页面未暴露主页资源表错误。通过隔离服务启动主页，重现上一次重建主页时写入五条副本和两条配队重复登记。修复生成器后连续生成两次，检查结果一致。与 `52f7b6e65` 按组、路径、GUID 和收集规则逐项比较，原 19827 项均保留，唯一新增项为好友页。

- `.artifacts/Review/PolishRed`、`DetailExtRed`、`OwnersRed`、`HomeRed` 保存修复前的失败证据。
- `DetailRun/Tests.xml` 在最后一轮锚点微调前通过 188 项，跳过需要本地服务的 1 项。最终 `DetailFinal/Tests.xml` 通过 37 项 PlayMode 重点回归，`OwnersGreen/Tests.xml` 通过 57 项 EditMode 检查，包含资源唯一性和实际打包映射。各组有重叠，不能累加。

- 主页弹出菜单取第一段 12 分 12.5 秒。点击热区和图标、标题、锁标互为兄弟节点，原本只刷新热区，已能点击的好友仍显示灰色和锁。旧截图在 `HomeReturnRed/Captures/header-menu.png`，原片和修复后见对照页第 17 组。修复前 `DrawerIconRed` 检出图标 alpha 为 0.392。现在三个显示组件直接绑定，骑士团的锁保留。打开好友目录后再返回主页，再次打开抽屉才能选择英雄。
- 主页导航全量生成原先要求固定数量的锁，副本开放后两个预制体各少一枚。按实际锁标计算，保留对其他固定内件的检查。`HomeMenuGreen` 在隔离工程中完成整页重建。原菜单只合入工具生成的三条新绑定，46 个绑定键及顺序与完整重建一致。旧预制体中的其他节点保留。`MenuValidate` 的 16 个导航、邮件、公共组件 EditMode 测试通过。
- `DetailHome/Tests.xml` 使用隔离的本机服务、临时数据库和全新账号，3 项 PlayMode 检查通过。背包、好友推荐、英雄、养成、竞技场与模拟战使用真实场景入口，抽屉好友按钮和好友页签通过点击区域检测。没有给外部玩家发送请求。本组截图位于 `DetailHome/Captures`。最终 `MenuSourceCheck` 的 17 项编辑器检查通过。

## 已知差异

好友工具栏采样约 (42,22,11)，原片约 (36,21,15)。右侧图标沿用项目已有图案，未找到与原片完全相同的组合。筛选标题装饰、技能说明断行仍有差异。不同的账号资料、定制名片、可用角色、资源数量和卡池会影响差值视图。七位辅助英雄管理和单人概率提升的累计进度未在本轮实现。后续可用相同角色和相同字体资源继续校对换行，并单独核实个性名片及辅助管理数据。没有修改音效、战斗演出或服务端规则，未做音频专项验收、全功能逐帧验收、发行包构建或分发。

## 本轮涉及的文件

- `Assets/Game/Common/HotUI/FocusedRosterPresentation.cs`
- `Assets/Game/Common/README.md`
- `Assets/Game/Common/RosterPageLayout.cs`
- `Assets/Game/Editor/ArenaUiBuilder.Friends.cs`
- `Assets/Game/Editor/ArenaUiBuilder.HomeMoreLayout.cs`
- `Assets/Game/Editor/ArenaUiBuilder.Offer.cs`
- `Assets/Game/Editor/ArenaUiBuilder.PlayerProfile.cs`
- `Assets/Game/Editor/ArenaUiBuilder.Transfer.cs`
- `Assets/Game/Editor/ArenaUiBuilder.cs`
- `Assets/Game/Editor/DungeonCollect.cs`
- `Assets/Game/Editor/HomeNavAuthor.cs`
- `Assets/Game/Modules/Dungeons/README.md`
- `Assets/Game/Modules/FoundationDemo/AssBunCollecSett16F1.asset`
- `Assets/Game/Modules/FoundationDemo/README.md`
- `Assets/Game/Modules/Home/README.md`
- `Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab`
- `Assets/Game/Modules/Home/Res/Prefab/HomeMoreMenu.prefab`
- `Assets/Game/Modules/Home/Scripts/HeroInventory.cs`
- `Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.GrowthPresentation.cs`
- `Assets/Game/Modules/Home/Scripts/HomeMoreMenu.cs`
- `Assets/Game/Modules/Home/Scripts/HomeMoreMenuBinder.cs`
- `Assets/Game/Modules/PlayerProfile/README.md`
- `Assets/Game/Modules/PlayerProfile/Res/FriendHall.asset`
- `Assets/Game/Modules/PlayerProfile/Res/Prefab/FriendWindow.prefab`
- `Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab`
- `Assets/Game/Modules/PlayerProfile/Scripts/FriendLabels.cs`
- `Assets/Game/Modules/PlayerProfile/Scripts/FriendWindow.cs`
- `Assets/Game/Modules/PlayerProfile/Scripts/FriendWindowBinder.cs`
- `Assets/Game/Modules/PlayerProfile/Scripts/PlayerProfile.cs`
- `Assets/Game/Modules/PlayerProfile/Scripts/PlayerProfileBinder.cs`
- `Assets/Game/Modules/PlayerProfile/Scripts/PlayerProfileLabels.cs`
- `Assets/Game/Modules/Summon/README.md`
- `Assets/Game/Modules/Summon/Res/Materials/SummoWisNamOutli3B2F.mat`
- `Assets/Game/Modules/Summon/Res/Materials/SummonWishPortrait.shader`
- `Assets/Game/Modules/Summon/Scripts/SummonWindow.cs`
- `Assets/Game/Tests/EditMode/UiAtlasBundleTests.cs`
- `Assets/Game/Tests/PlayMode/FriendWindowTests.cs`
- `Assets/Game/Tests/PlayMode/HeroActionUiTests.cs`
- `Assets/Game/Tests/PlayMode/HeroInventoryOnlineTests.BagPotions.cs`
- `Assets/Game/Tests/PlayMode/HeroSkillEnhancementStyleTests.cs`
- `Assets/Game/Tests/PlayMode/HomeNavigationLifetimeTests.cs`
- `Assets/Game/Tests/PlayMode/PlayerProfileBinderTests.cs`
- `Assets/Game/Tests/PlayMode/SummonOfferTests.cs`
- `Docs/Delivery/Detail.md`
- `Docs/Development/ChangeLog.md`
- `Docs/ProjectStatus.md`
