# R59 界面退回复核

**R59 已签名归档并升级原试玩入口，原玩家进度保留。** 源码 `c97c43b5ae8e4bd99b9f3cb36c393ab20d95c263`，构建 `c357eac7cc6a41ceb6b36a76216e83b5`，仍用 R52 / Windows 0.1.28 母包。最终完整图形及行为回归 48/48，末次共享刻印样式复拍 2/2，真 MySQL 服务端回归 718/718。12 月 1 日 10:10–10:30 的 Windows 安装退出、重新加载、养成、三类战斗与普通暖启均通过。 [交互截图报告](N20261201R59UiReview.html) · [最终48项](../../.artifacts/r59-potion-review/final-revised-ui.xml) · [最终样式2项](../../.artifacts/r59-potion-review/imprint-shared-style-final.xml)

**画面仍有三项残差，未判整套画面像素完全一致。** 星组与头像环中心约差 2.5–3 像素；刻印白墨 60/60、暗底 16/14，但中央底图 18/22；花圈 +366ms 外弧 246.7/247.6，其它部分相位仍不同。它们在报告标为「有差异」，影响细部视觉，不影响消费、数值或战斗。下一步分别是复核星图透明边界及源枢轴、校准低灰阶合成、按连续帧及同一声音锚点拟合两环相位。没有用回归绿灯抵消这些差异。音效仅完成素材/波形对照，缺少本轮 Windows 输出录音及人工试听；另外缺原片完整过程或玩法实证的条目继续标为证据不足。

最后一轮两药实拍按用户指出的取景、图标尺寸、战力字形、头像星组四个区域复核。同一衣料位置的 RGB 中位数，赛西莉亚原片 63/45/75、本轮 65/44/77；伊赛丽亚原片 107/126/146、本轮 110/127/150。头像星组与头像环中心的相对差约 2.5–3 像素。伊赛丽亚的三项技能强化实际为 +4/+2/+3；星级、觉醒、战斗力及可用英雄数来自不同账号。 [两个同英雄的完整实拍](../../.artifacts/r59-potion-review/page-proof/potion-same-hero.jpg) · [取样范围和 RGB](../../.artifacts/r59-avatar/potion-gamma-actual.json)

英雄页右侧宽卡过去将等级写入战力位置，03:57 先红时拉斯的 CP 数字为空，预期为 1103。修正后三张普通一级角色卡分别显示 1103、1292、1321；共用预制按图集绘制战力数字，装备、神器和觉醒参与计算。训练及背包同时重拍，技能和道具长按、两种筛选、药水结果都等相应共用弹板满显取帧。 [战力先红](../../.artifacts/r59-potion-review/roster-power-red.xml) · [原版、R58 与本轮主页](../../.artifacts/r59-potion-review/page-proof/overview.jpg) · [两种筛选与长按](../../.artifacts/r59-potion-review/page-proof/picker-interactions.jpg) · [结果板](../../.artifacts/r59-potion-review/page-proof/results.jpg)

用户在 2026-12-01 退回 R58 选人、养成、技能强化及统计等画面的相符判定。本轮先保留 R58 原始报告，再将确认存在差异的状态改为有差异。R58 已分发包不变；本轮源码及候选截图不冒充已分发效果。完整调查和原帧见 [两药、数量和结果板调查](PotionPickerReview.md)。

## 签名包、原入口及 Windows 实机

ZIP 为 `.artifacts/windows-r59/AstralOath-R59-Windows.zip`，2,470,624,057 字节、165 个条目，包含 110 个签名资源。SHA-256：`f5daf84fc31823e18afa72e5057c72321ea26747fdb703c03ada146391da72c5`。归档逐项校验后才退休重复的原始 bundles；来源、编译结果、签名目录、ZIP、截图和失败回执保留。[归档回执](../../.artifacts/windows-r59/archive.json) · [原入口切换](../../.artifacts/arena-r59/r59-inplace-upgrade.json)

