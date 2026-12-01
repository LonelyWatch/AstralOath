# R57–R58 画面还原与复核

本轮依据用户文件名为 `Screenrecorder-2026-11-30-00-17-59-705.mp4` 的录屏修正背包、英雄养成及顶栏，战后统计另对照 11 月 28 日原录屏。原片未标注发布日期、客户端版本或播放倍速，逐帧时点按文件时间轴记录，不据文件名推断原作版本。角色形态列在 [46 项交互对照报告](N20261130HGroAArB3F6.html)。报告可切换原片、R56 修前、R57 候选及 R58 实拍，图形模式和 Windows 播放器分别标注，原尺寸图片可独立打开。

## 修订位置与依据

- 背包详情和长按提示复用 Common 的 `ItemTooltip.prefab`。绑定类从 Mail 移至 `Assets/Game/Common/HotUI/ItemTooltipBinder.cs`，保留 `.meta` GUID，Mail、FoundationDemo 和 Home 使用相同预制。详情的类别、库存和说明来自服务端配置。两种灵药选人使用公用头像和原片右边缘立绘渐隐效果。入口在 `Assets/Game/Editor/ArenaUiBuilder.GrowthBag.cs`、`HeroInventoryBinder.GrowthBag.cs` 及其相关表现文件。
- 养成使用原图 `upgrade_star` 常驻金色花托，确认时使用 `uieff_char_promotion_star`，背后环使用 `hero_enchant_circle`。`HeroPromotionStarPlayback.cs`、`HeroRosterPortrait.cs` 和 `PromotionRing.shader` 管理显示、上白下暗的加色和取消释放。对照 02:43.25 的同相位，原片上下弧亮度比为 2.74，最终候选为 2.69。02:04 选材、02:14 成功、02:38 用花及 02:55 觉醒各自留帧。
- 升级和升星共用 `Styles/GreenCost/ConfirmButton.prefab`，价格、金币图标和文字各有独立节点。`ArenaUiBuilder.HeroGrowth.cs`、`HeroInventoryBinder.GrowthPresentation.cs` 中的结果板按 `dlg_promote_levelup.csb`、`dlg_promote_reward_stat.csb` 重排属性、金色增量三角和蓝色渐变条，遮罩覆盖下方材料。技能末行费用下移分隔线，保留完整的强化步骤。
- 觉醒背景使用原版 `zodiac_sky` 的七组发射器及星点，`HeroAwakeningSky.cs` 按窗口生命周期释放。项目逐阶觉醒按钮按既定规则禁用，通过灵药完成六阶觉醒。
- 顶栏原图、昵称黑描边与 Rank 原数字由 `ArenaUiBuilder.AccountHeader.cs`、`AccountHeader.cs`、`HomeWindowBinder.cs` 及原资源导入器维护。各页面使用同一 `AccountHeader.prefab`，资源和快捷功能状态由页面配置控制。
- 战后统计在 `BattleResultBinder.cs`、统计列预制和 `Tools/BattleScene/ImportBattleResult.py` 中统一修正底板、边框及入场。原片 05:03.418 显出空框，05:03.665 出现首列，05:04.199 八列就位。复拍检查透明渐变、逐列入场、关闭和三页签。

具体源文件、原片时点与各入口实拍在模块 [Home README](../../Assets/Game/Modules/Home/README.md)、[BattleScene README](../../Assets/Game/Modules/BattleScene/README.md) 及 HTML 各状态中对应。

## 行为与配置验证

服务端完整测试为 717 项通过，零失败、零跳过，回执 `.artifacts/r57-visual/complete-server.trx`。035–037 排序、说明和外壳配置的回归包括真实 MySQL，失败样例与修复回执保留在同一验收目录。

发布 Host 的恢复演练将 R56 的 034 升到 037，核对 73 张表、运营自定义配置和再次迁移幂等，并检查被改动的历史迁移会遭拒绝。回执为 `.artifacts/arena-r57/config-upgrade-rehearsal.json`，对应 Host SHA-256 `74090783D12FDB6AB4D93774AB4482954C682305D2C738F42979C9A383234AB4`。

共享费用按钮预制检查 5 项通过，完整图形流程 8 项通过。标题末修后重跑背包及顶栏 2 项通过，最后详情颜色修订再跑背包 1 项通过；后两轮与原用例重叠，不相加作为独立覆盖数。回执分别为 `.artifacts/r57-visual/prefabs-final.xml`、`visual-final-r57.xml`、`bag-header-final-r57.xml` 和 `bag-color-final-r57.xml`。

## 视听边界

原片与项目使用不同英雄及库存时，报告按同一操作状态对照。灵药成功沿用用户指定的花升星演出。技能成功音采用用户指定的原版通用确认音，录屏在提交前结束，无法以此认定原作专属成功音。音源、原轨切片和实际播放事件在报告中保留。

