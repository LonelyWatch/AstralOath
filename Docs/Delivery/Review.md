# 12 月 19 日界面复核与好友

## 核对范围

以用户的两段录屏 `2026-12-19 01-50-26.mp4` 和 `2026-12-19 02-15-36.mp4` 为依据。两段均为 2348 × 1320、60 fps、BT.709、电视量程。先检查色彩标记，按矩阵和电视量程转换为全范围 RGB。以 5 秒间隔建索引，在弹板、交接和好友操作处加密取帧。设置页另列 2.4 次幂至 sRGB 的显示比较，保留解码原帧。

在验收机器上打开 `.artifacts/Review/Compare.html`，可查看整帧、叠图、像素差和三段试听。`Coverage.html` 另列 91 个一级预制体的证据覆盖与半透明节点候选，静态枚举不代表画面通过。分项测量在 `Hero/Compare.html`、`Audit/Compare.html`。这些路径相对于本机的 `.artifacts/Review`，原始录像和验收缓存不进版本库。好友首次实现没有原有页面，列出开发首版和末版。暂停、攻略等静态遮罩使用同场景素材作为底图测量透光，面板未填写动态数据。其他 Unity 对照使用独立场景和测试账号数据。

## 图像与声音

| 页面 | 片段与同位置复测 | 实现位置 |
| --- | --- | --- |
| 首领攻略 | 片一 14:16.6。白底输出 160 降至 72。左侧区域 (5,140,400,1074) 原片、改前、本轮 RGB 中位数分别为 18/18/18、9/9/11、19/19/19 | `Assets/Game/Editor/InfoModalAuthor.cs` 和 `Common/Res/Prefab/InfoModal.prefab` |
| 战斗暂停 | 片一 05:05.5 到 05:06.6。暂停时操作条消失，改用墙面和拱门比较。白底输出从 154 调至 95，黑底保留 16。区域 (310,6,500,490) 原片 42/30/27，本轮 39/27/23。另一块墙面仍暗约 8 级 | `Editor/DungeonPauseAuthor.cs`、`Modules/BattleScene/Res/Prefab/DungeonPause.prefab` 和深灰材质 `Common/Res/Materials/SourceInk171717.mat` |
| 日期变更 | 片一 09:35。单看预制体会漏掉打开时的二次换算。中间版本在动画后黑白背景均读到 9，本轮实测白底 36、黑底 2，原片亮处约 36。保留中央展开、文字渐显和渐变边线 | `Editor/ArenaUiBuilder.FeatureNotice.cs`、`Modules/FoundationDemo/Scripts/FeatureNotice.cs`、`Common/Res/Prefab/FeatureNotice.prefab` |
| 传送奖励 | 片二 01:58.5。白底输出 128 降至 29，板高从 870 改为 696 设计单位，图标中心下移约 33 像素，横向间隔约 196 像素。关闭重开普通奖励复测仍为 128 和 870 | `Common/HotUI/RewardNotice.cs`、`RewardNoticeBinder.cs`、`StartupNavigation.Transfer.cs` |
| 养成与传送 | 片二 01:41、01:45、01:46、03:01、03:14。安洁莉卡法阵半径由 474 调至 551 像素，原片 551。检查技能消耗、筛选框、暗边和转场 | `Editor/ArenaUiBuilder.HeroGrowth.cs`、`ArenaUiBuilder.Transfer.cs`、`Modules/Home/Scripts/HeroGrowthCirclePlayback.cs`、`HeroInventoryBinder.GrowthPresentation.cs` 与 `HeroInventoryBinder.Transfer.cs` |
| 玩家资料与签到 | 片二 02:36 和片一 00:53。查尔斯立绘脸部水平偏差约 122 降至 7 像素，纵向仍高约 14 像素。连续签到奖励的两处底色由 59/73/64、60/69/75 调至 25/29/29、27/28/32，原片 26/30/30、26/28/32。等级气泡取服务端条件 | `Editor/ArenaUiBuilder.PlayerProfile.cs`、`ArenaUiBuilder.Rookie.cs`、`Modules/Home/Scripts/HeroRosterPortrait.cs` 和 `RookieCalendarBinder.cs` |
| 召唤、藏书库、提示 | 片一 01:50、02:24、02:26、02:35、02:42、06:34，片二 00:24 至 00:35。帮助图标中心从 325 调至 364.5，原片 364。藏书库标题区从 57/71/91 调到 35/54/77，原片 35/53/77。单选、批量、容量、清空和领取使用真实实例。提示在所属窗口内置顶，复测下层预览继续播放 | `Editor/ArenaUiBuilder.Offer.cs`、`Modules/Summon/Scripts`、`Common/GameToastBinder.cs`、`ToastLayout.cs` 和 `Server/Host/Summon/SummonStore.Storage.cs` |

