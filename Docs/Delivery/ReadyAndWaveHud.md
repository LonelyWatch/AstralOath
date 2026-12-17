# 副本配队背景和左上角提示

2026-12-13，基线 `38974f7ff`，Unity 2022.3.62f3。修改客户端表现，未更改战斗计算、奖励、账号服务或发行内容。

[九组全帧对照、叠图、差分和四种尺寸](../../.artifacts/ReadyLightDec13/Review.html) · [用户提供的对比图](../../.artifacts/ReadyLightDec13/UserReady.png) · [实测 RGB](../../.artifacts/ReadyLightDec13/Rgb.txt)

## 参考与复现

用户提供的 2026-12-10 录像，公开发布日期未知。可见战斗倍速为 1 倍，未确认皮肤或觉醒条件。2348 × 1320 下查看 09:45.250 配队、11:55.300 进场、12:00.800 第一波、12:33.350 换波、12:36.850 警告和 13:29.900 维多丽卡出招。测试场景由执行官维德瑞出招，敌人、队伍、阶段、体力、任务和动画相位与录像不同。完整差分保留这些区域。

从难度页进入配队，切换队伍并返回。进入双波场景，检查入场、遇敌、释放技能、首领受击和换波跑动。对连续重进，分别在同一帧和下一帧重建绑定。页面走隔离测试服与 R79 已签内容，仅将 `dungeons/ready` 换成当前工程预制。战斗使用工程内真实场景及测试战斗数据。没有将这一组合当成已签名新包。

## 配队

原版 `base_ready.png` 与项目 `BaseReady.png` 的 SHA-256 相同，均为 `c0bb34dd7b28278959a63b07ee393efaa33c401bca312cca239cf6cc8e2d70d1`。浏览器对录像帧和 Unity 截图采用不同的显示曲线。原片右侧背景文件中读到 24/21/27，用户浏览器截图为 11/8/14。原布局没有开启全屏暗幕，左栏单独使用 `_black_s.png`，不透明度 76/255。旧版把这层与蓝色队伍底板一起关闭。

| 背景采样中心，按视口比例 | 用户截图参考 | 改前实拍 | 改后实拍 |
| --- | --- | --- | --- |
| 右侧空白 84% / 60% | 11/8/14 | 24/23/27 | 11/10/15 |
| 队伍栏 5% / 60% | 6/5/6 | 27/25/29 | 7/6/8 |
| 中下方 61% / 76% | 25/22/24 | 38/36/37 | 26/24/25 |

按宽度的 0.6% 取半径，读方形邻域的各通道中位数。显示目标采用用户截图。原始叠图和差分没有预先调色。原片和实拍的压缩、明暗合成和采样会留下少量差异。

- `Assets/Game/Common/Res/Materials/SourceOverlay.shader` 的局部变体与 `Common/Res/Materials/ReferenceBackdrop.mat` 在准备页中仅作用于不透明背景。此材质由原 `ReadyBackdrop.mat` 保留 GUID 移入 Common，与设置页共用。对还原出的编码值用 2.4 次幂输出线性光强。保留单次纹理采样，增加局部颜色运算，未加屏幕后处理或渲染目标。未测 GPU 耗时。
- `Assets/Game/Editor/DungeonUiAuthor.cs`、`DungeonUiAuthor.Ready.cs` 和 `Assets/Game/Modules/Dungeons/SourceManifest.json` 在生成 `Res/Prefab/DungeonReady.prefab` 时覆盖共用队伍栏的背景。使用 `Common/Res/Textures/Formation/Controls/TeamShade.png` 和现有图集，保留 `TeamFormation` 的 GUID `5f5122f56bb138049bac1595594d25c4`，没有改竞技场实例或角色材质。
- [实拍](../../.artifacts/ReadyLightDec13/GameViews/Ready.png)和[切回](../../.artifacts/ReadyLightDec13/GameViews/ReturnTeam.png)均为四人队伍。预制检查另有 1280 × 960、1920 × 1080、2348 × 1320、2560 × 1080 各 13 个状态。独立预制捕获最早一帧可能尚无模型，首显以实拍为准。