37 条迁移校验和及原库 73 张业务表先恢复后逐表比对通过，未重建玩家数据。游戏 7852 与内容 5392 已切到 R59；后端 Host SHA-256 为 `9F97AB3F1D0E789C4E28C9A6EFC26ED2255ED16998C3E6666E99D9BF194C4C69`。原 `.artifacts/windows-r52/独立试玩.cmd` 继续使用。306.8 MB 差分下载、签名校验与退出正常完成，下一进程才加载 59；安装后独立检查 110 个签名文件均与发行包相同。[安装退出](../../.artifacts/arena-r59/native/install-interactive/receipt.json) · [重启提示原图](../../.artifacts/arena-r59/native/install-interactive/ui/restart-required.png) · [安装哈希](../../.artifacts/r59-verification/native-installed-content.json)

Windows 养成完成企鹅、花、飞翔药、觉醒药的真实提交及余额/数值回读，27 张截图均为 2464×1200。专用账号分别通过正常胜利（4 次玩家指令）、正常失败（3 次指令，1920×1080）和 NPC 开场战败（0 次玩家指令，先播放技能与死亡）；三类均拍三页贡献统计并检查返回后的权威钱包。胜局旗帜 5→4、征服点 0→5；败局征服点 320 不变，开场败局 305 不变。[养成](../../.artifacts/arena-r59/native/growth-final/receipt.json) · [胜利](../../.artifacts/arena-r59/native/win-verified/receipt.json) · [失败](../../.artifacts/arena-r59/native/loss-verified/receipt.json) · [开场战败](../../.artifacts/arena-r59/native/opening-loss-verified/receipt.json)

原启动器在原生环境执行 `-VerifyOnly` 通过，正确识别游戏 PID 44288 与资源 PID 69980；应用容器中首次读取进程路径受限的失败保留为环境问题。[启动器检查记录](../../.artifacts/r59-potion-review/launcher-verification.json)

普通原入口暖启只请求 `manifest.json` 和签名，业务文件请求 0，退出码 0，日志确认代码和资源版本均为 59。由 Windows 桌面实际点入英雄页，等待等级上限和经验显示后另存满显截图；前序两张角色卡逐层变暗、刻印说明和三技能框已实际查看。窗口快照为 DPI 后 1643×800，未伪装成 2464 原图。养成自动探针的第一张总览在数据返回前立即截图，缺上限，不能作为稳定状态通过证据；报告改用普通入口满显帧。[普通暖启](../../.artifacts/arena-r59/native/warm-normal/receipt.json) · [满显总览](../../.artifacts/arena-r59/native/warm-normal/growth-overview-settled.png) · [前序卡](../../.artifacts/arena-r59/native/warm-normal/roster-third-selected.png) · [九状态四版本图](../../.artifacts/r59-potion-review/native-growth-review.jpg)

原生尝试中的失败没有删除：普通沙箱启动没有可见窗口，带应用容器身份的桌面进程在 LocalLow 目录初始化失败；通过当前交互式用户的临时任务启动后正常，结束后移除任务。首次胜局探针在签到演出隐藏盖章期间过早检查静态状态，故失败；同一账号已经签到后原断言复跑通过。败局两名专用账号预先通过正常接口签到，未修改生产玩家。普通入口另外实际看到签到演出结束后的盖章状态。此处不声称首次签到的旧探针已经修复，也未靠删断言通过。[首次失败](../../.artifacts/arena-r59/native/win-final/receipt.json) · [隔离签到准备](../../.artifacts/r59-potion-review/native-attendance-fixtures.json) · [签到满显](../../.artifacts/arena-r59/native/warm-normal/attendance-settled.png)

隔离缓存副本验证回滚到 R58、恢复启动日志、拒绝未知谱系和并发安装以及再次恢复无变化，实际 R59 缓存保持不变。[回滚演练](../../.artifacts/arena-r59/rollback-cache-rehearsal.json)。首个签名候选磁盘不足失败，最终用新构建 ID 重新生成；不可把首候选称为已分发。音源未更换；原录屏没有两药实际提交，用户已确认沿用花升星演出、技能成功采用通用确认音。

## 实际依据与验收范围

