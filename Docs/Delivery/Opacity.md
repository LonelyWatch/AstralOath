# 英雄、召唤和副本画面复核

本轮复核接续[首轮记录](UiDec19.md)。本机打开 `.artifacts/Opacity/Compare.html`，按左右键切换 27 组完整画面。原片和修改前后图像等尺寸时，可切换叠图与差分。背后场景、人物、账号、时刻和数据不一致时，只核对可比部位。未把素材、用户录屏、项目截图或构建缓存提交到仓库。

## 亮度复现

片一是用户 12 月 19 日的 01-50-26，片二是 02-15-36。两片 2348 × 1320、60 帧，按 BT.709、TV 量程还原至全范围 RGB。升级选材参考另用 12 月 18 日归档 117.4 秒，该段为 BT.470BG、SMPTE 170M、电视范围，画幅不同。旧演出不作逐像素命中判断。

部分页面沿用图片本身的透明度，在 Unity 线性空间渲染时露出了过亮的底图。外侧关闭区域复用 `SourceOverlay`，渐变与均匀遮罩分别计算。英雄养成左边缘此前又被压暗过度，此处保留原生线性混合。没有对全局 Canvas、整页字体或所有图片统一加黑。

以下是显示值，范围 0–255，越小越暗。详情以原片外角的白色控件为参照，项目用同尺寸白底和实际预制复测。召唤取左上 300 × 110 的最小通道第 99 百分位，传送和副本分别取返回键、暂停键的第 95 百分位。数值不等于整屏透明度。

| 位置 | 参考 | 改前 | 本轮 |
| --- | ---: | ---: | ---: |
| 英雄详情，片二 00:36.4 | 61 | 159 | 62 |
| 已佩戴神器，片二 01:30 | 61 | 166 | 62 |
| 召唤结果神器比较，片二 00:35 | 125–129 | 159 | 127 |
| 传送确认，片二 01:45 | 36 | 43 | 34 |
| 召唤几率，片一 02:42 | 26 | 47 | 29 |
| 保管箱，片一 02:26 | 39 | 168 | 39 |
| 十连确认，片二 00:24.75 | 29 | 47 | 29 |
| 邮件正文，片一 06:27.5 | 60 | 154 | 62 |
| 现金商品，片一 07:50 | 25 | 77 | 22 |
| 数量购买，片一 08:34.5 | 29 | 77 | 29 |
| 开场跑图，片一 15:23.4 | 253 | 81 | 255 |
| CLEAR，片一 16:44 | 59 | 136 | 63 |

英雄详情、佩戴神器和单槽装备在 2348 × 1320、2464 × 1200、1536 × 1152 下的角、侧、中读数都是 62、80、128，神器比较均为 127。单槽装备按共用渐变校准，缺完全同场原片。透光组把实际预制遮罩绘制在相同底图上，单测背景层，完整页面另列。通用素材扫描仅用于寻找问题，未逐个验收全项目的所有遮罩。

## 用户问题逐条核对

| 交互 | 验证情况和未覆盖范围 |
| --- | --- |
| 信息长按 | 首轮按片二 01:59.75 后的画面改为 100 毫秒，拖离取消。敌人头像走单击，不等长按。 |
| 红点 | 本轮统一邮件和频道未读数字的直径和多位扩展。无消息不显示，未审完每个功能入口的无数字红点。 |
| 右上入口 | 复核英雄、养成、召唤和备战的可用状态。禁用图标由约 135 降至 90，参考约 91。仅限聊天的状态保留聊天。未开放的通知内容仍用项目提示，未验证所有页面的点击矩阵。 |
| 技能强化材料和按钮 | 复测满级萝卜、金币、零合计和禁用按钮字面。本轮移除标题重复的强化等级，保留图标角标，20 点消耗显示双火。片二 03:14 右上星空样本中位 RGB 为 21/29/48，项目为 23/36/74，蓝色仍偏亮。左边缘从 9/15/31 到 28/38/67，参考 37/45/68。 |
| 帮助与长标题 | 复测重算帮助位置和长英雄名让位。未穷举全部语言与名称。 |
| 英雄横条 | 强化总数、代表和收藏由英雄实例提供，重开验证保留 +2。英雄和编队的两套预制补了皇冠描边和收藏底色。 |
| 主战、收藏、锁定 | 片二 02:12–02:29、03:48。本轮复开页面用内存回执，修正常态和选中图标对比度。服务端验证见首轮记录。 |
| 传送 | 片二 01:39–01:56。手选、自动选、确认与取消沿用首轮功能。首格可见区域由 460 × 126 到 497 × 145，参考约 510 × 146。确认条高度约 537，参考约 563，按钮也还有差距。未传送用户账号英雄。 |
| 页面过渡 | 首轮覆盖普通页面、快速遮幕及编队交叉淡入。本轮排查覆盖层恢复、预览和胜败交接。未记录每对页面在设备上的帧耗时。 |
| 召唤底部提示 | 片一 01:50。倒计时、目标、保底余量与按钮文案按当前卡池展示。实拍用固定卡池数据。 |
| 子弹板下演出 | 复测打开信息不暂停、关闭后保持进度。主动预览技能时从该英雄技能开场播放。未重新听校全角色语音。 |
| 神器信息 | 片二 00:35。满级对比双栏与单独佩戴态分别校准，未把所有入口改成双栏。 |
| 誓约姓名 | 片一 06:34。复核七人姓名的描边、星级和属性，抽取名单不同。 |
| 配队按钮 | 测试选人、放置、替换和退出，复测嵌套候选横条。入队参考来自副本，部分测试用竞技场共用预制，未核完全部按钮时序。 |
| 登场敌人 | 片一 17:24–17:28。复测单击、按住、抬起的亮度，详情使用固定姿势并支持技能与免疫说明。实际数据少于原片，未补造技能。 |
| 增益时序 | 项目残影的菲奥雷托 S3 样例起手显示攻击力提升，末次伤害后显示速攻提升。两段新片缺该技能完整对照，不能推广到所有角色。 |
| 胜利与结算 | 片一 16:34–16:47。保持遮罩连续，已提交的升级回执和资源及时到位才在 CLEAR 前展示，延迟则由原流程提示。用模拟升级就绪状态验证，不曾跑真人账号升级全程。末击后的中间掉落段仍欠缺。 |
| 战败 | 两片缺完整失败过程。只核验项目 FAILED 和体力返还，控件亮部由 116 提至 255，前后左侧战场背景平均绝对差为 0。外部客户端控制工具初始化失败，不能确认原版时序与混音。 |

