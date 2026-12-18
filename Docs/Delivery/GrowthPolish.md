# 英雄升级、升星和技能强化验收

## 复查入口

打开本机的[画面与实录](../../.artifacts/GrowthDec18/Compare.html)可查看 15 组原帧、Unity 实拍和差分。原片来自用户提供的 `Screenrecorder-2026-11-30-00-17-59-705.mp4`，文件名日期为 2026 年 11 月 30 日，未确认公开发布日期。莉莉贝常规形态，五星 36 级开始，升至 50 级再升六星。片段没有显示播放倍速，时间采用文件时间戳。

先检查[亮度与颜色标记](../../.artifacts/GrowthDec18/Tags.json)。流头为 TV 范围、SMPTE 170M 矩阵、BT.709 传递函数、BT.470BG 原色，取样帧为 TV 范围、BT.470BG 矩阵、SMPTE 170M 传递函数、BT.470BG 原色。按帧标记用 BT.601 有限范围解码到全范围 RGB。保留 2608×1200 原帧，度量时仅排除左侧 144 像素设备区，2464×1200 游戏画面不缩放、不遮罩。

| 原片时间（秒） | 复现与检查 |
| --- | --- |
| 115.80–134.98 | 进入升级，等待内容就绪后淡入。选企鹅并确认，检查 36 到 40 级的成功光、四行数字和台词。 |
| 139.67–147.71 | 自动填充，观察材料槽蓝光。升至 50 级并关闭结果，留在升级页，蓝色升星按钮居中。 |
| 149.60–169.10 | 第一次点击进入花托预览，第二次确认才提交。查看法阵、星光和成功画面，关闭后显示刷新的英雄概览。直接从已满级英雄进入时仍直接打开预览。 |
| 185.25–200.78 | 切换三个技能。观察选中金边、灵魂燃烧信息、切入费用表和返回。图标栏固定，右侧退场与入场各 0.18 秒。 |

## 可复查的差异

[全部指标](../../.artifacts/GrowthDec18/Metrics.json)记录每通道 0–255 的平均绝对差。技能右栏取游戏画面横坐标 1600 起、纵坐标 108 起的 864×1092 区域。

| 核对项 | 原片时间（秒） | 修改前 | 修改后 |
| --- | --- | --- | --- |
| 升级成功全屏 | 134.98 | 17.772 | 10.368 |
| 达到上限全屏 | 145.50 | 17.490 | 10.062 |
| 升星成功全屏 | 165.35 | 17.587 | 10.934 |
| 技能一右栏 | 186.52 | 13.636 | 10.686 |
| 技能二右栏 | 187.92 | 16.451 | 12.704 |

[升级数值检查](../../.artifacts/GrowthDec18/Level/Check.json)中半尺寸画面的四行中心在 318.5、342.5、366.5、390.5 像素，与参考一致。[技能栏检查](../../.artifacts/GrowthDec18/Skill/DiffReview.json)另列分区变化。返回概览的右栏差值仍高于旧版，测试账号仅有一名英雄，缺少原片相邻英雄，无法用这一帧判断完整列表还原度。自动填充的企鹅种类、余额、表情、粒子时相也有差异。旧版没有满级等待页，另有部分中间帧未单独采到。费用表基线为技能二，原片和新版为技能三，仅对照布局。切换中间帧由测试推进 90 毫秒取样。

## 声音与特效

[原片升级](../../.artifacts/GrowthDec18/Ref/Level.wav)、[原片升星](../../.artifacts/GrowthDec18/Ref/Promote.wav)和[原片技能切换](../../.artifacts/GrowthDec18/Ref/Skill.wav)可与以下项目输出分别试听。