背包整理、出售按本轮录像可见入口还原。刻印展示说明与加成。逐阶觉醒、圣域和溢出返还仍按当前已接入的项目规则说明，各状态的适用范围须随画面对照一起阅读。

## 本轮状态

R57 已打包并激活。内容源码为 `5a2772d0`，最终构建 ID 为 `ffbb860201114413b7ffc83707b52cff`，复用基线 `4bc3fc1a8d35492697d357f385c98e6d` 与 Windows 0.1.28。构建前对本轮 56 个非元数据输入逐项比较镜像，差异为零。签名清单含 110 个资源，归档共 165 项、2,489,319,327 字节，ZIP SHA-256 为 `e2afc623c6a953417bc43939e3afb354879384217e158e5eec74e98ecb8f1e1d`。[完整 ZIP](../../.artifacts/windows-r57/AstralOath-R57-Windows.zip) · [归档回执](../../.artifacts/windows-r57/archive.json) · [原试玩入口](../../.artifacts/windows-r52/%E7%8B%AC%E7%AB%8B%E8%AF%95%E7%8E%A9.cmd)

原游戏和内容服务已切到 7852、5392，原库已应用 037。停写备份、隔离恢复及逐表核对通过，保留原有 73 张表的数据。[实库升级](../../.artifacts/arena-r57/r57-inplace-upgrade.json) · [停写与备份](../../.artifacts/arena-r57/r57-fenced-backup.json)。签名包中保留原母包的全部运行文件，开发机生成缓存曾为归档腾出空间，签名试玩资源、候选 ZIP、源快照及编译输出留存，已清理可重建缓存和重复的 bundle 副本。

HTML 的 46 个状态、135 张图片解码、442 处链接、5 类筛选、叠图滑块和 390 宽布局已经实际打开检查。独立复核前记录 30 项在说明范围内相符、1 项差异；复核后将亮环和刻印改判差异，R57 候选为 28 项相符、3 项差异、11 项按项目要求显示及 4 项缺证。最终 Windows 安装与冷启动正在复核，结果随后补记。

## R58 独立复核后的修订

### R58 包与现行入口

R58 签名构建实际退出 0，源提交 `b3e048b53040f60a687c3459711e0df1beec1cda`，构建 `bfe9d2edf9ef4d8790ff3d7c3b0d5fdc`。复用 Windows 0.1.28 / R52 母包和基线 `4bc3fc1a8d35492697d357f385c98e6d`。构建前核对本轮 33 个非元数据资产输入与镜像逐字相同；本轮拥有的 `.meta` 同样核对一致，原有字体、场景和无关元数据改动未纳入提交。

完整 ZIP 含 165 项，签名资源 110 个，总计 2,489,620,198 字节。SHA-256 为 `7e5213d9c61bad35a6ed848e050b5f920c4551224b13a1878a599c7dcd258020`。归档前后核对原构建、签名清单及 ZIP 条目内容，并检查母包公钥。[R58 ZIP](../../.artifacts/windows-r58/AstralOath-R58-Windows.zip) · [归档回执](../../.artifacts/windows-r58/archive.json) · [构建回执](../../.artifacts/r58-visual/build/Win64/hot-v58-bfe9d2edf9ef4d8790ff3d7c3b0d5fdc/package.complete.json) · [原试玩入口](../../.artifacts/windows-r52/%E7%8B%AC%E7%AB%8B%E8%AF%95%E7%8E%A9.cmd)

原 7852 游戏与 5392 内容服务已切至 R58，原 R52–R57 入口均可转至本版。后端 15 个文件逐项与 R57 ZIP 相同，迁移保持 037；停写加密备份及隔离恢复核对通过，原有 73 张表保持。原生安装与下一进程结果见下节，服务切换本身不能当作 Windows 玩法验收。[升级回执](../../.artifacts/arena-r58/r58-inplace-upgrade.json) · [备份验证元数据](../../.artifacts/arena-r58/r58-fenced-backup.json)

为保留本轮交付包并腾出原生验收空间，校验签名资源后清理了可重建 OutputCache；ZIP 完整逐项验证后，清理了原始构建中重复的 bundles 树。母包、R57/R58 归档、现行签名资源、编译输出和源快照保留。[派生缓存记录](../../.artifacts/r58-visual/derived-cache-cleanup.json) · [归档重复件清理记录](../../.artifacts/r58-visual/raw-duplicate-cleanup.json)

### Windows 实际运行