另查了邮件正文、两类购买框、技能费用、保管箱空态和召唤几率页。保管箱按英雄、神器分页，仍按件领取。未进行真实购买或抽取。录屏中的胜败声音沿用[首轮试听记录](UiDec19.md)，本轮没有替换音轨。

## 入口和复测

下列源码均相对 `Assets/Game`。预制体由编辑器入口更新，已有资源地址保持不变。

- `Editor/ArenaUiBuilder.CatalogInformation.cs`、`ArenaUiBuilder.SingleSlotEquipment.cs`、`ArenaUiBuilder.ArtifactHeroEquipment.cs` 及 Home 的同名功能预制控制详情。养成、传送与横条见同目录的 `ArenaUiBuilder.HeroGrowth.cs`、`ArenaUiBuilder.Transfer.cs`、`ArenaUiBuilder.DraftRosterRow.cs` 和 `Modules/Home/Scripts/HeroInventoryBinder.*.cs`。
- `Common/HotUI/UnreadCounter.cs`、`Common/Res/Materials/FavoriteTint.mat`、`Common/Res/Prefab/HeroRosterCard.prefab` 和 `TeamFormation.prefab` 管理通用显示。`Modules/Home/Scripts/AccountHeader.cs`、`Modules/Mail/Scripts/MailEntryBinder.cs`、`Modules/ChannelChat/Scripts/ChatEntry.cs` 管理状态。邮件和购买遮罩见 `Editor/ArenaUiBuilder.Mail.cs` 和 `Modules/Shop/Scripts/ShopPurchase.cs`。
- `Modules/Summon/Scripts/SummonWindowBinder.Rates.cs`、`SummonWindowBinder.Pickups.cs`、`SummonSkillLoop.cs` 及 `Editor/ArenaUiBuilder.Summon*.cs`、`ArenaUiBuilder.Offer.cs` 控制弹板、预览和卡池。`Modules/Arena/Configs/ArenaZhHans.json` 管理文案。
- `Modules/BattleScene/Scripts/DungeonWaveTransition.cs`、`DungeonHudCover.cs`、`BattleSimulationPreview.cs`、`Modules/FoundationDemo/Scripts/StartupNavigation.DungeonBattle.cs`、`Modules/Dungeons/Scripts/DungeonRewardBinder.cs` 控制视觉交接。结算未迁移到动画回调。
- 回归见 `Tests/PlayMode/OpacityTests.cs`、`HeroActionUiTests.cs`、`HeroSkillEnhancementStyleTests.cs`、`SummonOfferTests.cs`、`DungeonResultTests.cs` 与 `Tests/EditMode/AnchorRosterTests.cs`、`SourceVignettesTests.cs`。先在原实现上复现过亮、遮挡或位置差异，再用同一场景复测。

Unity 2022.3.62f3 隔离工程记录位于 `.artifacts/UiDec19/Runs/<批次>/Tests.xml`。OpacityFinal 通过 138/138 项 PlayMode。最后修改横条描边和底色后，MarkGreen 通过 120/120 项 EditMode，MarkView 通过 48/48 项相关 PlayMode，三批均零跳过。运行测试有重叠。本轮未改服务端，未制包或分发。下一步优先补齐战败、S3 与完整升级的同场录像，再对照技能面板的同一星空相位和传送确认的同一选择数量。