- [升级实录](../../.artifacts/GrowthDec18/Review/Level.wav)能听到成功音和莉莉贝的日语台词。原片为中文配音，项目遵循日语语音设置。205 位英雄各注册一条升级台词。夏绿蒂 c1009 有两个录音，按音频表键排序固定取第一条。超过结果开始后 0.25 秒才到达的台词跳过，退出页面后不补播。
- [升星实录](../../.artifacts/GrowthDec18/Review/Promote.wav)使用升星成功音，不重复播升级台词。升星前预热星光序列，确认后播放法阵，约 1.27 秒后展示结果。
- [技能实录](../../.artifacts/GrowthDec18/Review/Skill.wav)与[强化成功闪光](../../.artifacts/GrowthDec18/Review/14Confirm.png)来自 Unity。录像没有展示提交，沿用项目的 `UiAccept` 和 `ui_skill_enchant_eff`。费用按现有服务端魔罗戈拉、金币两项显示。需有实际强化成功的录屏才能进一步对齐该段声画时序。

## 代码和资源位置

- `Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.Growth.cs` 和 `HeroInventoryBinder.GrowthPresentation.cs` 负责数据就绪、转场、花托预览及成功回包。配套的 `HeroInventory.cs`、`Assets/Game/Common/GrowthActionLayout.cs` 控制立绘、技能栏和按钮布局。
- 同目录的 `HeroInventoryBinder.PenguinLight.cs`、`HeroPromotionStarPlayback.cs` 与 `Assets/Game/Modules/Home/Res/Textures/Inventory/Growth/PromotionRing.shader` 负责材料光和升星法阵。
- `Tools/HeroGrowth/ImportLevelVoices.py` 从项目已有日语音库生成 `Assets/Game/Modules/Home/Res/Sounds/LevelVoices`。播放入口为 `HeroInventoryBinder.LevelVoice.cs`。资源服务由 `Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.cs` 注入。`Assets/Game/Editor/UiAudioCollector.cs` 生成 `Assets/Game/Modules/FoundationDemo/AssBunCollecSett16F1.asset` 中的目录登记。
- 回归用例在 `Assets/Game/Tests/EditMode/GrowthNumberTests.cs`、`Assets/Game/Tests/PlayMode` 下的 `GrowthVoiceTests.cs`、`HeroInventoryOnlineTests.cs`、`HeroInventoryOnlineTests.Growth.cs`、`HeroSkillEnhancementStyleTests.cs` 和 `Tools/HeroGrowth/TestLevelVoices.py`。

## 验证范围

旧版在请求等待中会显示空白面板，满级结果关闭后直接进入花托页。[旧版流程](../../.artifacts/GrowthDec18/Runs/Before1/Tests.xml)与新增的[等待断言](../../.artifacts/GrowthDec18/Runs/FlowRed/Tests.xml)、[数字断言](../../.artifacts/GrowthDec18/Runs/NumbersRed/Tests.xml)、[技能样式断言](../../.artifacts/GrowthDec18/Runs/SkillRed/Tests.xml)先复现问题。

Unity 2022.3.62f3 图形模式下用隔离的本机 HTTP 响应驱动真实界面和音频输出。[2464×1200](../../.artifacts/GrowthDec18/Runs/Review/Tests.xml)、[1920×1080](../../.artifacts/GrowthDec18/Runs/HD/Tests.xml)、[1536×960](../../.artifacts/GrowthDec18/Runs/Compact/Tests.xml)的演练均通过。移除临时录制脚本后[正式 PlayMode](../../.artifacts/GrowthDec18/Runs/Final/Tests.xml) 23 项通过，[EditMode](../../.artifacts/GrowthDec18/Runs/Editor/Tests.xml) 28 项通过。语音脚本测试 3 项通过，导入脚本 `--check` 核对 205 个音频文件，Unity 逐条载入并校验地址。

本机工作区入口与运行中的进程、表现版本相符，存活、就绪、入口版本请求均返回 HTTP 200。本次未在真实账号扣除材料，未改服务端结算，未构建或分发独立客户端。对照文件仅保存在本机的 `.artifacts/GrowthDec18`，不随仓库推送。