参考为用户提供的 `Screenrecorder-2026-11-30-00-17-59-705.mp4`：00:46 飞翔药、01:10 觉醒药、01:54 英雄主页、01:55.5–01:56.6 切入升级、02:04–02:13 企鹅预览、02:16 升级结果、02:38 花预览、02:45.5 升星结果、03:14 技能强化。文件名日期不等于原作客户端版本；原作版本与可见播放倍速未确认。统计 MVP 另对用户 11/28 录像 05:04.5。各参考保留原始帧；2608×1200 录像的左侧 144 像素黑边只去除一次，有效视口 2464×1200。

本轮逐状态重验：两药共享选人取景、技能、战力数字；公共头像金星/觉醒星与居中；物品数量；共用升级/升星结果框；企鹅与花的共用训练页；英雄详情与列表两张前序卡明暗；技能框与强化布局；MVP 九切；公共弹板淡入淡出和整板按压；竞技场钱包随真实余额变化。行为测试、画面、动效/音效、Editor、原生及签名包分开给结论。

## 取景调查

只读原布局 `D:/sevenepic/原始资源/wnd/unit_max_level_upgrad.csb` 的 `cm_box/n_hero_detail/bg_Panel` 为 680×470，人物原点为 (469,-200)。R58 的两药实际上共用一个界面，但用角色动态包围盒及 ui_face 自动裁切：同一矩形内不同角色大小和脚部裁切不符合原布局。修正入口为 `HeroRosterPortrait.FrameToStage`，把实际 UGUI 视口换算回原画框及原点，不按角色 ID 单独补偏移；两种药均调用同一个设置。保留右边软隐与同一遮罩。

`unit_up.csb` 的舞台高 720，`CENTER/n_portrait` 在屏幕中心右 6 源像素、底部 0。企鹅和花共用的训练立绘使用同一舞台原点。切入过程另保留连续帧 `.artifacts/r59-potion-review/zoom-contact.png`；不能用单张截图证明动画。02:59 的候选记录到 7 个采样点，镜头正交高度从 5.633 降至 4.725，361 和 461 毫秒相同。录屏没有给出相机参数，曲线以单帧及连续动作复核。

## 当前验证状态

末次补修后完整图形回归 `final-revised-ui.xml` 48/48；最终共享灰幕样式再以 `imprint-shared-style-final.xml` 2/2 复拍。刻印白墨由 98 校正到 60（原片 60），暗底由 0 到 16（原片 14），中央底图 38.5→18，原片 37.7→22。外圈 +366ms 的原阈值先红 0.442，按同一源动画整体后移一个 30Hz 帧并单独校准加色后通过，实拍弧光中位亮度 246.7、原片 247.6；其它相位、账号和底图的小差异保留在逐帧图。签名来源完整 smoke 已验证实际隔离工程及错误工程拒绝。首候选签名暂存失败未分发；其原始包经验证移回增量缓存，日志与源码快照保留，使用新候选继续构建和实机验收。

- 公共头像与数量、技能边框已留修前契约/几何失败证据；具体记录见各调查目录。
- 第一轮 Unity 编译命中跨 Agent 尚未完成的编译单位，`formationPanels` 缺失；第二轮缺少同批新星级/列表辅助类；第三轮发现技能生成器局部变量命名冲突。以上均为编译失败，不能计作目标功能的先红用例或视觉验证。修正后重新执行。
- 早期编译成功后已进入真实图形回归。用户退回过的逐项结论按 R59 具体受检图片重新记录。
- 首轮有效图形回归实际 9 项，7 通过、2 失败：画框投影差 0.268 源像素（RenderTexture 整数尺寸改变相机宽高比），训练旧预制 CP 仍用 EpicSeven 而非 DinmedNumbers。前者按实际 UGUI 视口宽高比投影，后者于训练预制重新生成后复验，结果见 02:59 回执。头像居中/觉醒分色、数量行、前序卡明暗、技能选中边框与两项公共弹板控制已通过该批对应契约；未据此判视觉整体通过。
- 第二批有效图形回归 21 项，18 通过、3 失败：新画框原点测试、窄窗换人被材料遮挡、花结果 1.352 秒可见性断言。两药同原片英雄的截图已经实际拍到，但首版截头，故不判相符。第三轮同角色重拍按源 portrait 的 0.8 画作缩放对齐冠顶和眼部；投影测试另发现 `Rect.NormalizedToPoint` 会把屏外原点钳到下边缘，已改无钳制投影，02:59 图形用例已通过。数字误差容许半个源像素以覆盖远处隔离舞台的浮点变换，不容许整像素布局偏移。初批候选和回执保存在 `.artifacts/r59-potion-review/candidate-0214/`。
- 冷结果首次创建立绘需要解析骨骼及分配纹理，可能推迟 1.27 秒之后的结果淡入。已将此准备移到权威回执后、成功音效/动画开始前，实际结果显示仍按原有 1.23 秒遮暗、40 毫秒后内容开始的顺序执行；这不改变服务端结算或奖励。02:59 保留原时间阈值复跑并留存连续采样。
- 磁盘不足时，只清理校验归档后的旧构建 bundle 重复目录。原片、修前截图、R56 ZIP/签名发行目录、R52 母包、当前 R58 与玩家数据保持；回执 `.artifacts/r59-potion-review/retired-build-cleanup.json`。

