# R60 英雄交互、编辑器入口与单文本数字

2026-12-02：11 个主状态与两处共享徽章已按图像 SHA 完成**限定区域验收**；最终 Windows 新母包已构建并签名，实际分发、安装切换与该包 Player 验收仍待。本报告不称全画面与原版完全一致，不把 Editor 图形测试当作实机交付。

[原片／修前／修后交互对照](R60UiFollowup.html)保留并排、滑动叠图与原图入口。[通用提示的原片、修后八帧及音源](../../.artifacts/toast-review/report.html)和[本轮主页菜单](../../.artifacts/home-menu-followup/report.html)分别验收，R59 历史图与版本不覆盖。

## 最终构建与实际分发边界

- 产品源 `e4ec2c0803052c2b39222599de12d6e9ac038cdf`，Unity 2022.3.62f3、Windows x64／IL2CPP、app **0.1.29**、签名内容 **60**。包含停止 Play 前解绑相机 RT 的追加修复。
- 新母包 `.artifacts/b60-complete/Win64/player-v60-44e6372f5edb4a0bb1bddc2707612963`；签名内容 `.artifacts/releases/player-v60-44e6372f5edb4a0bb1bddc2707612963`；baselineId **66ea2f3a74c5496d8bc088984e847690**。[母包身份](../../.artifacts/b60-complete/Win64/player-v60-44e6372f5edb4a0bb1bddc2707612963/player-baseline.json)、[内容身份](../../.artifacts/b60-complete/Win64/player-v60-44e6372f5edb4a0bb1bddc2707612963/package.complete.json)与[签名清单](../../.artifacts/releases/player-v60-44e6372f5edb4a0bb1bddc2707612963/manifest.json)实际存在并对应。
- [最终 Windows 构建回执](../../.artifacts/hero-ui-followup/BuildFinalR60.log)退出 **0**，完成同批集成签名。[服务端独立 Release 发布](../../.artifacts/hero-ui-followup/ServerPublish.log)到 `.artifacts/hero-ui-followup/ServerPublish`，不据此声称原服务或玩家库已切换。
- Common／Bootstrap 的 AOT 合同改变，必须新母包，不能作为兼容 R52／0.1.28 的业务热更。旧 `5e81b0c7…`／baseline `79c8a32f…` 虽已签，但不含追加 RT 修复，从未分发，仅为演练候选。
- 新包真实 Prepare 首次将 Unity 合法原生路径 `AstralOath_Data/Resources/unity default resources` 误判为非法路径，[失败日志](../../.artifacts/hero-ui-followup/PackFinalR60.log)保留。工具修复与回归进行中；这与 Native 编译、签名是否成功分开记录。实际安装、切换、Player 及分发尚未取得通过回执。

## 当前原版对照与已知差异

原片为用户 11 月 30 日提供的录屏，实际录制日、发布日期和额外变速未确认。`01:43` 刻印说明、`01:54` 成长入口、`03:14` 技能强化等均实际查看。原片莉莉贝等角色与项目拉斯等账号不同，等级、星数、技能与钱包数量分别记录，不做整图像素相等结论。

当前 11 项覆盖两个英雄页入口、刻印两入口与内部点击、三技能长按和三技能强化选择，另补真实关卡／布阵两处共享徽章。8 张图取 `CaptionUi`，3 张刻印图沿用展示代码未改的 `MigratedUi`，不把旧图称新采集；徽章取 `BadgePages`。每项均有修前、实际看图观察、当前 SHA 与限定结论；[协调者决策](../../.artifacts/hero-ui-followup/review-decisions.json)绑定原图 SHA，换图不继承批准。

源 `unit_detail.csb` 四个圆按钮标题均开启近黑描边，ARGB `[255,26,26,26]`、宽度 1，阴影关闭、daum 24／缩放约 0.74，详见 [源字段](../../.artifacts/hero-ui-followup/CaptionSource.json)。独立 RoundCaption 材质已修白色字缘；成长四标题实际复核，装备三标题与白衣重合的低对比没有冒列为已还原范围。

当前保留的差异：钱包夹具部分数量为横线；刻印说明行文与原片潜能开发说明不同，下面完整滚动区未有最终 Player 图；法阵未取得逐帧同相位对照；音频没有人工听验回传。它们不是都能归为账号差异，也不因测试通过而消失。

## 追加实际验证及失败历史