## 左上角

- 原来的副本提示复用了封闭金框，并在施法时隐藏波次。`Assets/Game/Modules/BattleScene/Scripts/BattleSkillBanner.cs` 换用 `game_eff_skill.csb` 对应的原渐隐底图，副本施放技能时保留波次和宝箱。非副本保留原分支。未挂到父 Canvas 的独立预制可正常初始化。
- 原图金色姓名可见区域纵坐标为 102–131，当前为 101–132，白色技能名两者均为 146–175。只比较字行位置。取 x 为 157–381，姓名在 y 为 93–138 内筛选 R>148、G>96、R>B+60，技能名在 y 为 139–182 内筛选三个通道均大于 175 的像素。字符宽度、技能图和镜头背景不同。
- `DungeonWaveHud.cs`、`DungeonWaveTransition.cs` 与 `BattleSimulationPreview.cs` 用同一段移动进度更新路线与场景，入场、换波展开，遇敌收起。重复绑定复用波次标签的显隐组件，退出恢复输入和透明度。原片途中宝箱已为 2，本项目当前到结算才发奖，途中保持 0。路线按当前波次绘制，遮罩合成使远端灰块和光锥仍略暗。没有逐帧复现小图收起时的插值。右上区域、标题及其他未改区域仍与参考有差异。
- `Tools/BattleScene/ImportDungeonWaves.py` 对照 `game_hud_minimap.csb` 和技能布局。新增 14 张原图在 `Res/DungeonWaves/Hud`，清单在 `Res/DungeonWaves/Source.json`。`DungeonWaveArt.cs` 与 `Assets/Game/Editor/DungeonWaveAuthor.cs` 将引用写入 `Configs/DungeonWaveArt.asset`。`ArenaUiBuilder.TowerFormation.cs` 给 `Common/Res/Fonts/DinmedNumbers.asset` 的同一张图集追加斜杠，原有字符顺序、子资源 ID 和字形区域保持。原图集只在新字形矩形内有 1574 个像素变化。

## 验证及未完成项

- [配队实拍测试](../../.artifacts/ReadyLightDec13/Game/PlayMode.xml) 1/1。[最终场景测试](../../.artifacts/ReadyLightDec13/RebindFinal/PlayMode.xml) 7/7。含 `DungeonWavePlayTests.cs` 的十波、单波、取消和同帧重新绑定。此前已分别复现[提示隐藏波次](../../.artifacts/ReadyLightDec13/HudRed/PlayMode.xml)、[缺少地图](../../.artifacts/ReadyLightDec13/RouteRed/PlayMode.xml)和[重建时引用已销毁组件](../../.artifacts/ReadyLightDec13/RebindCheck/PlayMode.xml)。
- `ImportDungeonWaves.py --check` 校验 53 份输出。新增 `DungeonPrefabTests.cs`、`SourceNumberFontTests.cs` 回归先失败后通过。
- 扩展 EditMode 检查没有全绿。[旧版](../../.artifacts/ReadyLightDec13/Baseline/EditMode.xml) 99 项中通过 90、失败 7、跳过 2。[本次](../../.artifacts/ReadyLightDec13/RebindEdit/EditMode.xml) 101 项中通过 93、失败 6、跳过 2。旧版失败的独立提示初始化已修复。两项冷建字库检查限定专用临时工程，当前隔离工程名不符而跳过。
- 余下旧失败涉及烧魂槽底图与尺寸各 1 项，队伍预制的卡片依赖、等级徽章、搜索与筛选嵌套来源各 1 项，以及同模板英雄替换被拒绝的预期 1 项。需分别核对原预制的引用层级、几何约定与编队规则。未放宽这些断言，也未在本轮改变对应业务。
- 本次未改音频或发声时机，未新增试听验收。没有制作 Windows 新包或切换现有服务，发行前仍需在包含新场景依赖的客户端检查。