使用原 R52 的 `client/AstralOath.exe` 更新到 R58，实际提示 8 项变更、42,004,886 字节；下载、校验并出现“请退出并重新打开游戏”的提示。点击退出后窗口仍在，随后通过正常关闭窗口完成退出，不把此记录当作退出按钮已验证。安装指针为 58/57，110 个签名对象全部校验通过。新进程确认 `BOOT_OK release=58` 与 `CONTENT_ACTIVE version=58`，没有在旧进程里热替换业务。[安装完成实拍](../../.artifacts/r58-verification/native/install01/05-complete.png) · [安装校验回执](../../.artifacts/r58-verification/native-installed-content.json)

原生养成两轮均退出 0：企鹅到上限、普通花升星、飞翔与觉醒灵药实际扣费、显示结果并返回原详情。普通花和两药的透明前景均实际渲染，不能只以 RT 对象存在作为效果通过。第一轮与前台监测的复跑分别保留：[首轮回执](../../.artifacts/r58-verification/native/hero-growth/growth/receipt.json) · [前台复跑](../../.artifacts/r58-verification/native/hero-growth-focus/growth/receipt.json)

首轮花在 +247/+385/+532 毫秒的金框仍近静态颜色，而同期法阵与人物已变化，+783 毫秒才明显变白，**该轮没有通过逐帧相位比对**。前台复跑时 +243 毫秒有 5,794/5,879 个不透明星框像素变亮、+368 毫秒全亮、+780 毫秒回落；两药两轮均正常。前台监测启动初两项不在目标窗口，后 283 项均属于目标窗口。现有证据无法单独归因于冷加载、焦点或截图开销，因此不修改原动画速度、不称所有环境都逐帧一致；报告将这一项列为有差异。[首轮量化](../../.artifacts/r58-verification/native/native-foreground.json) · [首轮帧](../../.artifacts/r58-verification/native/native-foreground.jpg) · [前台量化](../../.artifacts/r58-verification/native/native-foreground-warm.json) · [前台帧](../../.artifacts/r58-verification/native/native-foreground-warm.jpg)

手动胜利、手动败北、机器人先手团灭三场真实运行均退出 0，三页战斗统计、胜负演出及返回均已实际查看。胜局 2464×1200，另两局 1920×1080。首次三个新客探针都提前在签到的临时隐藏勾上断言，尚未进入战斗即停止；保留失败记录，再用相同已领取账号重新打开后进入实际战斗，不把第一轮误记为战斗通过。[胜利回执](../../.artifacts/r58-verification/native/battles/win/receipt.json) · [败北回执](../../.artifacts/r58-verification/native/battles/loss/receipt.json) · [先手团灭回执](../../.artifacts/r58-verification/native/battles/opening-loss/receipt.json) · [九页统计实拍](../../.artifacts/r58-verification/native/battles/statistics-native.jpg)

普通暖启完成签名元数据预检及重新打开，更新服务逐请求记录只有三次元数据 GET（其中一次是启动前检查），业务资源下载为 0 字节。手动抓取的若干主页/顶栏图实际仍在签到，未放入这些状态作为证据；本轮 22 项原生映射均使用真正对应的单帧或等比裁图。测试播放器和自有 7867 已关闭，主 7852、5392、MySQL 保持。电脑按用户最新要求保持开机。[完整原生摘要](../../.artifacts/r58-verification/native/summary.json) · [暖启请求记录](../../.artifacts/r58-verification/native/warm-requests.log) · [收尾核对](../../.artifacts/r58-verification/native/cleanup.json)

最终 HTML 共 46 项：29 项在说明范围内相符、2 项有差异、11 项按项目设计、4 项证据不足。两项差异分别是缺少账号数据的亲密度/刻印排序置灰，以及上述首次花迟亮。仍缺原片技能提交成功等直接证据与独立 Windows 输出录音，不能笼统称全功能和视听均与原版一致。Edge 最后复验两入口逐字节一致，201 张图像成功解码、660 个本地链接、五类筛选、31% 滑动叠图和 390×844 窄屏均通过。首验发现包 SHA 的长 code 使窄屏撑宽，已用可换行规则修复并保留失败图。[报告最终回执](../../.artifacts/hero-growth-review/report-qa/r58-final.json) · [桌面叠图](../../.artifacts/hero-growth-review/report-qa/desktop-overlay.png) · [窄屏](../../.artifacts/hero-growth-review/report-qa/mobile.png)

源码本地提交为 `b3e048b5`，最终验收文档提交为 `75c9f499`。远端同步未完成：两次 fetch（默认及 HTTP/1.1）和一次 push（HTTP/1.1、系统 Schannel）均报 `Recv failure: Connection was reset`。未修改远端、未强推，不能称已同步 `origin/main`；网络恢复后应重取远端状态再正常推送。本机包、服务和已验证的 HTML 不受此传输阻塞影响。

### 修订过程

