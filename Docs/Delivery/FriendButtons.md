# 好友页与誓约召唤文字复核

以 `1c95b070b` 为改前版本，使用 2026-12-19 的两段录屏。两段均为 2348 × 1320、60 fps、YUV 4:2:0、BT.709、TV 范围，按录制标记解码到全范围 RGB。项目画面使用 Unity 2022.3.62f3 的渲染结果。工作机对照页在 `.artifacts/Review/Focus.html`，包含 22 组局部与全屏对照。截图、录屏、日志和测试数据库留在仓库之外。

## 誓约召唤

第一段 01-50-26 的 6 分 34 秒。测试同时放入赛西莉亚、罗安纳和莉莉贝到录像相同的第二、三、五栏，分别比较选满和未满时的进度。其余卡池、角色、货币和动态立绘的播放相位存在差异。

- 姓名和未获得提示使用该页独立的字体材质。此前只缩小了外沿，浅色衣服上的细笔画容易和底图连在一起。保持局部斜体，调整 SDF 描边宽度、字面扩张与柔和程度。保留公用字库与其他页面的字体。
- 以整帧像素矩形 x = 780–949，y = 775–823 内绿色通道小于 65 的像素数作为赛西莉亚姓名暗边的近似指标。原片为 1613，改前 1014，本轮 1454。指标含背景，需结合放大图判断。
- 满额后同时给左右括号、斜杠、分子和分母着色。选择数量由返回的角色与神器列表计算，未满时保留浅色。愿望单右侧空白区 x = 1496–1557、y = 1011–1031 的 RGB 中位数为原片 (18,48,65)、改前 (21,65,86)、调整后 (17,51,67)。
- 切入誓约时关闭精选角色层，避免只关文字留下首栏后方的标题底板和光晕。单抽和十连与下方圆形按钮统一底边距。单抽字形在原片垂直覆盖 1199–1232，改前 1194–1228，调整后 1198–1232。

## 好友目录、名片与传送

第一段 12 分 32 秒至 12 分 35 秒、第二段 1 分 41 秒至 1 分 46 秒。表内为字形上下边界的中心，折算为 1280 × 720 坐标，向下为正。好友页六个主按钮在 2348 × 1320 的实测中心与参考相差至多 1 像素。左下按钮的文字与功能不同，只对齐视觉位置。

| 位置 | 录像 | 改前 | 本轮 |
| --- | ---: | ---: | ---: |
| 刷新 | 106.09 | 106.36 | 106.09 |
| 搜索 | 176.18 | 180.00 | 175.91 |
| 玩家信息、好友申请 | 282.82 | 286.09 | 282.82 |
| 账号管理 | 414.82 | 417.00 | 414.55 |
| 个人栏底部 | 664.64 | 668.45 | 665.18 |
| 名片添加好友 | 606.55 | 607.91 | 606.55 |
| 自动选择 | 657.00 | 658.64 | 657.27 |
| 传送英雄 | 655.91 | 658.64 | 656.45 |

- 右侧图标由四张完整图案提供，角标独立显示实际数量。蓝底纹理的亮边和主体分开采样。图标列下方 (1021,515) 到 (1078,682) 的 RGB 中位数由 (23,40,68) 变为 (15,33,61)，同位置原片为 (15,33,61)。
- 顶栏使用渐变保留暖光。设计坐标 (170,11) 至 (575,59) 内亮度 Y′ 的第 5 到 95 百分位为原片 11.4–37.5、改前 9.6–28.3、本轮 13.1–34.9。每像素最高与最低通道差的中位数分别为 15、24、15。顶栏平均通道绝对误差由 5.74 降至 4.50。局部仍有偏差，未改全局色彩空间和饱和度。
- 另测第二段 3 分 14 秒的技能强化页，左下未被人物遮挡的背景仍偏黑，上部星空偏亮。第二段 2 分 36 秒的同角色名片立绘整体明暗跨度接近。上述采样不足以推出所有页面都偏亮或偏暗，技能强化的渐变与星空未在本次统一调整。

## 好友问候气泡复测

以 2d149104c 为本次改前版本。第一段录屏 12 分 32 秒的推荐好友列表中，首行文字中心低于白底中心 0.5 像素。原有居中对齐使用字体行框，项目实际可见的字形低了 5 像素。在 ArenaUiBuilder.Friends.cs 的 FriendBubble 中仅对列表文字设置对称偏移，向上移 3.75 个设计单位。FriendWindow.prefab 中仅更新了行模板 message 的 m_margin。个人气泡和行宽不变。