## 02:59 回归与当时待验画面

以下为 02:59 当时的历史快照；「待复拍」和「尚无回执」只描述该轮，不是当前状态。现状以上文签名包与 Windows 实机小节为准。

- **12 月 1 日 02:59 图形回归 22/22 通过。** 此轮覆盖同英雄两药、企鹅与花的实际提交、技能费用、正常导航顶栏、三页战报、按压亮度及淡入淡出。训练页 640×480 左右切人已能点击，属性当前值、箭头和预览值分列，服务端基础夹攻率为 3.0%。花升星的结果透明度在实际 1.271 秒为 0，1.312 秒为 0.024，1.354 秒为 0.086，1.734 秒为 1。各时刻画面和原始毫秒记录均已保留。[22 项图形回执](../../.artifacts/r59-potion-review/reviewed-visual-core.xml) · [花升星结果入场实测](../../.artifacts/r59-potion-review/candidate-0259/growth/09-result-times.csv) · [训练立绘镜头连续采样](../../.artifacts/r59-potion-review/candidate-0259/growth/entry-zoom.csv)
- **02:59 逐图对照。** 两药已使用与视频对应的赛西莉亚、伊赛丽亚。两次选人画面的下边缘及人物腿前蓝色渐隐仍有差异。红药数量 2 的白色笔画水平中心相对物品中心已在 0.5 像素以内，纵向仍低约 7 像素。训练左边缘的 RGB 中位值由 R58 的 37/54/87 变为 24/38/62，录像为 30/40/57。技能页的三枚铜框、金色选中框与下一等级圆标已能看到，莉莉贝未在 70 人目录，实测拉斯的取景与原片仍有差异。统计 MVP 的小圆角横牌已在三页的实图核对。[三版训练与技能](../../.artifacts/r59-potion-review/training-proof/skill.jpg) · [训练颜色量测](../../.artifacts/r59-potion-review/training-proof/measurements.json) · [三页战报对照](../../.artifacts/r59-potion-review/mvp-r59-reference-all.jpg)
- **02:59 后的再次改动另行验收。** 两药选人前景的底层、软边与取景、道具数量的纵向位置、技能强化角标、训练属性箭头所用原始不透明度纹理，以及第三技能选中态须重新生成并复拍。当前伊赛丽亚夹具经隔离服正常养成接口完成 9 笔交易，三技能 +4/+2/+3，消耗 162,000 金币及 12 魔罗戈拉；同账号赛西莉亚与六星零觉醒拉斯均为 0/0/0。此回执先证明实际账号状态，画面待复拍。[逐阶消耗](../../.artifacts/r59-potion-review/reference-skill-ranks.json)
- **服务端与发布。** 同源 Release 的真 MySQL 测试 718/718 通过；两个独立账号已核对开战扣旗、首通奖励、兑换及幂等重试。原生正常导航的货币断言已接入，需在 R59 签名后以 7868 隔离服和原母包验证。签名包、安装/冷启动、Windows 逐图复核与本轮音效实录当前尚无交付回执。[真库回执](../../.artifacts/r59-potion-review/r59-final-server.trx) · [7857 实服务只读核对](../../.artifacts/r59-potion-review/wallet-7857-readback.json) · [R59 逐页报告](N20261201R59UiReview.html)