- `numeric-edit-verified.xml` **55/55**、`ui-verified.xml` **29/29**；迁移后 `MigratedUi.xml` **6/6**，`CaptionUiVerified.xml` **2/2**，真实关卡／布阵 `BadgePagesFinal.xml` **5/5**。旧捕获恢复、已删 tens binding 与淡出即时断言失败保留，不冒充用户行为真红，不重复相加测试数。
- 普通 Editor 经实际 Ctrl+P 看见登录→加载→Home 自动签到：[完整图](../../.artifacts/hero-ui-followup/EditorFinalHome.png)、[流程](../../.artifacts/hero-ui-followup/EditorFlow.json)。没有 smoke、强制账号或跳过登录；单帧只证明该时刻，前序步骤由流程记录。该图拍于 RT 修复前，不是 Player、远程签名下载或修后停止无错的证明。
- Stop Play 暴露相机仍引用待释放 RT。`PortraitTargetRed.xml` **2 项均失败**；只解绑自有 camera.targetTexture 后再释放，`PortraitTargetGreen.xml` **2/2**，提交 **e4ec2c08**。不外推覆盖所有带法阵的 EditMode 嵌套清理，该未覆盖边界另见 [SourceReview](../../.artifacts/hero-ui-followup/SourceReview.md)。
- 首构建发现真实 YooAsset `CollectPath` 漏迁移：扫描 **7,416 条**，`CollectorRed.xml` **14 总／13 过／1 失败**、**14,607 条**双向路径错误。仅应用 **7,378 条 CollectPath** 映射，其余字段及 GUID 保留，`CollectorGreen.xml` **14/14**，提交 **fb6fb835**。直接原生 AssetDatabase 检查不借兼容映射遮蔽。
- 二轮母包签名曾因 StrictMode 读取缺失可选 PreservedPaths 失败，修工具后旧候选签名成功；包含 RT 修复的新包另重新编译、签名通过。失败完整日志及最终成功回执在 HTML 分阶段列出，不抹掉失败。
- 通用 Toast 父 CTS 取消但 owner 未 Dispose 曾停在屏上：独立真红后仅在 `active == display` 时 Hide，防旧任务关闭新提示。阶段 **8 过／1 可选跳过**，随后 `FinalGreen.xml` **9/9**。`ParentCancelCapture` 新八帧为真实 Camera 普通播放，并非途中取消录像；旧八帧保留。

Toast 原片实际为“问候语无修正的内容。”，没有拍到成功“已保存”；受控入口固定文字不冒充原作保存成功。实际已看原片时间序列与修后八帧，原音轨／BaloonMessage／采用 UiBlocked 并列可播放。PCM 同源不等于听感，本模型未实际听辨；人工试听、音量、叠声和最终 Player 真保存仍待。

## 关键文件及复验入口

以下是关键编辑入口，完整批量重命名路径另见 [FinalNameMap](../../.artifacts/naming-audit/FinalNameMap.json)；不能把精选列表当完整提交清单。生成资产同时核对生成器和实际 GUID，已有 meta 不重建。

- [UISkeletonPortrait.cs:62](D:/UnityProjects/AstralOath/Assets/Game/Bootstrap/UISkeletonPortrait.cs:62)：释放相机及 RT。
- [InspectionPanel.cs:81](D:/UnityProjects/AstralOath/Assets/Game/Common/HotUI/InspectionPanel.cs:81)：技能说明中心及关联卡。
- [HeroAvatar.cs:43](D:/UnityProjects/AstralOath/Assets/Game/Editor/ArenaUiBuilder.HeroAvatar.cs:43)、[NumberFonts.cs:38](D:/UnityProjects/AstralOath/Assets/Game/Editor/ArenaUiBuilder.NumberFonts.cs:38)：共享徽章及源艺术数字字体。
- [GrowthOverview.cs:21](D:/UnityProjects/AstralOath/Assets/Game/Editor/ArenaUiBuilder.GrowthOverview.cs:21)、[HeroBagLayout.cs:111](D:/UnityProjects/AstralOath/Assets/Game/Editor/ArenaUiBuilder.HeroBagLayout.cs:111)：独立近黑字缘、分类预制原位保存。
- [GameToastBinder.cs:8](D:/UnityProjects/AstralOath/Assets/Game/Common/GameToastBinder.cs:8)、[SourceAssetKey.cs:8](D:/UnityProjects/AstralOath/Assets/Game/Common/SourceAssetKey.cs:8)、[NodeLabel.cs:11](D:/UnityProjects/AstralOath/Assets/Game/Core/NodeLabel.cs:11)：提示生命周期与资源／节点身份。
- [CollectorPathsTests.cs:11](D:/UnityProjects/AstralOath/Assets/Game/Tests/EditMode/CollectorPathsTests.cs:11)、[PortraitTargetTests.cs](D:/UnityProjects/AstralOath/Assets/Game/Tests/PlayMode/PortraitTargetTests.cs)：真实路径及释放回归。

重新生成必须显式保留协调者结论：

```powershell
.tools/character-assets/Scripts/python.exe .artifacts/hero-ui-followup/report.py --decisions .artifacts/hero-ui-followup/review-decisions.json --copy-to Docs/Delivery/R60UiFollowup.html
node .artifacts/hero-ui-followup/CheckReports.mjs
```