在 Unity 2022.3.62f3 中将整个列表渲染为 2348 × 1320，按白底和深色文字的上下边界计算中心差。三行默认问候语从 5、4.5、4.5 像素变为 0.5、−0.5、0 像素。末行 100 字测试问候语从 4 像素变为 0 像素，仍单行省略。参考视频未出现同一长句，长句只核对改前与改后。工作机对照位于 .artifacts/Review/Focus.html 第 21、22 项。

FriendWindowTests.Capture 在旧版首行测得 5 像素偏差，超出 1.25 像素容差。修改后 GreetingFinal 中的 PlayMode 用例通过，GreetingEdit 中的 13 项 EditMode 测试通过。仅验证编辑器渲染，未重新打包。

## 验证

- 修复前的失败证据保留在 `FriendLabelRed`、`FriendSymbolRed`、`ToneTextRed`、`CaptionRed`、`LowerEdgeRed`，分别覆盖按钮偏低、页签图标、暖光和满额文字、精选标题残留与召唤底边。
- `FocusTypeEdit/Tests.xml` 通过 78 项。检查按钮和页签、资料卡、召唤资源与布局、图集依赖和通用组件复用。
- `FocusType/Tests.xml` 通过 64 项。覆盖换池、七栏姓名、满额和未满进度、精选演出与弹板、好友交互、资料卡、传送和英雄成长。另核对 2464 × 1200 与 1280 × 1024 的好友布局。
- `FocusHome/Tests.xml` 通过 3 项。使用隔离的本地服务与测试账号，从主页进入好友页并返回，含相关导航检查。各组有重叠。未构建发行包，未发布。没有逐帧验收所有页面。测试昵称、玩家、红点数量与视频账号不同，项目保留 UID 和玩家信息入口。

## 本轮文件

- `Assets/Game/Editor/ArenaUiBuilder.CommonInventoryButtons.cs`
- `Assets/Game/Editor/ArenaUiBuilder.Friends.cs`
- `Assets/Game/Editor/ArenaUiBuilder.Offer.cs`
- `Assets/Game/Editor/ArenaUiBuilder.PlayerProfile.cs`
- `Assets/Game/Editor/ArenaUiBuilder.Summon.cs`
- `Assets/Game/Editor/ArenaUiBuilder.Transfer.cs`
- `Assets/Game/Modules/Arena/Configs/ArenaZhHans.json`
- `Assets/Game/Modules/Arena/README.md`
- `Assets/Game/Modules/Home/README.md`
- `Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab`
- `Assets/Game/Modules/PlayerProfile/README.md`
- `Assets/Game/Modules/PlayerProfile/Res/Prefab/FriendWindow.prefab`
- `Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab`
- `Assets/Game/Modules/PlayerProfile/Res/ProfileSource.json`
- `Assets/Game/Modules/PlayerProfile/Res/Textures/Controls/FriendList.png`
- `Assets/Game/Modules/PlayerProfile/Res/Textures/Controls/FriendList.png.meta`
- `Assets/Game/Modules/PlayerProfile/Res/Textures/Controls/FriendReceived.png`
- `Assets/Game/Modules/PlayerProfile/Res/Textures/Controls/FriendReceived.png.meta`
- `Assets/Game/Modules/PlayerProfile/Res/Textures/Controls/FriendSearch.png`
- `Assets/Game/Modules/PlayerProfile/Res/Textures/Controls/FriendSearch.png.meta`
- `Assets/Game/Modules/PlayerProfile/Res/Textures/Controls/FriendSent.png`
- `Assets/Game/Modules/PlayerProfile/Res/Textures/Controls/FriendSent.png.meta`
- `Assets/Game/Modules/Summon/README.md`
- `Assets/Game/Modules/Summon/Res/Materials/SummoWisNamOutli3B2F.mat`
- `Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab`
- `Assets/Game/Modules/Summon/Scripts/SummonWindowBinder.cs`
- `Assets/Game/Tests/EditMode/FriendLayoutTests.cs`
- `Assets/Game/Tests/EditMode/SummonBannerAndFooterTests.cs`
- `Assets/Game/Tests/PlayMode/FriendWindowTests.cs`
- `Assets/Game/Tests/PlayMode/SummonOfferTests.cs`
- `Docs/Delivery/FriendButtons.md`
- `Docs/Development/ChangeLog.md`
- `Docs/ProjectStatus.md`