## 03:22 复拍与 03:37 两项定向回归

- 03:22 全组 21/22 通过。花升星的结果遮罩在 1.352 秒检查点的透明度为 0.513，低于该次断言的 0.55。另一次公共弹板回归 22/23 通过，战斗技能长按松手后旧断言仍要求渐退面板立即隐藏。03:37 两项定向回归通过。本次花结果在 1.282 秒内容/遮罩透明度分别为 0.0014/0.2327，1.355 秒为 0.0974/0.6479，1.731 秒为 1.0000/0.9775。完整批次与定向复验分开计数。[03:22 全组](../../.artifacts/r59-potion-review/final-visual-core.xml) · [公共弹板初验](../../.artifacts/r59-potion-review/common-panel-regression.xml) · [03:37 定向回归](../../.artifacts/r59-potion-review/timeline-and-hold-regression.xml) · [逐帧透明度](../../.artifacts/r59-potion-review/after/09-result-times.csv)
- 同角色两药中，头像星组从五星变到六星时中心均为 1599.5 像素。与原片各自头像环对齐后，星组中心还差约 2.5–3 像素。左下蓝底取样由旧黑底改为 RGB 17/43/75，原片 14/40/66。伊赛丽亚下裙原片 107/126/146，02:59 为 247/242/241，03:22 为 166/165/172，因此两种药选人仍列有差异。飞翔药数量 2 的可见笔画水平中心与物品中心重合，纵向与原片差 1.5 像素。 [同区域取样](../../.artifacts/r59-avatar/potion-final-measures.json) · [同角色飞翔药](../../.artifacts/r59-avatar/potion-final-ascend.png) · [同角色觉醒药](../../.artifacts/r59-avatar/potion-final-awaken.png) · [数量墨迹](../../.artifacts/r59-avatar/quantity-final.png)
- 莉莉贝原片与拉斯第三技能实拍中，脸部中心均位于画幅宽度约 35% 处。三个独立技能槽、第三槽金框、蓝色魂燃值、冷却时钟、下一级圆标和费用归位。两名英雄的技能图、回合和金币费用不同。主页恢复暗态锁定刻印、技能下成长入口和圆形养成按钮。训练属性当前/预览值分列，九行使用服务端实际数值，企鹅和花两页复用。三页战报只核对本轮修改的 MVP 徽记小圆角边框和位置。 [技能](../../.artifacts/r59-potion-review/training-proof/skill.jpg) · [持有英雄](../../.artifacts/r59-potion-review/page-proof/overview.jpg) · [训练与花](../../.artifacts/r59-potion-review/training-proof/bloom.jpg) · [MVP 局部](../../.artifacts/r59-avatar/mvp/three-mvp-actual.png)
- 报告中的材料、道具与九个页的顶栏也列出正常入口的回归单帧。飞翔药静态对照选用浮窗已关闭且数量为 2 的帧。00:36 原片实际长按增益卷轴，隔离账号实际长按英雄召唤券，两物品标题行数及说明不同。此前背包采集脚本截到上个弹窗的渐退帧，已将采集条件改为先等旧浮层关闭，再检查当前药名和透明度。 [五个材料分栏](../../.artifacts/r59-potion-review/page-proof/bag-materials.jpg) · [道具静态和长按](../../.artifacts/r59-potion-review/page-proof/bag-tools.jpg) · [九个页的顶栏](../../.artifacts/r59-potion-review/page-proof/headers.jpg)
- 02:42.767 原片花升星声音与工程 HeroLevelUp 样本的相关系数为 0.795。两药提交共用这段项目音源，技能强化成功使用已确认的通用确认音。原视频没有两药提交，当前环境不能人工监听扬声器；实际播放器输出待证。 [播放原片和候选素材](../../.artifacts/hero-growth-review/audio/matched-events.mp3) · [波形匹配](../../.artifacts/hero-growth-review/audio/pairs.json)

## 本轮修改文件与位置

源码提交 `c97c43b5ae8e4bd99b9f3cb36c393ab20d95c263`。全部 201 个变更文件均按该提交的 Git 原始内容取 SHA-256，文本逐段记新增/删除行区间，二进制记录长度与摘要。 [完整机器可读清单](../../.artifacts/r59-potion-review/changed-files.json)