仍待：真实 Prepare 工具修复／重跑；最终 Player 安装、退出重开与目标交互实拍；实际切换／分发身份；音效人工听验和法阵同相位连续对照。取得新证据后再更新，不将实机缺口写成泛称“后续优化”。

## 实施阶段历史记录

以下保留原实施阶段的回执及当时边界；出现“待构建”“待补”时，当前状态以上文实际身份与结果为准，历史失败不删除。

## 用户可见行为与依据

12 月 1 日用户截图明确要求：等级、宽卡战力/速度使用一颗文本控件和原图制作的艺术字；主页英雄入口默认装备项；成长/装备共用当前等级、上限与经验头部；刻印解释不切页签，内部点按不关闭；技能长按说明竖直中心对齐技能按钮；技能尺寸、间距与强化框按原版素材对齐；普通 Unity Play 经过资源检查和账号入口。另修复主页展开/关闭菜单后导航失效。

原片为用户 11 月 30 日录屏的 01:43、01:54、03:14 等状态，发布日期以文件名为线索，未确认实际录制日期；角色形态/账号不同、录像可见倍速与无法确认的信息按原报告注明。不把不同人物、数值或动态法阵相位称逐像素一致。菜单缺少原版同态，按用户明确行为和实际 R59 失败回归验收。

## 实现与版本边界

- 共享 `HeroLevelBadge`、`HeroRosterCard`、`NotificationBadge` 及各页面消费者改为整串 `GameText`；保留 Lv./Rank./MAX 静态原图。橙字 `HeroLevelDigits` 使用原 21×30 等级图，白字复用 26×34 源图字体；等级上限斜杠、强化加号和 TMP 主字体必需的下划线支持不形成逐位图片节点。
- 位图 atlas 保留源 RGBA、描边、透明留白和 advance，实例字距复现原版。材质差异调查、失败回执与严格像素实验见[实施计划](../Plans/HeroUiEntryFollowup.md)。所有动态数据仍由原服务端响应驱动，本轮不改数值规则、数据库迁移或奖励。
- Common 的字段、方法和预制合同属于 AOT，必须构建新母包；不能交付为兼容 R52/0.1.28 的业务热更。待构建目标 R60 / Windows 0.1.29，不提前称已分发。
- 编辑器设置只在普通交互 Play 期间临时生效，退出时恢复；批处理测试入口独立。Editor 使用本地 YooAsset 模拟资源，零下载不等于网络包安装验证。

## 证据与验收

- 菜单：`.artifacts/home-menu-followup/red.xml` 首轮复现；`green.xml` 1/1，通过真实 UGUI 点击三轮开关和窗口释放。对应[可打开报告](../../.artifacts/home-menu-followup/report.html)是 Editor prefab/Binder harness，不冒称在线 Player 导航。
- 字体/绑定：`.artifacts/hero-ui-followup/numeric-edit-revised.xml` 50/50；最新材质、遮罩与最终重拍结果待补充。`number-material-experiment.xml` 1 通过/1 失败，原材质失败、新标准 UI 材质临时实验严格通过，不能称这一批全绿。
- 页面：`ui-isolated.xml` 27 项 24 通过；捕获工具恢复布局后 `layout-after-capture.xml` 2/2，原失败不抹除。最终字体材质改变后须重拍关联页面。
- 原生 OOM：`interaction-final.log` 没有新 XML，不算测试通过；完整战场回归与对应 Player 验证待执行。

12 月 2 日集中复验：`numeric-edit-verified.xml` **55/55**、`ui-verified.xml` **29/29** 实际通过。最终材质为自有 `AstralOath/UI/SourceBitmapNumber`，唯一渲染 Pass 复用 `UI/Default/Default`；补 `_CullMode=0`、`_Padding=-1` 适配 TMP 回退子网格和完整原图 quad。两个字体、19 个生成资源已同步主工程，既有 GUID 不变。此前纯 UI/Default 的回退日志与失败回执仍保留，不将实验材质称为最终实现。

五份共享预制直接序列化节点从 640 减至 593，范围内的数字/强化符号 Image 从 59 减至 0；当前整串字段共 16 个 GameText 绑定。统计含隐藏源库、不展开嵌套，不能推断 FPS/GC。竞技场独立倒计时仍保留四个原 Image，与等级无关。精确层级、旧 key、新 key、fileID、GUID 和前后哈希见 `.artifacts/hero-ui-followup/numeric-hierarchy-summary.json`。生成编辑入口 `ArenaUiBuilder.GenerateNumericTextPresentation`，不能手工修改生成预制或字体字表。

逐状态原片、修前、候选及自身比对、文件准确位置、最终包身份和未完成项将在本页及 HTML 报告补齐。当前已知画面边界：测试账号只有三名初始英雄；成长底部白字在白衣立绘处对比偏弱；刻印说明文案与原片有差别；法阵动态相位尚未做同刻同步。不能把所有这些差异归为账号数值变化。
