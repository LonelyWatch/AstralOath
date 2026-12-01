# R60 英雄交互、编辑器入口与单文本数字

当前为实施与验收记录，尚未完成签名打包和原生安装验证。R59 历史报告和已分发内容不覆盖；新报告将区分 Editor、Player 与实际分发版本。

## 用户可见行为与依据

12 月 1 日用户截图明确要求：等级、宽卡战力/速度使用一颗文本控件和原图制作的艺术字；主页英雄入口默认装备项；成长/装备共用当前等级、上限与经验头部；刻印解释不切页签，内部点按不关闭；技能长按说明竖直中心对齐技能按钮；技能尺寸、间距与强化框按原版素材对齐；普通 Unity Play 经过资源检查和账号入口。另修复主页展开/关闭菜单后导航失效。

原片为用户 11 月 30 日录屏的 01:43、01:54、03:14 等状态，发布日期以文件名为线索，未确认实际录制日期；角色形态/账号不同、录像可见倍速与无法确认的信息按原报告注明。不把不同人物、数值或动态法阵相位称逐像素一致。菜单缺少原版同态，按用户明确行为和实际 R59 失败回归验收。

## 实现与版本边界

- 共享 `HeroLevelBadge`、`HeroRosterCard`、`NotificationBadge` 及各页面消费者改为整串 `GameText`；保留 Lv./Rank./MAX 静态原图。橙字 `HeroLevelDigits` 使用原 21×30 等级图，白字复用 26×34 源图字体；等级上限斜杠、强化加号和 TMP 主字体必需的下划线支持不形成逐位图片节点。
- 位图 atlas 保留源 RGBA、描边、透明留白和 advance，实例字距复现原版。材质差异调查、失败回执与严格像素实验见[实施计划](../plans/2026-12-01-hero-ui-entry-followup.md)。所有动态数据仍由原服务端响应驱动，本轮不改数值规则、数据库迁移或奖励。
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