### 两种灵药共用选人、取景和技能栏

- 两药选人。原画、动态立绘、技能和同一选人板。 [Assets/Game/Editor/ArenaUiBuilder.GrowthBag.cs 第 119 行](../../Assets/Game/Editor/ArenaUiBuilder.GrowthBag.cs#L119)
- 取景。屏幕视口、源舞台坐标与角色原点。 [Assets/Game/Modules/Home/Scripts/HeroRosterPortrait.cs 第 45 行](../../Assets/Game/Modules/Home/Scripts/HeroRosterPortrait.cs#L45)
- 技能等级。同账号实际技能阶数和快速切人时的应答校验。 [Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.GrowthBag.cs 第 415 行](../../Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.GrowthBag.cs#L415)
- 静态原画材质。静态立绘下沿渐变。 [Assets/Game/Modules/Home/Res/Materials/PotionIllustrationShade.mat 第 15 行](../../Assets/Game/Modules/Home/Res/Materials/PotionArtShade7F43.mat#L15)
- 动态立绘材质。骨骼画面下沿渐变。 [Assets/Game/Modules/Home/Res/Materials/PotionPortraitShade.mat 第 15 行](../../Assets/Game/Modules/Home/Res/Materials/PotionPortraitShade.mat#L15)
- 色彩合成。使用源素材的颜色空间合成两层渐变。 [Assets/Game/Modules/Arena/Resources/AstralOathArenaDraftPortrait.shader 第 85 行](../../Assets/Game/Modules/Arena/Resources/DraftPortrait.shader#L85)
- 技能与战力墨迹。技能预制生成和 DIN 战力字体材质。 [Assets/Game/Editor/ArenaUiBuilder.HeroSkillButton.cs 第 37 行](../../Assets/Game/Editor/ArenaUiBuilder.HeroSkillButton.cs#L37)
- 战力字体材质。战力字形描边。 [Assets/Game/Common/Res/Materials/DinmedPowerOutline.mat 第 40 行](../../Assets/Game/Common/Res/Materials/DinmedPowerOutline.mat#L40)

### 英雄主页、头像和物品数量

- 英雄卡战力。选人、排序与英雄卡复用同一持有英雄的战力。 [Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.cs 第 462 行](../../Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.cs#L462)
- 公共头像。星组中心、星数和觉醒星。 [Assets/Game/Common/HotUI/HeroGradeStars.cs 第 23 行](../../Assets/Game/Common/HotUI/HeroGradeStars.cs#L23)
- 物品数量。统一物品数量墨迹与底部位置。 [Assets/Game/Modules/Home/Scripts/EquipmentItemCardBinder.cs 第 35 行](../../Assets/Game/Modules/Home/Scripts/EquipmentItemCardBinder.cs#L35)
- 英雄资料。底部通用养成按钮。 [Assets/Game/Editor/ArenaUiBuilder.GrowthOverview.cs 第 11 行](../../Assets/Game/Editor/ArenaUiBuilder.GrowthOverview.cs#L11)

### 训练、技能与结果板

- 训练布局。企鹅与花共用的左右栏、九项属性、库存与提交。 [Assets/Game/Editor/ArenaUiBuilder.HeroGrowth.cs 第 197 行](../../Assets/Game/Editor/ArenaUiBuilder.HeroGrowth.cs#L197)
- 训练数据。当前值和预览值分列。 [Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.GrowthPresentation.cs 第 206 行](../../Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.GrowthPresentation.cs#L206)
- 技能强化布局。三个共享技能、铜框与选择状态。 [Assets/Game/Editor/ArenaUiBuilder.HeroGrowth.cs 第 392 行](../../Assets/Game/Editor/ArenaUiBuilder.HeroGrowth.cs#L392)
- 技能强化数据。技能说明、下级效果和服务端费用。 [Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.GrowthPresentation.cs 第 243 行](../../Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.GrowthPresentation.cs#L243)
- 结果字重。标题、数值和正文使用各自材质。 [Assets/Game/Editor/ArenaUiBuilder.HeroGrowth.cs 第 563 行](../../Assets/Game/Editor/ArenaUiBuilder.HeroGrowth.cs#L563)
- 结果标题材质。强调文字描边。 [Assets/Game/Modules/Home/Res/Materials/GrowthResultEmphasis.mat 第 40 行](../../Assets/Game/Modules/Home/Res/Materials/GrowthResultEmphasis.mat#L40)
- 结果正文材质。正文较暗描边。 [Assets/Game/Modules/Home/Res/Materials/GrowthResultBody.mat 第 40 行](../../Assets/Game/Modules/Home/Res/Materials/GrowthResultBody.mat#L40)
- 结果时序。遮罩和结果内容分别计时。 [Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.GrowthPresentation.cs 第 385 行](../../Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.GrowthPresentation.cs#L385)
- 夹攻率。成长数据回传共享战斗实际使用的默认值。 [Server/Host/Inventory/InventoryStore.Growth.cs 第 185 行](../../Server/Host/Inventory/InventoryStore.Growth.cs#L185)

### 弹板生命周期、长按和战报

- 共用弹板。打开、关闭与作用域。 [Assets/Game/Common/HotUI/UIPanelBase.cs 第 20 行](../../Assets/Game/Common/HotUI/UIPanelBase.cs#L20)
- 按住面板。按住整板时保护底图和文字亮度。 [Assets/Game/Common/HotUI/UIPanelBase.cs 第 115 行](../../Assets/Game/Common/HotUI/UIPanelBase.cs#L115)
- 淡入淡出。共用透明度动画、取消和输入。 [Assets/Game/Common/HotUI/WindowFade.cs 第 52 行](../../Assets/Game/Common/HotUI/WindowFade.cs#L52)
- 技能长按。按住技能打开通用信息板。 [Assets/Game/Modules/Home/Scripts/HeroInformationBinder.cs 第 82 行](../../Assets/Game/Modules/Home/Scripts/HeroInformationBinder.cs#L82)
- 签到长按。奖励预览长按与领取演出独立。 [Assets/Game/Modules/Home/Scripts/MerurinAttendanceBinder.cs 第 48 行](../../Assets/Game/Modules/Home/Scripts/MerurinAttendanceBinder.cs#L48)
- MVP 徽记。同一统计列的小圆角九切底图。 [Assets/Game/Modules/BattleScene/Editor/BattleResultAssets.cs 第 163 行](../../Assets/Game/Modules/BattleScene/Editor/BattleResultAssets.cs#L163)

### 共用钱包和正常导航

- 导航读取。打开使用共用钱包的页面。 [Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.Mail.cs 第 118 行](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.Mail.cs#L118)
- 钱包刷新。同一登录会话刷新与超时。 [Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.AccountHeader.cs 第 15 行](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.AccountHeader.cs#L15)
- 顶栏显示。按类型显示权威余额。 [Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.AccountHeader.cs 第 50 行](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.AccountHeader.cs#L50)
- 兑换后刷新。兑换成功后刷新页面和共用钱包。 [Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.TowerShop.cs 第 144 行](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.TowerShop.cs#L144)
- 服务端钱包。同一事务读取货币与修订号。 [Server/Host/Mail/MailStore.cs 第 98 行](../../Server/Host/Mail/MailStore.cs#L98)
- 资源修订。计入扣旗、首通和兑换凭据。 [Server/Host/Mail/MailStore.cs 第 118 行](../../Server/Host/Mail/MailStore.cs#L118)
- 关卡目录。同一玩家的旗帜和征服点。 [Server/Host/ArenaTower/TowerStore.cs 第 56 行](../../Server/Host/ArenaTower/TowerStore.cs#L56)
- Windows 验证。比较页面实际数字、关卡接口与钱包摘要。 [Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.TowerBattleVerification.cs 第 227 行](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.TowerBattleVerification.cs#L227)

### 末次相位、灰幕与签名来源

- 刻印灰幕。共用高精度材质避免顶点暗色跳档。 [Assets/Game/Editor/ArenaUiBuilder.HeroGrowth.cs 第 653 行](../../Assets/Game/Editor/ArenaUiBuilder.HeroGrowth.cs#L653)
- 灰幕材质。灰幕精确颜色与覆盖度。 [Assets/Game/Common/Res/Materials/SourceBackdrop.mat 第 40 行](../../Assets/Game/Common/Res/Materials/SourceBackdrop.mat#L40)
- 外圈相位。两圈统一的声音相对源帧校准。 [Assets/Game/Modules/Home/Scripts/HeroGrowthCirclePlayback.cs 第 117 行](../../Assets/Game/Modules/Home/Scripts/HeroGrowthCirclePlayback.cs#L117)
- 外圈加色。单独校准外弧而不放大峰值。 [Assets/Game/Modules/Home/Res/Textures/Inventory/Growth/PromotionRing.shader 第 80 行](../../Assets/Game/Modules/Home/Res/Textures/Inventory/Growth/PromotionRing.shader#L80)
- 实际工程来源。签名记录实际编辑器源并传递到验证器。 [Tools/Content/Package-Unity.ps1 第 18 行](../../Tools/Content/PackageUnity.ps1#L18)
- 来源复验。来源错误时拒绝签发。 [Tools/Content/Release.ps1 第 19 行](../../Tools/Content/Release.ps1#L19)

### 共用预制与实际引用

- HeroSkillButton，GUID `5696e499f14d63144849189e434bb7b1`。 [预制身份第 2 行](../../Assets/Game/Common/Res/Prefab/HeroSkillButton.prefab.meta#L2)。实例见 [HeroInventory.prefab 第 163983 行](../../Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab#L163983)、[HeroInformation.prefab 第 4947 行](../../Assets/Game/Modules/Home/Res/Prefab/HeroInformation.prefab#L4947)。
- RoundActionButton，GUID `2e94421ed673b6548935b924019b7b71`。 [预制身份第 2 行](../../Assets/Game/Common/Res/Prefab/RoundActionButton.prefab.meta#L2)。实例见 [HeroInventory.prefab 第 170073 行](../../Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab#L170073)。
- HeroAvatar，GUID `4555729892a9d08438d32554f911def3`。 [预制身份第 2 行](../../Assets/Game/Common/Res/Prefab/HeroAvatar.prefab.meta#L2)。实例见 [HeroInventory.prefab 第 185638 行](../../Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab#L185638)、[ArenaTower.prefab 第 22151 行](../../Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab#L22151)。
- HeroRosterCard，GUID `15f320ebca263b143bdebd45eac7f78a`。 [预制身份第 2 行](../../Assets/Game/Common/Res/Prefab/HeroRosterCard.prefab.meta#L2)。实例见 [HeroInventory.prefab 第 193087 行](../../Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab#L193087)、[ArenaTower.prefab 第 23256 行](../../Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab#L23256)、[ArenaDraft.prefab 第 42207 行](../../Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab#L42207)。
- EquipmentItemCard，GUID `75cf87a677ef6274ab9860c81ea0645a`。 [预制身份第 2 行](../../Assets/Game/Common/Res/Prefab/EquipmentItemCard.prefab.meta#L2)。实例见 [HeroInventory.prefab 第 163185 行](../../Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab#L163185)。
- PromotionOffering，GUID `79341aa89e3123a41bdabb836c6577b7`。 [预制身份第 2 行](../../Assets/Game/Modules/Home/Res/Prefab/PromotionOffering.prefab.meta#L2)。实例见 [HeroInventory.prefab 第 172053 行](../../Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab#L172053)。
- HeroInventory，GUID `5df659e978850ac4abd5aaa2b21c121a`。 [预制身份第 2 行](../../Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab.meta#L2)。
- HeroInformation，GUID `86bc14884c5d8e244aa210d2b1e2b2a5`。 [预制身份第 2 行](../../Assets/Game/Modules/Home/Res/Prefab/HeroInformation.prefab.meta#L2)。
- BattleResultColumn，GUID `b000a964f798fbf4cb3938256dd38a38`。 [预制身份第 2 行](../../Assets/Game/Modules/BattleScene/Res/Prefab/BattleResultColumn.prefab.meta#L2)。实例见 [BattleResult.prefab 第 5435 行](../../Assets/Game/Modules/BattleScene/Res/Prefab/BattleResult.prefab#L5435)。