R57 的二次检查发现，升星成功亮环虽已修正上下明暗，但同画幅拟合半径仍比原片大约 17%。在 1232×600 的统一画幅上，原片中心约为 (623.45,296.90)、半径 236.69，R57 中心为 (615.15,290.62)、半径 277.35。刻印弹板的双列内容也偏亮，且原片从装备页打开、R57 从英雄概览打开，幕下可见内容不同。R57 已签名，因此保留其包和报告作为候选记录，后续修正使用 R58 版本。

R58 仅在成功扫光期间校正亮环的缩放与中心，保留正常预览态和人物取景。刻印窗恢复相同的底层页面，列图标、文本与等阶分别按原片亮度复核。企鹅升级结果的前后等级都使用橙色，升星结果继续将原上限显示为白色。回归分别检查两种颜色路径。

R58 使用相同的 037 配置与服务端，不新增数据库迁移。最终图形、签名和 Windows 原生结果已在本节分别列证。R57 的现有实库升级和候选安装记录保留，后续通过状态不会倒填为 R57 通过。

结果板的独立过渡首次初始化遗漏 CanvasGroup，`.artifacts/r58-visual/visual-final-r58.xml` 实际 4 项通过、4 项失败。补齐组件后，相同完整流程 `.artifacts/r58-visual/visual-corrected-r58.xml` 为 8/8，通过了背包两药、企鹅、花、顶栏、战报及预制契约。新增时序断言同时检查 1.35 秒已开始、1.43 秒未提前完成、1.72 秒显全，实拍透明度分别约 .028/.326/1.000。普通企鹅结果继续使用通用 .18 秒，两药与花复用独立结果 WindowFade，在成功音后 1.27 秒开始 .43 秒入场，前奏退出与结果进入并行。

最终将背景遮挡与正文分离，从成功音后 1.23 秒启动背景、1.27 秒启动正文。背景 494 毫秒曲线由原片两处固定顶栏图形的可见度换算，不把显示 RGB 比值直接当线性 Canvas Alpha。最终三个阶段的右顶栏实拍比为 .730/.632/.426，原片为 .724/.629/.421。`WindowFade.EnterAsync(seconds, AnimationCurve)` 提供专用曲线，默认窗口与退出仍保留原行为。青白横光与星点按可见形态选用 `uieff_msgbox_title.cfx`，原 CSB 只有空 `n_eff`，未将资源匹配说成已确认原脚本调用。复用 `MerurinClaimEffect`，默认白色不改变签到或技能，实例色用于本次冷光。最终完整图形 `.artifacts/r58-visual/backdrop-light-final-r58.xml` 为 8/8；此前横光定向 3/3 与完整 8/8 的覆盖重叠，不累加。下弧局部色温、光带冷色及随机星点仍有轻微差异，报告逐项注明。

### 原花托节点、合成与时序调查

原 `unit_up.csb` 的花位包含八颗独立青晶、两条金横饰、170×161 星框和底光。首次实现遗漏青晶等独立节点。R58 新增 `PromotionOffering.prefab`，预览与两药前奏嵌套同一 GUID `79341aa89e3123a41bdabb836c6577b7`。2464×1200 原片与项目星框都约为中心 (1247,681)、284×269，横饰同为 (975,695)/(1519,695)、约 290×50。原紫花约 173×173，项目白花约 174×174，物品不同导致图案和颜色不同。

新预制第一次生成时，在零尺寸节点上新增比例约束产生序列化 NaN，图形流程实际 5 项通过、3 项失败（共 8 项），回执 `offering-final-r58.xml`。修为先设置有效设计尺寸再配置比例，并在所有子 RectTransform 检查有限坐标。修后完整流程 8/8，通过回执 `offering-geometry-final-r58.xml`。另同步修正用药异步回包和异常显示在窗口关闭后的访问保护。

成功骨骼曾跳至 1 秒、粒子仍从 0 秒起播，现使用相同起点。白金光曾被 UGUI 固定金框覆盖，改为独立透明前景渲染，RawImage 建于花图、星框、青晶和底光之后，光叠在这些静态层上方，依附原肖像生命周期释放。半透明黑罩在线性颜色空间直接以原 Alpha 混合，会把原应约 128 的底部青晶渲染到约 188，须按颜色空间转换遮罩强度。

连续取帧还发现，先编码一张 PNG 再相对等待下一张会使动画相位推迟。图测现先取 GPU 快照，按实际起点记录相对时间，统一结束后再编码。原片成功声音起点 162.767 秒；其后约 .242/.325/.366/.448/.489 秒，上弧半径依次约 203/272/263/242.5/237 像素（画幅缩至 1232×600），约 .654–1.19 秒维持 234 像素。163.996 秒开始背光变化，164.119 秒可辨结果标题，164.490 秒主体显全。对照时须比较同起点轨迹。[原片轨迹](../../.artifacts/r58-visual/growth-proof/reference-timing.jpg) · [结果板首次出现](../../.artifacts/r58-visual/growth-proof/reference-result-first.jpg)