客户端缩写路径从 `Assets/Game/` 起算。通用帮助、聊天和资料遮罩实测 62、159、59，参考约 61、157、60。装备两个面板 11 个区域的通道中位数偏差在 4 以内。设置右下角按项目显示映射后差距在 2 以内。以上部位保留现有明暗。顶部、邮件、商店、编队、英雄滚动、长按、召唤下层播放、战斗结果和菲奥雷托演出另做已有用例回归，不能据此判定所有动画逐帧相同。

## 好友

- 片一 12:13.5 空目录、12:25 排序、12:32 推荐、12:35 资料、12:39 申请反馈。主页右上角菜单进入好友。目录支持按等级、上线与添加时间切换方向。可按完整昵称和十位 UID 查找或换一批推荐，通过头像查看资料。发出、撤回、接受、拒绝和删除均调用服务端。未决写入仅允许在目录显式重试，旧请求不得影响另一位玩家。
- 客户端在 `Modules/PlayerProfile/Scripts/FriendSession.cs`、`FriendWindowBinder.cs`、`PlayerProfileApi.cs` 和 `Modules/FoundationDemo/Scripts/StartupNavigation.Friends.cs`。预制体由 `Editor/ArenaUiBuilder.Friends.cs` 生成。`Modules/PlayerProfile/Res/FriendHall.asset` 是从用户录像空白区域取样并插值得到的 128 × 72 色场。头像、内容和标志来自独立控件。资源收集配置仅增加一个收集路径。
- 实际试听片一 12:37.85 后的连续申请、项目点击音、原通用低音与最终合成音。按录音主峰约 660 Hz 和短促的 2978 Hz 泛音合成 `FriendSent.wav`，好友列表申请成功单独触发。保留按钮音，失败提示沿用通用声音。运行测试核对播放的音源，未做真机扬声器混音对比。检查过提示上浮、横幅展开、法阵、传送与召唤演出关键帧。录音中含背景音乐，试听控件分开呈现。
- `Server/Host/Foundation/Migrations/070Friends.sql`、`Server/Host/Social/FriendStore.cs` 和 `SocialEndpoints.cs` 负责同区关系、请求收据和容量检查。接口契约见[社交模块](../../Server/Host/Social/README.md)。好友容量 20，待处理申请暂按收发各 20。这是本项目的选择。在线标记取自聊天连接。页面打开、刷新或操作后更新列表，无跨设备实时推送。
- 本地开发服务已更新，保持原数据库，运行在回环地址端口 7880，健康检查通过，匿名请求返回 401。隔离数据库的两账号 HTTP 演练验证重复迁移、重启、精确查询、重复提交、接受与删除。未修改 E7 账号，未部署生产。

## 验证与边界

在 Unity 2022.3.62f3 隔离工程运行 `FriendSessionTests`、`FriendWindowTests`、`FeatureNoticeTests`、`OpacityTests`、`SourceOverlayTests`、`RewardNoticeLife` 等。最初的遮罩、传送结算后画面位置、好友重试与提示音问题先通过失败用例复现。旧材质测试引用了移动前的 GrowS.png，按 Git 对象核实并切换到同内容的 LobbyControls 路径。

| 证据文件（相对本机验收目录） | 结果 |
| --- | --- |
| `Ready/Tests.xml`、`ReviewEdit/Tests.xml` | Unity 运行 187 项、编辑器 50 项通过 |
| `NoticeFinal/Tests.xml` | 横幅改动后 37 项定向复测通过，和整组有重复 |
| `Api/Green.trx`、`Audit/SummonGreen.trx` | 服务端社交相关 167 项、召唤相关 94 项通过，两组分开统计 |
| `Api/Api6/Trial.json`、`Api/Api6/Activated.json` | 两账号演练与本机开发服务检查通过 |

E7 窗口存在，但桌面工具初始化时返回“failed to write kernel assets，系统找不到指定的路径，os error 3”。重试后仍不能进入窗口，缺少实时点按的对照证据。客户端使用真实 Unity 预制体和受控数据，服务端单独做双账号 HTTP 验证，尚未让两个实际客户端互发。没有执行原生打包、热更分发或生产切换。

参考中的辅助英雄管理、国际服活动进度等功能未接入，好友页左侧改用 UID 和玩家资料入口。部分邮件和查找图标复用项目现有素材。藏书库使用本项目每批 10 件的服务端上限，录像是 20 件。录像没有非空藏书库的对应状态，该场景使用测试数据。未覆盖的账号解锁状态、不同设备和其他角色的完整演出仍需补录并在可交互环境下验收。现有结果只支持所列页面和状态。
