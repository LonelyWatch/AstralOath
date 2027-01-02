# BattleScene

## 沙漠循环

沙漠暴风按服务端的护盾移除、伤害和速攻值事件播放，界面不推算伤害。配有 `barrier_conversion` 的技能在移盾同帧播放独立扣血，不沿用攻击动画的多段连击，也不播放额外的驱散。普通攻击和伤害后的追加伤害继续使用各自的时点。若一名英雄只有一个公开的零冷却被动和一个单独计时的隐藏被动，技能栏、长按说明及行动条详情取同一个计时来源。存在多个独立计时器时不合并。英雄本身的施法和减伤条件不随界面遮罩改变。

[四人转盾测试](../../Tests/PlayMode/BattleActionFeedbackVisualTests.cs)验证技能名称和动作期间的血量、护盾变化。[计时测试](../../Tests/PlayMode/BattlePassiveSkillHudTests.cs)验证 2、1、0 回合的遮罩。

## 神器强化石副本背景

`DungeonWaveArt.ResolveStage` 优先匹配当前关卡的直接配置。仅在没有专用背景时，神器强化石的八个关卡复用 `accessory` 对应难度的遗迹场景。该选择仅作用于 `BattleHudPreview` 的取景，进入、回放和结算的关卡编号保留 `artifact_stone_` 前缀。

## 行动交接与反馈

`BattleSkillPresentation` 负责攻击动作、待机回接和镜头恢复，`BattleCinematicStage` 按当前舞台及敌我方向计算取景。区分双方同框、施法者主动出画与目标特写。仅在指定特写内收起施法者连同影子，随布局重置恢复，不改命中目标或服务端事件。跟改镜头时用 `BattleCameraRulesTests` 和 `BattleStageContactTests` 分别复查两个朝向、宽屏和末击到待机的交接点。

副本与竞技场的常态视野在各自原有基准上乘以 0.95。阵型脚点按同一倍率定位，按站位限制靠边角色的待机宽度。副本我方阵型为行动序列预留横向空间。窄屏扩展上下视野，竞技场宽屏扩展左右视野。宽屏副本沿用原有推近曲线，限定宽高比补偿最低为 0.84，并同步抬升整组站位，保证下排脚点与技能栏的间距。入场及技能摄像机保留各自的相对缩放，独立技能预览沿用设计镜头。

指定双方同框的攻击镜头根据施法者和最远目标的横向跨度，在窄屏上限制推近幅度。成对的矩形背景沿拼缝同步放大，保留云层网格的透明区。`SkillAdaptiveCameraNodesMirrorAcrossTheCatalog` 在 4∶3、16∶9、5∶2 三种比例下以左右单目标检查所有演出图的 CAM 和 ZOOM 指令。该测试验证镜头数值和对称性，多人战场的实际可见区域由单独的构图测试覆盖。

`BattleOnlineSession` 按结算记录播放，反击和追击等候动作交接。额外回合特效在最后命中后跟随角色，完成后再交还操作权。当前行动者资源显示读取对应快照。被动触发的浮字只显示技能名，神器保留图标，可叠层效果附当前层数。竞技场退出确认使用 Common 的 `ConfirmationLayout`，取消后仍停在退出菜单。

## 复活与技能展示

规则 45 起，角色复活时行动条头像先恢复到阵亡前的进度，随后按 `ReadinessChanged` 的绝对读数播放推条。普通行动和跳过行动仍按原流程重置。旧规则的录像与续局保留原显示方式。

技能辅助说明按觉醒条件过滤额外回合。夏绿蒂双刀在有强化且非夹攻的分支使用既有群攻演出，目标数量由战斗逻辑决定。详见[本轮验收记录](../../../../Docs/Delivery/HeroText.md)。

## 阵亡与状态反馈

神圣牺牲等致死时触发的神器在 `UnitDefeated` 之后仍会收到 `ArtifactTriggered`。实战和回放按该事件显示神器图标和名称，沿用阵亡位置独立投影，血条淡出时提示继续显示。`UnitRevived` 只追加「复活」，待血条淡入完成后将仍在显示的阵亡提示接回角色，不重放神器或重置提示时长。仅收到复活事件时不推断神器。对应[表现测试](../../Tests/PlayMode/BattleActionFeedbackVisualTests.cs)和[触发顺序测试](../../../../Server/Tests/ArtifactDefenseTests.cs)。

普通挑衅和转移挑衅按已显示的状态实例共用一枚循环怒符。标记跟随目标的 `top` 骨骼，最后一个实例解除、阵亡或重置快照时同步清除。通过 `BattleRosterPolicy` 将 `taunt_angry.cfx` 及其骨骼依赖收进共享资源。详见[挑衅和追加受击对照](../../../../Docs/Delivery/CombatCue.md)。

普通挑衅和转移挑衅依赖施加者，解除图标与该单位的致死伤害同步。`RevivalBlocked` 显示「无法复活」，`UnitExtinct` 显示「灭亡」与「无法复活」。阵亡提示临时脱离血条，复活、回放跳转或提示结束时恢复原层级。禁疗和禁强化拦截静默，减益首次施加正常提示。旧版增益拒绝沿用按状态种类区分的逻辑。

## 被动提示与额外回合

- 角色发动被动行动时，头顶显示来源技能的图标与名称。若行动以 `ExtraAttack` 执行隐藏技能，按本英雄被动效果的触发槽反查来源。每次行动只提示一次，画面顶部仍显示实际派生技能。常驻属性、普通追击和单独的状态变化不据此推断被动。
- 收到 `ExtraTurnGranted` 先记下受益人，允许本次行动及派生事件播完。在下一条 `TurnStarted` 匹配存活的受益人后，等当前动作收尾，再播放金环和文字。原生特效结束后才消费该条回合事件，自动操作和手动输入共用此边界。暂停时金环时钟也暂停。换波、重置、战斗结束和下一回合不匹配均清除待播提示。
- [实战时点与验证边界](../../../../Docs/Delivery/BattleActionFeedback.md#被动技能与回合交接)

## 额外伤害播放

独立追加造成生命或护盾损失时，每个受伤目标在该笔数字出现时播放受击动作与受击语音。与主技能分开计算表现，不重复武器命中音、不追加连击。被技能脚本控制的姿势沿用主击的优先级。

按服务端 `IsAdditionalDamage` 区分独立追加与普通命中。主击末次命中后，常速 0.90 秒、二倍速 0.45 秒播出第一批追加。上一笔数字从常速 0.795 秒开始淡出，追加跳出时保留约 25% 不透明度。有追加的群攻会让同批主击数字一起淡出，即使仅部分目标触发追加。普通攻击无追加时保留原先的显示时长。多目标同批刷新，同一目标的多笔追加依次使用相同间隔。技能时钟暂停时，血条与数字同时暂停。没有主击时首个独立伤害直接使用技能落点。旧回执不推断追加类型。

[公会战实录](https://www.youtube.com/watch?v=BQRW6ve_d3k&t=1061s)中，Hwayoung、魔法钉与火箭拳套从末击到追加相隔 26、27、29 帧（29.97 fps），取中位值作为本项目常速基准。[技能演示](https://www.youtube.com/watch?v=8PPBeDcevjg&t=2285s)的样本较短，约 0.57～0.60 秒。录像未统一标注游戏倍速，参数仅供客户端表现使用。

护盾吸收和生命变化随对应的独立跳字刷新，不增加连击或重复命中特效。验证用例见 `BattleActionFeedbackVisualTests` 的 `AdditionalDamageFollowsTheFinalHitWithoutJoiningTheCombo` 与 `AdditionalDamageKeepsDistinctWavesAtDoubleSpeed`。

战斗浮字和治疗粒子读取完整的 `CalculatedHealing`，血条只增加 `Amount`。旧回放缺字段时显示实际恢复量。无法强化、无法恢复在施加减益时显示名称，后续拦截增益和治疗时静默。免疫与抵抗保留独立提示，冷却缩减统一显示“减少X回合”。相关用例见 `BattleActionFeedbackVisualTests`。

双击完全重置技能时优先选择能清除最多冷却回合的队友。自动指令遭拒且快照中的指令与事件序号均未变化时停止自动并交还手动。等待演出同步的暂时拒绝不触发此保护。

## 复活演出

角色进入阵亡动作时收起头顶全部增益、减益和持续特效，复活前再次清空，之后才显示角色与血条。多人同时起身时，只延后播放复活新赋予的保护等效果。旧录像若在复活后连续记录同源同目标的状态移除，客户端直接消费这段清理事件，不再播放驱散。回退经过复活时，从空状态列表开始重建该角色的新状态。

主动复活和苏醒等被动复活均按权威 `UnitRevived` 事件播放。当前技能、追击收势、命中反馈和目标阵亡淡出完成后，按事件顺序恢复生命值和行动条。单体技能可先取得亡者的骨骼位置，此时仍隐藏角色。

参考[神圣牺牲实战 01:57–02:00](https://www.youtube.com/watch?v=8vM_8L3_mYM&t=117s)和[复活实战 00:19–00:21](https://www.youtube.com/watch?v=PgkG2kSM4j8&t=19s)。脚下短暂亮起白金色光斑，竖光向上展开。第一段录像约 01:58.2 的白光会向两侧扩开，随后收回为较窄的光柱。血条先显现，人物在收光时接近站立。神器额外提供的护盾仍按后续状态事件显示。两段参考均为神圣牺牲触发，不能单独证明苏醒的演出或音效来源。

获得苏醒时保留 `stse_revive` 头顶羽翼。实际复活独立缓存一份播放数据，复用工程现有图集中的 `flash`、`revive_slide` 和十四条细光变形轨。将脚底余光、竖光白芯和外沿绑定到站位阴影，光柱在人物背后消退。跳过开头仅有羽翼的十帧，时长约 1.2 秒。起身动作从 11% 开始，血条在 16% 至 33% 显示，人物在 34% 至 60% 渐显，阴影随暖光在 44% 至 74% 消退时逐渐恢复。白芯和外沿在起光后约 0.36 秒扩到最宽，低位光斑与脚底扁光托住竖光下端，避免细光放大后底部收尖。约 0.55 秒时白芯已收窄，肩背两侧的金光逐渐上移，约 0.89 秒淡尽。人物显形时保留暖色反光，随光柱收起逐渐恢复原色和阴影。播放中断后还原原有着色。光效绘制在整队角色下方，避免前排复活时盖住后排。以上为本项目的播放参数。

同一批次的目标同时恢复头像并起光，公共音效 `event:/effect/stse_revive` 只触发一次。战斗等待最长的起身或光效播放完毕。夹在目标之间的保护、拉条等后续事件保留原顺序，复活动画结束后再播放。分批以权威事件为准，不跨动作、伤害和回合。血条显现前清空上一条生命的状态投影及掉血残影。`BattleUnitPresentationIntegrationTests.RecordRevivalSequences` 在显式设置 `ASTRAL_REVIVAL_RECORD_DIR` 后以 30 帧每秒分别导出技能复活与苏醒的实战帧。固定场景的单人苏醒录制会检查白芯在人物中段、脚面及脚底的宽度，确认收光后仍有短暂金边且最终消退。另见[复活中断与重播](../../Tests/EditMode/BattleDeathPresentationTests.cs)。

模型 `rise` 起身与金光共用战斗演出时钟，支持暂停和副本加速。二者都完成后才推进下一事件，自动与手动出手、回放步进和结算遵循相同约束。退出时立即释放演出。恢复已结算的快照时不补播旧事件。见[原生光层隔离测试](../../Tests/EditMode/BattleNativeFeedbackTests.cs)和[群体复活及自体复活测试](../../Tests/PlayMode/BattleUnitPresentationIntegrationTests.cs)。

## 战斗操作和结算交接

- 普通竞技场右上角的自动按钮复用副本的旋转箭头及四人技能开关。每场默认手动，关闭某位英雄的技能开关后自动使用普攻。仅本方回合且会话允许提交时发出原战斗指令。等待出手或退出请求回执、对局已结束时不追加指令，真人模拟战、观战及回放不显示该按钮。
- 联机入场时，独立绘制的魂力光球与对手计量条随操作栏一起显示。进场完成才从开局快照恢复初始魂力，包括神器提供的部分。

- 副本右上角提供帮助、倍速、自动、聊天和退出菜单，普通竞技场提供自动、聊天和退出菜单。进场跑动、技能演出、换波及末击期间，顶栏可独立操作。倍速复用演出时钟，自动按钮的箭头绕固定字母旋转，角色技能开关随面板滑入。
- 战斗入口通过 `BattleHudActions` 注入当前账号频道与返回操作。打开聊天、帮助、退出菜单或退出确认时，窗口接管手动输入，战斗演出、自动出手和收包继续。结算时收起失效窗口，战斗回放仍可独立暂停。
- 状态飘字依据实际文字网格的左边缘为图标留出间隙。改变字长、换字体和复用节点后重新测量。
- CLEAR 开场保留，循环等待最多 0.35 秒。剩余阵亡烟尘在该时段内播完，尚无回执时继续显示徽记。

## 战斗小人的手持物和回合特效

联机布阵按待机模型的左右边界保留画面边距。若初始包围盒会压低显示倍率，`BattlePreviewViewport.ApplyOnlineActorScale` 在入场时复核一次有面积的三角形。末日萝菲收起的斧柄部件 `w_axe_bar_02` 顶点重叠，在后排不再挤占留边。实际伸出的武器仍参与判断，原有站位透视、脚点和阴影保持不变。可运行[同站位萝菲对照测试](../../Tests/PlayMode/ArenaBattlePlaybackTests.cs)核对四个站位及真实越界保护。

编队的 `BattlePreviewActor.IdleAttachments` 使用现有身体和离屏舞台，身体更新后读取骨骼位置并推进挂件。只加载模型待机时间轴及其特效依赖。战斗场景仍由原有技能舞台处理技能和回合特效。

英雄身体随阵容载入，部分手持物、光环、粒子由同名的 `model/*.timeline` 额外挂载。用当前身体的资源地址解析时间轴，换形时同步切换。预设模型没有地址时仍按骨骼引用匹配。技能动作的时间轴只由舞台调度，普通待机、回合准备和回合待机由角色调度。准备时的命名挂件会延续到回合待机，按技能指令移除或在回到普通待机时清理。角色被镜头隐藏时挂件也应隐藏。

幻影的泰妮布里雅三技能起手以手部 `eff_pos` 为锚点。切入云层时前后景一起从施法者移到受击者的坐标系，按 `bone201` 与 `eb` 的横向间距和施法方向校正。位移只作用于表现节点。左右施放、云层覆盖、挂件去重和隐藏恢复由 [BattleStageContactTests](../../Tests/EditMode/BattleStageContactTests.cs) 覆盖。

## 副本增援的身体和头顶条

普通怪的显示尺寸由站位根和模型倍率共同决定。开场、换波、增援及重建阵容时，`BattleHudPreview.DungeonDisplayScale` 在当前表现阵容内比较同阵营、同骨骼和同皮肤的普通怪，以其中最大的原始显示尺寸为准。只补偿骨骼的显示倍率，保留脚点、阴影、技能动作以及不同模型与首领各自的配置。阵容跟随已播放的事件，不能从后续波次的最终快照选参照物。

战斗相机拉近时创建的头顶条以 `BattlePreviewViewport.BaselineSize` 为投影基准，后续仍随实时镜头和骨骼动作变化。可运行 PlayMode 用例 `DungeonWavePlayTests.IceGuardSummonKeepsTheOpeningSkeletonAndMarkerSize`，复查饰品副本「亡者之光」召唤士兵后的模型和血条比例。设置 `ASTRAL_DUNGEON_WAVE_CAPTURE` 可保存完整战斗画面。

## 竞技场结算返回

战斗中的暂停按钮由 `BattleHudBinder.PauseBattle` 处理。胜负确定后，结算面板的确认按钮直接调用 `LeaveOnlineBattle`，由 `BattleOnlineLaunch.ExitAsync` 通知原入口并卸载场景。返回期间忽略重复点击，确认结算不会提交投降请求。

## 战报配表兼容

回放先核对签名包的规则编号。开场若配表摘要不同，再按服务端冻结的共享 DTO 对比，允许消息文本与三种技能图标路径变化。缺失冻结表、技能身份不同、技能消耗或其他规则变化均拒绝。实战和观战始终要求完整配表摘要匹配。回归用例为 `PublishedReplayAllowsTextAndIconChangesOnly`。

## 施法、落地和回位

冒险家拉斯三技能的岩台跟随施法者，白幕回场时直接切换待机。风云苏林三技能在已有黑幕内恢复编队坐标，不延长遮罩。萝菲三技能从投斧动作事件推算飞出时点并按与目标的距离适配轨迹。魔勒一技能把剑光绑定施法者，受击斩痕绑定敌人，二技能前后层随本人镜像。安洁莉卡一技能在后跳落地后混合待机。雅卡泰斯一技能的朝向切换会扭曲法杖，因此保留落地动作，按头部锚点短暂平移模型，结束或中断后复位。

## 换波与行动顺序

换波或增援紧接行动时，`BattleSimulationPreview` 在交接时用该事件里的单位快照初始化新增视图，保留其他单位正播放的伤害、护盾和状态。整批命令结束后再用最终快照对齐。首领首次显示、切换实例或形态时，`DungeonBossHud` 立即绑定真实充能贴图并隐藏不需要充能的槽位。已绑定的进度在演出中保持，结算显示更新时再同步冷却。

展开行动顺序后，血量分数与速攻值共用常规字形，血量使用通用轻投影。底部行动者面板和伤害飘字保留各自的数字样式。

## 演出资源与诊断

全体弱化技能按当前表现波次的存活敌方选取受术者，抵抗、免疫和概率未触发仍播放施术表现。芙兰三技能的 `flan_skill_03_target.cfx` 逐人播放，施法图层与结束全景各一份。回归见 `DungeonRosterTests.AreaDebuffVisualsIncludeResistedEnemiesButExcludeDefeatedAndFutureUnits`。

艾莲西雅三技能的天空与拼接云层、魔勒三技能的两段龙形背景、塔玛林尔偶像二技能的首段底图共用 `CoverBackdrop`。播放器在骨骼姿态与网格变形求值后，按指定可见槽位等比扩展并限制露边方向的偏移。相机、人物、闪光与粒子不参与此修正。检查时需同时看宽屏、正反朝向以及天空上方的云层边界。

双目标技能以当前行动中直接命中的单位为准，不按场上人数补目标，也不纳入分摊和溅射。泰妮布里雅、幻影的泰妮布里雅以及两名维德瑞的一技能共用两组目标特效。实际命中多人时，`tenebria_skill_01_target.cfx` 与 `wildred_sk1eff_target.cfx` 的位置 12 节点逐人播放。施法者特效、镜头、阵型中心全景仍为一份。单体攻击只播一次，幻影的泰妮布里雅是否追加目标由战斗规则按三技能冷却判定。回归见 `BattleCfxAnimationSelectionTests.TargetEffectsMatchDirectRecipientsAndCasterEffectsStaySingle`。

`BattleSkillPresentation` 先匹配骨骼中的真实动作。已有独立命中节点的指定资源将缺失的 `Fire` 视作命中标记，继续当前动画。绑定粒子前仅对已核实的两组骨骼与粒子补全根路径，播放与寿命计算使用同一规则。兰蒂终击取敌阵中心，苏琳和巴尔的收尾粒子按屏幕定位。`c_iterre_skill_01` 的 13 号弹道沿用目标包围盒和原纵向偏移，落点推断保留在演出诊断中。

`BattleCinematicStage` 按技能、节点、颜色和深度识别前景遮幕。未知层叠、动作或挂点仍输出诊断。修改规则后运行 `BattleCfxAnimationSelectionTests`、`BattleStageContactTests` 和 `SourceGlobalPlaneStageTests`。

## 速攻值与神器提示

普通回合按服务端保留的实际速攻值排序。多人同时满条时，超出最多的先行动，下一人已满条就不再推进时钟。详情和头像位置只显示到 100%，详情的先后顺序仍使用实际值。明确授予的额外回合保持优先。

神器提示取自服务端的 `ArtifactTriggered`。同一行动中深渊王冠晕眩多个目标，持有者只显示一次神器名，追加攻击与反击独立判断。常驻属性不生成触发事件。副本、竞技场塔和战报回放在首帧前提供同一图鉴的名称与战斗图标，按触发事件的神器标识逐行匹配。缺少图鉴的独立场景、模拟战或观战入口首次收到事件时从场景引用的 `ArtifactCatalog.json` 读取名称。独立补绑该引用可在隔离工程执行 `AstralOath.Client.BattleScene.Editor.BattleSceneBuilder.InstallArtifactCues`。

## 配队期间的战斗预热

竞技场和副本的编队页展示后才以后台优先级预热战斗场景。开始战斗时接管已有预热，取消、失败或加载完成都归还此前的加载优先级。快速重进时，发出挑战请求前先等待上一场景释放。开发包的 ASTRAL_DUNGEON_FORMATION 分项记录准备、绑定、等待角色首帧和揭幕时间，方便区分配队和后续战斗场景加载。

## 受治疗反馈

治疗数字与 heal_hp_01 以角色 target 挂点为中心，无该挂点时退回模型包围盒中心。BattleTurnHudFeedback 为治疗独立控制字号、渐变和跳动幅度，数字节点再次用于伤害时重新读取对应参数。BattleHudParticles 只为当前治疗实例调整十字、光点与局部柔光，护盾和解除效果仍独立触发。PlayMode 的 PartyHealingRisesLocallyAndCentersEachAmountOnItsRecipient 可用 ASTRAL_ACTION_FEEDBACK_CAPTURE_DIR 保存四人治疗三个时刻的画面。

副本换波时，上一波的治疗数字、伤害数字、连击和技能条在行进期间按战斗倍速继续淡出，暂停时同步停止。换波动画继续使用原时长，下一波的战斗事件仍需等入场完成后播放。回归用例 `DungeonWavePlayTests.QueuedLastKillsKeepTheirOldTargetsThenRunWarningAndDisplayTheActualNextBoss` 在换波时模拟一笔 +842 的治疗提示，并检查首领警告画面。

## 入门关战场绑定

每类入门关沿用对应的战场。更新 `Config/Dungeons/Presentation.json` 及两个导入清单后，执行 `AstralOath.Editor.DungeonWaveAuthor.InstallStageBindings` 可单独更新 `DungeonWaveArt`、`BackdropStages` 和 `DamedStageArt` 中的关卡 ID，保留原战场材质、图层与预制。六个静态环境共 48 个绑定，装备的动态暗祭坛有 8 个绑定。

## 配队期间的战斗预热

场景就绪后，首次选择立即预热。后续选择稳定 180 毫秒后才请求该队的战斗资源。页面关闭、已切到下一队或正式战斗接管后，旧选择的延迟任务不再取包。延迟只用于后台预热，玩家切队与点击开战不需要等待这个计时器。

已加载的英雄包分帧进入解析队列，按共用的大文档预算复制骨骼数据，后台解码完整 UTF-8 文本。进入战斗时按正式阵容复用符合资源标识的任务，停止主动让帧。图集仍由场景租约持有，正式战斗保留全部技能动作。

## 强击伤害数字与战斗录像

战斗 HUD 按伤害事件的 `BattleHitKind` 绘制数字。强击沿用普通命中的数字图集、白灰渐变和弹跳曲线，字号为普通命中的 1.25 倍，仍小于暴击。这个比例只调整显示，与伤害倍率分开。多段攻击累计数字保留当次最高命中类型，下一次动作复用数字时重置。

`BattleReplayData.ParseWorkspace` 兼容规则版本 36 至 39 的同格式录像，直接采用已记录的命中类型，不按当前版本的概率重新判定。

## 追加演出、状态反馈和副本结束

副本按服务端事件顺序播放到最后一个追加动作结束。追加攻击交接前先完成前一位施法者的回位和待机混合，夹攻沿用原有交接点。终局等待末次伤害与连击数字消退，副本还等身体淡出完毕才显示 CLEAR。沉默在联网技能预览阶段就会禁用非普攻槽，长按仍可读说明。

共享规则按配置顺序处理伤害和状态。客户端把一次伤害拆成多段，伤害后获得的增益、弱化及对应的抵抗或免疫在本次攻击末段扣血后显示一次，状态图标、文字与获得特效同步。受击方被动和神器附加的状态也适用。主攻、追加、反击和夹攻各自计算末击。提前获准的施放前增益随起手出现，伤害前的其他事件保留原顺序。护盾按实际消耗段破裂。闪避、无敌和神器触发名称仍随首次命中提示，速攻值、冷却等非状态效果仍按自身阶段及目标阵营显示。没有伤害的技能不会借用上一招的末击。

`MultiHitStatusesWaitForEachActionsFinalImpact` 注入权威事件，检查主攻与追加攻击的各自末击、标靶、破防与己方加攻。`StatusIconsFollowTheBarAndBarrierUsesAcceptedHitEvents` 依次检查首段仅扣盾、第二段破盾和末段挂防御提升。`DodgeUsesTheTargetEffectWordsOnceAcrossMultipleImpactFrames` 检查闪避和抵抗只提示一次。`VioletSlashShowsTwoCumulativeHitsBeforeTheThreeFinishingHits` 使用真实技能，检查起手攻击力提升与第五击速攻值提升。`ReadinessOnHitAndAfterAttackMatchTheirOwnRecipients` 检查同一技能的首击降敌方速攻与末击升己方速攻。

提示在角色身体中部起排并向上叠加，独立首领血条不改变身体锚点。增益动画使用共享注册表。净化复用驱散粒子并改色。状态的叠加亮光单独解析并缓存，收小放射线，保留剑、盾和羽翼的轮廓。治疗、驱散和净化分别控制发光及粒子强度，常规技能镜头与伤害数字不套用这组参数。自身移除剩余一回合的弱化状态与自然到期目前共享同一种事件，表现层优先避免误报。

艾蕾娜 S3 的技能图中，节点 6、9、14 未指定角色锚点，节点 13 显式跟随每个受击目标。使用本地 V16（艾蕾娜基础形态，31:13.97 至 31:20.81，原始发布日期和播放倍率未核实）的主星位置和星空骨骼 pivot 高度 932.26 校准全屏坐标。左右朝向都验证星心投影在宽度的 50%、距顶部约 22% 处。S2 的第 9 个节点按 2166 毫秒时切至我方中心的镜头及 2200 毫秒开始的粒子定位，没有找到同机位 S2 对照片段，位置为推定。

塔玛林尔的普通及偶像 S2 将前后景网格、舞台和角色整体取景。偶像近景根据裁切后的画幅换算镜头上移量。S3 变身插画使用相同的取景方式，在立绘动画结束时借白闪回场，让星屑独立消散。两种形态的 S2 和变身 S3 都按屏幕坐标显示回场星屑。参照为本地 V16 的 34 分 32 至 35 秒及 V31 的 7 分 54 秒，普通 S2 的范围按本地背景网格校验。

黑暗的科尔布思 S3 只牵引主目标的显示模型。牵引轨迹的入场原点取 1280，配合横移 −897，对准 4.10 秒时地面闪光的 383.17。击飞沿用相同的模型缩放，命中效果在受击者当时的模型位置生成。参照为本地 V31 的 7 分 25 至 33 秒。角色的编队位置和战斗判定保持不变。

骷髅跳跃使用 dust 作为缺失的落地标记。空结束标记使用片段时长。已核对的 Fire 标记随原片段继续，不重启骨骼轨道。残影的菲奥雷托和赛琳的收尾白幕仅对已知节点保留同深度效果的原始排序，未识别的排序冲突继续报告。

## 场景音频交接

大厅等待开场快照和阵容加载时继续保有相机和音频监听器。战斗根对象激活的同一帧才暂停两者。离场或提前隐藏时先关闭战斗监听器、恢复本次暂停的大厅监听器，再异步卸载战斗场景。菜单和输入仍按原流程恢复。PlayMode 的 `DungeonEntryTests` 覆盖等待、激活、正常离场和重复隐藏。

## 行动条和技能演出诊断

联网批次中的每个主行动和跳过回合在实际演出时更新行动头像。离场头像从轨道起点重新推进，反击、夹攻和额外攻击保留本回合的占位。额外攻击保留技能表现，跳过额外攻击提示。固定施放资源在开始播放前更新一次，条件效果按事件播放。技能图标以每 10 点一枚火苗显示灵魂燃烧消耗，冷却和长按期间保留。

普通死亡先保留约 0.11 秒受击，再用 0.14 秒过渡到一次 `groggy`，不附带眩晕状态或星环。技能已指定的击倒动作继续播放。身体按 0.32 秒暗化、0.12 秒停留、0.44 秒淡出播放。后续行动等到身体消失。副本等身体淡出后接入结算，其他终局可在 0.60 秒后接入，剩余粒子继续播放。这个时序只管显示，胜负及掉落由服务端确定。

行动条普通推进用同一段 0.18 秒曲线，离开行动位的头像从轨道上端淡入。详情只显示 0% 到 100%，服务器排序和技能增减值继续使用未截断的万分比。仆人克洛艾三技能在原闪光内淡出偏移的锤击姿势，切到待机后恢复角色与影子。

只有已处理、无后续连接且图内存在独立 HIT 的 `hit` 空监听才跳过事件解析。丢失带后续动作的事件仍会警告。LAYOUT、MOVE 和暂未还原的 COLOR_BLEND 备注保留在 `EditorDiagnostics`。调试实际资源缺失、未知特效位置和外部图层回退时仍查看 Console。预览音频允许在海报阶段预热，角色获得语音使用对应的 `/evt/get` 事件。

C2039 的月亮背景使用屏幕层排序，C1038 的目标特效由独立命中节点驱动，重复的 `Fire` 标记不会重新开始同一段动画。C1104 的 44 号收尾、C1038 的 86 号特效及白幕相对层级缺少明确位置或合成依据，保留定位和层级回退警告。

C1103 二技能的背景沿用其三技能的屏幕层。C1112 三技能的 26 号前景按三组发射器的范围推定为屏幕层，19 号主体继续锚定敌方阵型。两张图中指定的白幕节点（分别为 32、12）仅在 `globalZ=1`、`localZ=-1` 且外部特效也在深度 1 时保留同层特效原有顺序，其他未识别的同层关系仍告警。

`NODE_ANI` 使用重建的屏幕中心支点时记录到 `EditorDiagnostics`。若模型只有普通受击动作，`attacked_damage` 改用模型自身的 `attacked`，依实际片段时长释放并记录诊断。无可用动作、缺相机、缺骨骼等仍告警。编辑器回归用例见 `BattleStageContactTests` 的 `CoveredStageCuesKeepTheConsoleClear`、`VioletImpactUsesTheAvailableReaction`。

### 直击对象和伤害分摊

同一攻击同时产生直击和间接伤害时，先按命中类型选出直击事件，再按目标去重，供镜头、走位和受击特效使用。未命中、无敌抵消和护盾吸收仍可能有直击判定。群攻中先承担分摊、后被直接击中的成员按直击顺序入镜。只有间接伤害的技能沿用原本的目标规则。伤害、血条、飘字和退场继续读取完整事件队列。

BattleDualAttackTimingTests 用瑟琳 S3 验证一名目标入镜、两名角色按各自份额扣血和分摊者恢复可见性，用海边的维尔萝娜 S3 检查群攻目标顺序与去重。

### 回合准备与致死伤害检查

瑟琳的准备动作仅在无事件的开场静止段调整身体时间，特效按原时钟播放，在后续关键帧之前恢复同步。BattleStageContactTests 检查移动帧和原时间轴。BattleUnitPresentationIntegrationTests 用多段致死回执验证飘字网格及生命条，BattleResultTests 分别记录徽章和整个面板的首帧 CPU 开销。

## 2026-12-20 战斗反馈与回放

回放步进使用独立的操作游标。普通竞技场第 0 步停在任何人机先手之前，后续操作都能逐步前进、回退并保持暂停。旧录像可能把开场和几次人机出手合并在一帧。此时按录制的主指令划分事件区间，反击、夹攻、追加和被动仍属于原指令，恢复播放时不重复前一段命中或等待。旧帧的中间画面只还原事件中记录的数值，自然跑条等没有逐步记录的内容沿用最近快照和显式变化。新录像每步直接读取权威快照。详见[回放格式](../../../../Server/Host/BattleRecords/README.md)与[步进测试](../../Tests/EditMode/ReplayTapeTests.cs)。

伤害数字使用服务器减伤、护盾结算后的数值，溢出伤害不再按残余生命截断。血条最低为零，吸血等依赖实际失血的效果仍按实际扣血算。无敌在第一次命中提示。海边的维尔萝娜 S3 在出手时显示获得的专注力，满专注须等我方受伤才触发 S2。资源文案沿用技能数据和本地化键。

瑟琳 S3 修正追击坐标。死亡表现依次播放受击、暗化和淡出，战斗内预热结算素材。回放暂停复用战斗暂停布局，点击非控件区域切换控制条，连续两回合无操作后隐藏。

## 2026-12-19 竞技场开场的同名技能图标

`BattleSimulationPreview` 按索引顺序保留同名精灵的第一项。第 8 关复现中，怪物资源和英雄资源分别持有同名的 `sk_m0003_i`，像素一致而资源标识不同。客户端原先把重复名称当成构造错误，服务端已受理的挑战在开场中断。保留两份原资源，继续复用原挑战请求号。回归见 `PreviewSkillTests`。

## 实战退出菜单

`DungeonPause.prefab` 由 `DungeonPauseAuthor.Generate` 生成。独立遮罩只作用于菜单下方。校对亮度时使用菜单开关前后仍在相同位置的场景区域，避免使用临时隐藏的 HUD。

竞技场闯关复用 `DungeonPause.prefab` 的退出和继续按钮，隐藏重新挑战和设置。点击「退出对局」会先说明判负、中断连胜和旗帜消耗，取消确认返回菜单。确认后通过当前会话提交 `POST /api/arena/tower/battles/{id}/surrender`，收到服务端确认才返回竞技场。请求失败时可在原弹板重试。若最后一条出招已先结算，禁止再发起退出，继续播放原局结果。模拟战、观战和录像不挂载闯关投降操作。

PlayMode 的 `BattleMapTests.TowerMenuKeepsPlayingAndConfirmsSurrender` 使用实战场景、真实频道预制和模拟 HTTP 回执，覆盖打开并关闭聊天、退出菜单、继续、取消、重复点击、失败重试与结算竞态。服务端的实际扣费、判负和幂等由独立测试核对。

## 战斗规则兼容

客户端在首帧按 `BattlePreviewFactory.SupportsRules` 校验实战规则版本。新局使用规则 44，已开始的 V39 至 V43 对局按原规则继续。开启自动技能时，三觉及以上的尤贝乌斯首回合优先使用可用的二技能，再在额外回合使用可用的三技能。关闭该英雄的自动技能时只使用普攻。首包中的开场快照、首轮自动出招、之后的出招和轮询都沿用同局版本。编辑器工作区的 V36 至 V38 仅支持读取已录制的帧。正式录像按自身归档校验初始状态、逐帧版本和最终快照。

行动者面板按定义 ID 读取静态 _su 横图，怪物与英雄共用 BattleActivePortrait。多段攻击依照演出图的 HIT 播放受击声，同一段命中多人只播一次。在线技能预选检查冷却和最低资源门槛，实际消耗和可用性由服务端判定。编辑器回放只在规则版本和冻结战斗配置相容时使用工作区表现。见[回放与技能检查](../../../../Docs/Delivery/BattleReview.md)。

技能演出窗口按源帧定位。自动播放、召唤预览和战斗使用 `BattleSkillPresentation.StageRate` 换算动作时间，特写按帧表时长停住动作，声音按音轨原速播放。调整位移或显隐时用同一技能左右换边，检查受击点、投影、回场和中断释放。含特写的实时预览用 `TickPlayback` 推进，逐帧调试和收招交接用源时间 `Tick`。落点以角色模型为准，勿移动编队槽。

长按技能时，穿透说明由 `battle.inspect.piercing.*` 提供，关联卡与主卡共用透明度修正。回合姓名淡入覆盖 TMP 各图集页，退场图层按战斗会话复用。残影的菲奥雷托五段伤害显示与收尾镜头的参照见[验收说明](../../../../Docs/Delivery/BattleUiDec17.md)。

隐身沿用 `stse_hide` 的两层雾粒子，跟随角色的 `shadow` 骨骼，保留角色本身的不透明度。技能隐藏角色时雾也隐藏，解除隐身或死亡会清空粒子。调整素材后用 `BattleUnitPresentationAssets.RefreshStealthArt` 单独更新 `UnitPresentation` 上的引用。

定位技能后半段时，在技能演出窗口逐帧检查主体、影子、背景和回场。拉斯切敌方镜头后隐藏施法者，戴丝蒂娜的花海按舞台比例铺满，罪戾的安洁莉卡回队时释放节点缩放，残影菲奥雷托的斩击和步行跟随受击点。回归入口为 `BattleLateStageTests` 与 `BattleVioletStageTests`。怪物的头顶等级及首领栏支持三位数。

模拟战观战沿用参战者的战斗 HUD。按房主和客席显示行动者昵称，提示格式使用 `BattleOnlineZhHans.json` 的 `observerTurn`。从公开快照恢复双方生命、灵魂、速攻、战斗狂热和倒计时，关闭技能和烧魂操作。

召唤演示使用同一套技能图、镜头、角色动作与音频调度。按技能目标类型摆放角色，敌方使用史莱姆。支援技能不会让史莱姆播放受击动作。`BattleSkillPreviewDefinition.PrepareBanner` 预热真实舞台并将音频启动推迟到首个 `Step`。普通召唤设置 `KeepDimStage`，仅将 `BGSHOW` 隐场目标调为暗景，不覆盖特写遮罩。实战与回放继续按源图关闭和恢复背景。配置入口见[召唤](../Summon/README.md)。

状态图标以 `Statuses/Source.json` 为入口。对攻击后消耗且没有回合数的强化，按激流的用例检查图标常驻、隐藏数字和消耗时移除。`BattleUnitPresentationAssets.RefreshStatusArt` 按原始键解析已移动到共用目录的图片。状态反馈依赖还须由 `BattleRosterBuild.Generate` 计入施加者分包。

新增状态时用 `RosterBuildTests` 检查施加者的反馈特效和骨骼依赖。封印和晕眩可能复用同一份素材，界面状态仍按各自的键查找。

随机技能分支用配表中的演出与名称键，预览选择不参与战斗判定。长按详情用 `SkillDescriptionAtAwakening` 与 `SkillAuxiliaryEffectsAtAwakening` 读取同一觉醒阶数。用 `BattleInspectionContentTests` 核对三觉前后文案、状态卡顺序及护盾去重。过场停顿请对照 `BattleSkillTimelineDurationTests` 检查镜头结束、特写开始和粒子消散的时间。回场位置用 `BattleStageContactTests` 检查双方视角，另须确认遮罩解除前已恢复站位。

联机、观战和回放入场时，关门与黑幕只覆盖画面，主页相机继续输出到主屏，直到战斗场景激活的同一帧再停用。`FrameCamera` 只负责屏幕底色，在场景切换与视口外清为黑色。战斗世界的相机、背景和技能演出继续按自身设置绘制。

副本在开战请求期间由 DungeonCurtain 先渐暗，成功后 LoadDungeonAsync 接续同一块黑幕。首波技能的较大骨骼在后台解析，缓存和 Unity 对象只在主线程交接。抵达演出与技能就绪共同决定何时开放输入。竞技场塔可接管编队预载，回放独立准备。整图地面回绕时用原始 UV 梯度采样，避免强制各向异性过滤在接缝引入亮线。

## 副本在线入口

副本按服务端逐波下发的 `Wave.Index`、`Count` 和 `IsBoss` 展示进度。当前配置中解锁等级低于 40 的关卡有两波，其余有三波。进入三波关的第二波时只播放行进过场，第三波才播放首领警告。备战检查涵盖全部波次的敌人与召唤物，换波不结算奖励。战斗资源按 `Config/Monsters/Catalog.json` 的真实定义清单核对，`MonsterAssets.Build` 检查客户端规则和可战斗身份后再由 `MonsterBattleAuthor.Generate` 生成独立的战斗索引。

回归检查用 `DungeonWaveWireTests.ConfiguredWavesHavePlayableFinalBosses` 逐关核对首领原表 `monster_tier`、波数、模型、头像和技能，`DungeonWavePlayTests.BossIntroUsesOneCompositeClipFromWarningThroughReveal` 在同一个过场实例上连续检查普通波次和首领波次。隔离测试工程需同步 `Config/Dungeons` 和 `Config/Monsters` 下的当前配置。

灵魂槽的外圈、底衬、轨道和蓝色填充由 `BattleSceneBuilder.ConfigureSoulFrame` 统一设置。完整生成、更新 HUD 细节、单独补圆框共用这一入口。原始布局取 `inbattle_hud.csb/base/n_soul`，`sbg1` 用 `_game_hud_soulbg1.png` 和原节点透明度 153/255，`sbg2` 与 `soul_gauge` 使用同一布局的坐标。仅更新这组节点时使用菜单中的“补齐灵魂槽圆框”，保留预制、图集和场景实例标识。

`BattleCatalog.json` 的多行技能文案由配置读取器在JSON转义前规范为逻辑LF，源文案键、中文内容与数值规则保持各自身份；更新后通过正式Generate入口同步。资源归档仍按实际快照字节固定身份，不以“仅换行”冒用旧归档或旧构建来源。

技能栏的亮度由技能可用性和冷却遮罩管理，输入锁、暂停以及被动的不可施放属性不再叠加通用按钮的禁用乘色。所有技能按钮在表现作用域内设置 `GameButton.KeepBrightnessWhenDisabled`，关闭时恢复原值；被动仍不可施放且保留长按介绍，无冷却时维持原图亮度，冷却结束移除对应遮罩。

`BattleOnlineLaunch.LoadDungeonAsync` 沿用现有资源准备、场景装载、取消和卸载所有权，接受 endpoint、邀请的 roomId/battleId/contentHash/battleContentHash、现有登录 Bearer 与取消令牌。副本独立使用 `OnlineBattleMode.Dungeon`；该值尾追加，已有模式数值保留。读战斗与命令分别走 `/api/dungeons/battles/{id}` 和 `/commands`，角色操作仍由服务端判定。

副本入口由`BattleEntryTransition`使用短黑屏淡入淡出，不构造竞技场门或其音效，不用额外最低等待遮盖加载。实际场景、开场快照和模型准备完才淡入；首波调用同一`DungeonWaveTransition.BeginArrival`播放原跑步，完成后开放输入。入场临时隐藏敌方渲染但不关闭已预热骨骼对象，取消／重置／退出恢复原渲染状态。波次跑步沿`WaveStarted`事件队列执行，不用动画回调结算或扣费。

终局在最后击杀及CLEAR播放完成后才覆盖战斗HUD。结果页关闭后继续隐藏Active Unit、HP、技能和CR，恢复战场TopBar供离开／再次挑战使用，不能只跟随输入锁将旧HP大头像重新显示。灵魂槽右端的空神兽圆框复用录像对应`inbattle_hud.csb`的既有`HeroSFrameAlly.png`四段粗金框；`BattleSceneBuilder.InstallSoulFrame()`仅增量更新既有HUD预制，不整写场景，不创建未实现的神兽点击功能。

副本快照必须是 PvE，怪物由选定的 `BattleMonsterCatalog` 逐字段校验定义、元素、形态和技能，数值以权威快照为准。只有英雄进入角色资源包；原怪物使用 `BattleMonsterAssets` 的独立模型／技能闭包，包含预热后的后续波和召唤目标，不冒用英雄包或皮肤。原 Slime 及其四元素限制只保留预览和旧录制；注册的 Light 怪物按自己的来源正常读取。副本保留独立背景和 HUD，不借用模拟战双方玩家栏、狂热、倒计时、竞技场到场标题或竞技场结算。最后一段事件呈现完成后才通知所属导航读取只读奖励收据。

`BattleMonsterAssets` 是本模块自己的不可变载荷，由 Editor `MonsterBattleAuthor` 投影原角色表现索引，借用同一批模型、纹理、文字与声音对象，不新增运行时业务程序集引用。`DungeonWaveAuthor` 正式调用 `DungeonStageAuthor.Build()` 绑定关卡分层映射，再生成 `DungeonWaveArt` 及独立 `DungeonPause.prefab`（后者由 `DungeonPauseAuthor` 嵌套原 Common 按钮、原弹框生成），场景仍只按字段引用 WaveArt，作者不整写场景。原Boss/Warning闭包通过 `ImportDungeonWaves.py`，UI音频通过 `ImportDungeonAudio.py` 的原事件PCM入口，图形／声音的实际验收状态记入本轮交付记录。

`LoadDungeonAsync` 的可选尾参数 `DungeonBattleUi(stageTitle, abandon, restart, stageId)` 由所属导航提供。实时副本显示退出菜单与自动按钮。自动选择仍提交到原服务端命令入口。菜单使用原四按钮布局，设置入口保持禁用。放弃或重开先由同一 `WindowCoordinator` 下的嵌套 `SourceConfirmation` 确认，独立 scope 随关窗、换页、退出释放，实际扣费和奖励仍归服务端。

场景选择必须在 `DungeonWaveArt.stages` 中按明确 `stageId` 找到映射；缺失即拒绝，不以森林替代。`DungeonStageCatalog` 承载作者的分层预制、同纹理 Sprite 子资产、原生 Spine/CFX 闭包和原字段审计。`DungeonStage` 只拥有世界层级与表现时钟，换波按各层 parallax 平移，回放跳步和快照重置恢复对应波的相位，退出恢复原背景。镜头构图、runDistance 与原 scroll 时间单位在 Native 对照前仍是项目初值，不称原作精确公式。怪物回合的大立绘直接播放该怪物的原肖像骨骼，借用原纹理并由场景释放，不放大小头像。

云回放的关卡身份从现有详情顶层 `configuration.stage.id/displayName` 读取；它来自开场冻结配置，不按当前列表标题或当前表回推。回放不暴露放弃、重开等写操作。


重新提取副本UI声音时先构建当前 `Tools/BattleScene/AudioProbe`，再给 `ImportDungeonAudio.py` 显式传入 `--probe <该次输出的AudioProbe.dll>`、`--dotnet <选定SDK的dotnet.exe>` 和外部只读来源根；不自动复用旧任务目录中的过期探针。重新生成同源PCM使用 `--check` 核对声音与来源收据；`--clip EntryEncounter` 增量导入普通 BATTLE 横幅的原 `effect/ui_encounter_baner`，不覆盖旧三项PCM／meta／历史探针来源，由 `DungeonWaveAuthor.InstallEntryArt` 绑定 `DungeonWaveArt.entryEncounterSound`。Warning、Boss、CLEAR和普通横幅各自按对应表现阶段单次调用，录屏重叠声轨不作为声音作者入口。PCM重生成通过不等同于场景播放次数或人工试听通过。

## 连续波次与成员显示

`wave`、`WaveStarted.waveUnits` 与 `UnitAdded.addedUnit` 保留完整状态；波数限制与重复 ID／槽在在线边界拒绝。网络发布下一波最终快照时，`BattlePresentationRoster` 仍保留上一波身份用于未播完的技能、伤害及状态来源。队列等最后技能、反馈和死亡尾完成后再走原跑步／蓝箭头、Boss WARNING与FINAL ENCOUNTER，随后替换现有世界槽和HP标记。表现不提交换波操作、不改变权威状态或发放奖励。

召唤复用相同的槽模型／标记加入路径；离场成员从行动队列移除，旧身份继续可被历史状态追溯。Boss使用原横向生命条和来源头像／技能，生命变化跟随已经呈现的伤害时点。重连重置和回放前后单步按所选快照重建实际活跃阵容，清理旧技能／换波演出后恢复该波，保持相邻操作语义。

导航订阅 `BattleOnlineLaunch.DungeonFinished(string battleId, BattleSnapshot snapshot)`，由自己的生命周期取消请求并解绑。场景的 `DungeonOverlayRoot` 提供 Canvas 挂点，位于受控战斗 HUD 输入组之外；完成事件之前自动 `SetDungeonOverlayBlocked(true)`，收据确认后导航调用 false 并展示自己持有的离开／重刷／下一难度控件。该方法只控制显示层输入，不改变快照或发奖。重刷须先通过原 `ExitAsync` 卸载旧场，再用新邀请进入；`Returning/Exited` 继续管理返回和资源释放。卸载及 simulation 释放后挂点失效，调用方应清理自己的窗口作用域。

回放白名单包含 dungeon，保持 PvE 呈现及只读控制，真实放弃的 InProgress 最后快照不会被伪造为胜负；回放不触发 live 完成事件。副本收据、MVP 与后续动作布局由独立副本 UI 模块负责，不能把只支持双方英雄头像的竞技场统计面板直接用于 Slime 阵容。

`BattlePartyStats.Open` 复用原 BattleResult 与列预制，仅呈现玩家一侧并居中，仍保留三个贡献分类与关闭／释放，不索引怪物英雄头像或重新播放胜利徽章和声音。副本最终胜利由战斗场景在最后伤害／阵亡尾结束后播放原 `uieff_stageclear` 的 `start_clear` 和有界 `loop_clear`，同场只启动一次原 `stageclear_base` 音效，结束才通知导航打开MVP。原CFX循环由UI退出控制，本项目的有界停留由 `DungeonWaveArt.clearHoldSeconds` 配置；这不是原作未核实时长的结论，不影响权威终局或奖励事务。

`BattleOnlineLaunch.PlayDungeonVictory(definitionId)` 由导航确定本场真实MVP后调用，复用战斗场景现有 `BattleVoice` 的原 `/evt/win` 注册事件；场景终局之前、重复打开奖励／统计和卸载之后均不追加胜利语音。CLEAR、Warning与Encounter使用离线原事件PCM及同一场景的音频所有权，关闭或取消时停止并释放；不会新建第二套FMOD系统或把录屏的重复声轨当作两个业务音效。实际人工听感与完整场景验收另列，事件调用不替代试听。

直接SCSP命中、CFX容器和粒子分别按原引用格式播放。有限父的附着子占用不能超出有效父生命周期；具名循环STOP的结束段分别受显式自身寿命和父截止限制，不能把单次loop周期当作退出截止。[源语义与回归入口](../../../../Docs/Development/CharacterAssetImport.md#2-转换保留原始语义)

## 玩家头像的场景持有

`BattleOnlinePlayers.OwnArtwork` 将玩家头像租约交给 `BattleOnlineLaunch`，场景成功卸载后才释放；卸载失败保留到重试成功。未接受的进入请求仍由调用方回收，页面返回不能提前释放战斗 HUD 正在显示的头像。[角色美术与释放顺序](../../../../Docs/Development/HeroArt.md)

## 预览音频所有权

`BattleSkillPreviewSession` 为自己的 `BattleVoice` 分配独立随机种子，使反复重建的原生音频系统可以选择原事件中的不同完整台词。普通战斗、回放和时间线调用保持默认零种子；暂停、取消和释放仍由同一预览作用域管理。底层初始化的新增重载位于 Bootstrap AOT，分发时需要匹配母包。

## 回放相邻步骤

回放两组左右箭头每次切到相邻的已记录操作快照，正在播放技能时也以该操作的权威快照为当前步骤；前进不会只结束当前演出，也不会跳到最后一步。单步会暂停时钟、角色和声音，点继续后才恢复下一操作保存的决策等待。开场不能后退，最终步骤不能前进；后退会清理结算遮罩并恢复相邻保存的存活状态。这里的步骤是服务器磁带的一条接受操作，开场为第 0 条，不重新执行当前战斗规则或给奖励。

历史资源由启动时的可信签名源按该场 `archiveId` 提供，回放场景使用独立资源和场景租约，先卸载场景再释放租约；服务器记录与本机渲染资源缓存分别管理。[永久记录与表现身份](../../../../Server/Host/BattleRecords/README.md)

## 源特效播放

CFX 附着在同一次调用内解析骨骼与父特效，使用完整矩阵并随父对象退役。只有源数据证明有限的循环窗口才按循环播放，独立模型环境与技能过场分别持有时钟和释放责任。特效排序、源 RGB 与材质所有权约束见[源 CFX 决策](../../../../Docs/Architecture/Adr/SourceCfxLayer.md)。

STG 直接引用 `.particle` 时读取该粒子文档，不补造 CFX。有限发射按最后出生时间及最大存活时间计算完成；无限发射必须由独立可达的命名 STOP 证明结束。STOP 停止新粒子出生并保留有限尾迹，取消或关闭则立即释放。源图、原始资源与战斗结算不由表现回调改写。

音频性能采样仅在 Editor 或 development Player 中可用。`BattleVoice` 在相同的 `UNITY_EDITOR || DEVELOPMENT_BUILD` 条件内设置 FMOD 采样开关，普通 release 热更脚本不访问该诊断成员；音频初始化、播放与释放继续沿用原生产路径。

## 目录与规则同步

`Configs/BattleCatalog.json` 由配表生成，包含满转职树 `specialties`。`BattleCatalogData` 按英雄 ID 解析 profile，`BattleUnit.CreateHero` 统一计算权威初值；HUD、技能预览和演出读取该战斗状态，不在表现层再加转职数值。[成长口径](../../../../Docs/Development/BattleGrowth.md#独立转职形态的满树属性)

`one_other_ally` 的技能在没有其他存活已部署友军时不可用；本地与在线技能预览须与服务端目标校验一致。吉祥物海兹全火条件包含阵亡的已部署角色，`Frostbite` 与 仆人克萝爱 额外减免、`Lovely` 专属状态的结算均在共享内核完成。[目标与状态规则](../../../../Docs/Development/BattleCharacterData.md#目标条件与专属状态)

角色表现按 `BattleRoster.json` 的稳定地址分包，由 `BattleRosterAssets` 在场景作用域加载和释放。更新目录、英雄包及共享依赖时保持索引一致；新增角色沿用现有技能图播放器，资源闭包检查与原作音画验收分开执行。

2026-12-06 战后徽章与遮罩使用中心锚点加设计偏移。在 Canvas 尺寸变化时重算徽章位置，解绑归结果窗口作用域。战后测试夹具读取快照的战斗模式和狂热状态。

2026-12-06 同步十个战斗 HUD 头像的现行平台导入设置。保留头像 GUID、原像素和切片。状态特效纹理和伤害字形图集沿用已提交的压缩设置，平台画面对照另行核对。

战斗 HUD 的图标、头像、技能、状态和就绪提示按用途打包。战场背景、伤害字形及需要直接采样的贴图保留原渲染路径。在线倒计时和模拟选禁共用 ScoreClockDigits，在线字体度量与原时钟布局保留。状态回合、连击及目标顺位也改用位图字体保留原字形和位置。

历史回放使用自身的播放控制条。缺少新字体的历史资源由随包状态与连击数字贴图显示，原布局和颜色继续可用。历史资源包中重复嵌入的技能源需要按内容一致性核查。实时战斗使用当前 HUD 和原引用核对规则。[历史资源兼容合同](../../../../Docs/Architecture/Adr/BattleReplay.md)

## 2026-12-05 观战、狂热与模拟战结果

观战进入既有BattleScene，继续使用八角色、权威事件、玩家栏和资源作用域；没有回合操作或结算写入。结束时隐藏战斗操作HUD，保留双方玩家栏和角色；退出/确认释放场景并恢复被暂停的主页。模拟战胜利复用原生徽章；WinnerLayer只将原赢家渐变与身份排在徽章上方，确认按钮留在原GraphicRaycaster。原素材本来存在的细金线保留，未删槽或改播放寿命。

Frenzy从服务端冻结规则/快照显示阶段、时钟和说明，界面动画不结算伤害或奖励。GardenDuel是原atlas的静态参考相位，Mock显式取景profile等比适配；七入口选择和四比例实际4/4通过，原Castle分支保持。Rect作者采用Unity serializedVersion:2格式，并验证导入后实际字段；正式源入口见Tools/BattleScene。前景、idle和部分CFX还没有完整还原，不能称完整动态原场景。

生产YooAssetService在EditorSimulate加载11新地址、取消、释放与重新初始化实际通过；八角色场景/赢家层/退出联合7/7。它不等于Player下载或签名包验收。分项截图、失败根因与当前缺口见[本轮验收](../../../../Docs/Delivery/CommerceSpectate.md)。

狂热当前验收以FinalPinned八图与Inputs为准（prefab c14d21e3…、7文件/12精灵与Main无差异）；12组stage0/3/7×四比例完整字形/不相交是当前源鲜绿回归，此次产品未为制造修复而改动。旧FrenzyFinal重叠图缺输入指纹，仅作历史中间候选，不能标当前Final。


## 在线HUD布局锚点续修

2026-12-04 在线双方栏、对方灵魂原点和登场标题共22个运行时节点使用标准点锚，原实际父宽、偏移和填充语义由既有Tick/尺寸缓存保持。真实显示构造的30帧660行前后最大角点差0.000244像素，精确视觉字段及合法动态Fill均保持，2/2通过。当前SourceKeys新增463项，原映射和实际HUD输入已逐项证明不变后重新实际通过，内部结果在`.artifacts/battle-hud-anchor/Product/ActualAuditSourceV3.json`；这是纯显示构造验证，不含战斗、HTTP、音画或包验收。

新增只读 `BattleReplayData` / `ReplayBattleSession` / `ReplayClock` 和 `ReplayBar`。磁带严格检查保存版本、事件序列、首尾状态与资源档案ID，按服务端记录等待播放；暂停与显式等待快进不改变权威数据、不发送实战command或奖励请求。实际Editor合同通过，历史资源独立包、真实双模式整场/音画与Player仍待核验，不能称已交付。[本轮状态](../../../../Docs/Delivery/EntryUiReview.md)

本轮命名与共用UI同步：节点规范名与源资源/服务端身份分离，绑定key和稳定地址保持；相关资源读取改用公共source key，Editor物理路径经NameMap边界。人物亮度、共享徽章、通用提示、实际红绿回执及未完成的文件迁移/Player验收见[实施记录](../../../../Docs/Plans/UiNameRepair.md)。当前已分发仍为R59，不能用历史Player结果验收新源。

## 2026-12-01 HUD 等级与通用技能提示

头顶等级的 `BattleUnitLevelBadge` 每个实例只拥有一条 `Level value(GameText)`，不再为十位、个位创建 Image。字体由现有 `BattleUnitPresentationProfile.LevelFont` 资源字段显式传入；生成器注入 Common 的 `EquipmentEnhancementDigits.asset`，运行时不查 AssetDatabase 或猜资源地址。字号与字距保持源 26×34、53% 缩放和 8 源单位步距，一位数仍为 `1`，二位数中心保留原偏移。Show 只复用该文本；离场 Restore 先释放它，再移除 marker，并恢复原占位 Image 可见性。HP、伤害、状态回合、目标序号和倒计时保持各自原有实现。

技能长按使用热更 `InspectionPanel` 复用公共主卡/关联卡，使主卡中心跟随技能中心并夹取安全区；松手立即禁用本次提示交互，视觉仍按公共淡退关闭。数字字体最终使用 Common `SourceBitmapNumber.shader`，唯一 UsePass 复用 UI/Default/Default，仅补 `_CullMode=0` / `_Padding=-1` 以满足 TMP 回退 SubMesh 与原透明 quad；不另写混合或描边程序。纯 UI/Default 未裁切 RT 对照的 mask 差异 0 只属于该实验；真实 Mask/RectMask2D 图像最大差为 1 LSB，RectMask 的 127/128 阈值边界不能称 raw mask 完全一致。包装 shader 的整合回归以交付回执为准，均不能替代 Player 验证。

本轮 Common AOT 数字合同改变，需要新母包；当前待构建，不能沿用下文 R59 Windows 回执。参考与实现范围见[本轮计划](../../../../Docs/Plans/HeroUiEntryFollowup.md)，实际图形/行为、截图差异与交付包状态见 [R60 交付记录](../../../../Docs/Delivery/R60UiFollowup.md)。

R59 签名包重新生成 `BattleResult` 和列预制以同步共用资源引用，保留原 GUID。完整图形回归再次核三页贡献、MVP 和长按退场；Windows 同一签名包的胜利、失败、NPC 开场战败及各三页统计均实际通过；[本轮报告](../../../../Docs/Delivery/R59UiReview.md) 保留首次签到探针失败和其复跑，未称平局已在本轮实机验证。

竞技场和模拟战的战后统计窗统一使用 [WindowFade](../../Common/HotUI/WindowFade.cs)。11 月 28 日原片 05:03.418 开始显出空框，05:03.665 出现首列，05:04.199 时八列就位。R57 先用 0.20 秒显示面板，再从左向右每隔 0.045 秒引入一名参战英雄。每列的头像、计数和贡献条在自己的裁剪范围内用 0.22 秒展开。切换统计页签直接更新已展开的列。关窗在 0.20 秒内淡出，收回或离场会取消未完成的入列动画。[原片逐帧时间](../../../../.artifacts/r57-header-battle/open.jpg) · [R57 图形模式逐列入场](../../../../.artifacts/r57-header-battle/after/battle/statistics-columns-entering.png)

普通竞技场与模拟战共用战斗场景、行动播放、入场和 `BattleResult.prefab` 结算。服务端确认终局且最后一段行动播完后，两者都播放胜利或失败徽章及音效。点击「战斗结果」可查看双方的贡献统计，点击确认返回各自的入口。平局沿用同一张结算面板。徽章和声音参照 [模拟战结算录像 P2 08:44–08:47](../../../../Docs/Delivery/ResultR24.md)。

2026-11-28 20:01 录屏在 05:04.5、05:05.6、05:07.4 展示「全体」「伤害量和恢复量」「战斗支援」。统计页使用原包 `result_stat.csb`、`result_stat_item.csb` 的布局和美术，八个位置嵌套同一个 `BattleResultColumn.prefab`。己方白框、对方红框，头像上方显示当前页签的队内占比、首次行动回合和个人击杀数，胜方最高贡献者显示 MVP。点击面板外可回到结算。该片段的客户端构建号及录制倍速未确认。[全体原帧](../../../../.artifacts/battle-result-stat/reference-304.5.jpg) · [伤害与恢复原帧](../../../../.artifacts/battle-result-stat/reference-305.6.jpg) · [支援原帧](../../../../.artifacts/battle-result-stat/reference-307.4.jpg)

伤害、承伤、治疗、减益、增益、复活和击杀均取服务端逐人快照。本项目「全体」的进攻项合计伤害和施加减益的次数，防守项合计承伤、治疗、施加增益和复活次数。页签按双方各自总量计算队内占比，以同页双方最大单项作柱高标尺。原录屏能确认「全体」的布局和两色贡献值，该片段未给出评分权重。切换账号视角时，头像和各项数值随角色换边。[实战事件对照](../../../../.artifacts/battle-result-stat/isolated-http.json)

打开统计时，胜败徽章继续播放，Spine 网格的显示强度随统计层逐帧降低，使框内保留微弱的徽章光形。关窗时恢复同一徽章的亮度。原片有效画面为 2464×1200，左侧另有 144 像素黑边。图形回归使用相同的有效宽高，分别检查空框、入列中途、三个最终页签及关窗后徽章的恢复。原片采用殿堂场景，测试采用草地场景，参战英雄与贡献值也随对局变化。该段原片仅提供胜局；负局和平局使用各自的项目实拍。模拟战的两端和服务重启后的快照对照由 `ArenaDraftTests.TwoSeatsDraftPrivatelyAndBattleRetainsCommandsAcrossRestart` 覆盖。[全体](../../../../.artifacts/r57-header-battle/after/battle/Statistics-0.png) · [伤害和恢复](../../../../.artifacts/r57-header-battle/after/battle/Statistics-1.png) · [战斗支援](../../../../.artifacts/r57-header-battle/after/battle/Statistics-2.png)

普通竞技场若由守方先手，初次读取零游标时可同时收到自动行动前的权威 `openingSnapshot`、当前快照和连续事件。入场时按前一快照放置存活角色并显示开场神器，入场动画结束后，超出其事件游标的技能、受击与死亡交给现有行动队列顺序播放。即使守方在玩家首回合前全灭玩家队伍，也须等动作完成才出现失败徽章。重复轮询使用已消费的最新游标；重连或事件截断直接恢复服务端当前状态。

入口显式指定模式。固定关卡使用账号会话访问 `/api/arena/tower/battles/{id}`，双人房使用房间接口及行动时钟，神器试战保留练习返回按钮。每个队伍位置在 1 到 4 之间且唯一。固定关卡或试战允许空位置，例如 1、3、4 号位，解码、模型装载、相机站位和头顶状态使用相同的服务端位置。模拟战双方各有四人。客户端只控制己方技能、目标并消费服务端事件。

双方资料由统一的 `BattleOnlinePlayers` 输入。普通竞技场显示当前玩家的昵称和代表头像，对手使用关卡名与守方首位头像。11 月 29 日的受控 PlayMode 经过真实场景与终局 Binder，核验了三人稀疏编队的胜、负、双方头像和昵称、战斗详情，以及音效播完后退出。两种模式使用同一金色胜利、紫色失败徽章。原模拟战录屏 P2 08:47 有胜利画面，失败使用已导入的同组原版资源。[原片与两种模式的受控画面](../../../../.artifacts/arena-entry-fix/battle-result-comparison.jpg)

设置环境变量 `ASTRAL_RESULT_AUDIO_CAPTURE_DIR` 后，`TowerKeepsSparseSlotsAndShowsArenaResultsForVictoryAndDefeat` 在开启结算前接入 Unity 主混音输出，导出完整 48 kHz 双声道 WAV。普通竞技场胜负声音与同一套模拟战资源实测对齐，录得非静音结果；原胜利片段带原片现场混音，原片这一场没有失败。听感由试听者判断。[胜利原片接项目输出](../../../../.artifacts/arena-entry-fix/result-audio/victory-reference-then-tower.mp3) · [失败原事件接项目输出](../../../../.artifacts/arena-entry-fix/result-audio/defeat-source-then-tower.mp3) · [主混音量化结果](../../../../.artifacts/arena-entry-fix/result-audio/mix-verification.json)

技能横幅两行分别显示角色名及实际技能名，按 TMP 可见字形核对第二行。轮到无法行动的角色时，表现层切到该角色头像，显示「无法行动」，停留约 1 秒后再推进后续事件。该等待只影响客户端表现时钟。胜败中心提示及闲置平局标签从结算绑定与生成器移除。[公开眩晕录像、项目取舍和回归](../../../../Docs/Delivery/EquipBattleRevieD89B.md)

召唤页可以用 `BattleSkillPreviewDefinition` 在独立镜头中播放指定技能。会话用同一演出图、人物骨骼和目标受击逻辑，将 CUTIN 停顿计入播放时长。窗口按实际显示像素取图；两份预览各自管理时钟和资源。预览只运行表现。[国服召唤分镜与 4K 对照](../../../../Docs/Delivery/ClientImageQuality.md)

竞技场入场门与 IGNITION 根据实际视口绘制，战斗头像在 Windows 上按源 PNG 保留颜色。1920×1080、3840×2160 和超宽屏分别做图形回归。[渲染尺寸、导入格式与源图](../../../../Docs/Delivery/ClientImageQuality.md)

塔玛林尔变身后，两个偶像技能保留在原来的前两格。凯隆强化普攻和迪埃妮三技能分别按自己的原始动作恢复战场和人物。反击、夹攻、额外攻击及被动启动时的闪光共用原声；技能明确改变冷却时，角色头顶显示实际减少的回合数。[技能栏原帧、动作和声音验证](../../../../Docs/Delivery/BattleFollowup.md)

2026-11-22 核对 70 名角色的动作收尾，修正凯隆、伊赛丽亚和济纽亚的等待，按施法方镜像立绘、逐技能结清多段伤害拖尾，并调整冷却选择、反击提示、技能横幅和烧魂光束。[技能收尾与操作](../../../../Docs/Delivery/BattleActionRecovery.md) · [凯隆与泰妮布里雅镜头](../../../../Docs/Delivery/StageContact.md)

当前行动者姓名采用原版姓名栏的常规字族、字号与独立细黑边。战斗效果提示在亮色技能背景上使用更深的黑边。[文字与原版录像对照](../../../../Docs/Delivery/BattleTextR24.md)

模拟战结算首次出现时播放对应的原始胜利或失败音效。固定预制使用游戏字体显示按钮，遮罩开关已逐像素比较。[结算画面与声音复核](../../../../Docs/Delivery/ResultR24.md)

普通伊赛丽亚三技能按原对象轨道一起移动和收缩巨剑，反打期间只保留目标。剑门白芯、镜头范围、原切入及左右方效果已逐帧复核。[伊赛丽亚三技能逐帧记录](../../../../Docs/Delivery/IseriaS3R24.md)

战场背景按技能图 `BGSHOW.time` 渐暗与恢复，伊赛丽亚开场用时 200 毫秒。未指定时长时立即切换，角色与 HUD 保留自己的颜色。

普通巴尔＆塞尚依据 `ANI_POS.delay` 在立绘后横飞并引爆目标。[三技能镜头来源与复核](../../../../Docs/Delivery/BattPresentatRev5078.md)

当前行动者脚下使用原包 `focus.png`，椭圆固定在人物脚点，亮度约每 0.96 秒循环一次。联机、本地预览及操作被服务器退回时都从当前行动者恢复指示。[光圈原帧与场景测试](../../../../Docs/Delivery/BattlActiGrouFocAD0B.md)

复核大招时同时核对切入前后的战场角色。赛西莉亚飞枪镜头按原图移开敌方，汀果厨锅镜头按 `LAYOUT.alone` 只保留施法者。塞丽拉的模糊动画由源节点的振幅驱动。现有 70 个普通形态的录像对照和时点见[角色清单](../../../../Docs/Delivery/N20261121S3ViRos762D.tsv)和[镜头复核记录](../../../../Docs/Delivery/SerilaStragethS3.md)。

技能输入使用权威回合的本方行动者，选好技能与目标后隐藏控件。服务器验证后送出演出或恢复操作。新增的模拟战结算预制读取实际终态和本方四人，爱心固定为 1 级。头顶血条、队伍血条、行动条与跳字的节奏、身边回血及头顶增益的原包依赖见[战斗与召唤复核](../../../../Docs/Delivery/BattleAndSummonR23.md)和[角色与结算复核](../../../../Docs/Delivery/BattPresentatRev5078.md)。

`BattleHudParticles` 的源粒子解释器也由 Arena 的确认特效复用，竞技场自行持有时钟、相机、图集和播放生命周期。

治疗和状态获得等通用反馈的 Windows 纹理使用 RGBA32 保留原包 PMA 的色阶。治疗的软光、实色十字与受疗者共用排序层和队列，较近一排人物及 HUD 按场景顺序遮挡这些粒子。原生全屏、平台导入和像素复核见[Windows 战场清晰度](../../../../Docs/Delivery/WindowDisplClari4C94.md)。

眩晕与睡眠通过权威事件及重连快照驱动角色原包的 `groggy` 循环。受击和技能骨骼占用结束时仍受控则回到该姿势，两种控制均解除后恢复待机。本批十个战斗模型均含此动作。原状态表 `cs_player` 205 / 205k 把五星环 `stse_stun.cfx` 挂到 `top`，缩放 1.7。206 / 206k 在同一骨骼挂睡眠 Z 字 `stse_sleep.cfx`，缩放 0.4、向下偏移 50 源像素。两组特效各自随附着骨骼移动，净化、到期、死亡或离场时按对应状态回收。`Tools/BattleScene/ImporBattlStEffeD397.py --effect sleep --check` 可复查睡眠资源，换成 `--effect stun` 可复查眩晕。

`BattleActor` 的状态模板包含效果文字层，复用头顶状态条的投影、缩放和显隐。已收到的状态施加、速攻值变更、抵抗、回合和被动等权威反馈在角色旁堆叠升起，沿用原版状态图标、界面字型及简体中文文案。文字使用原包 `daum.ttf` 的正常字重、亮金／浅紫字面和黑色描边，图标跟在同一文字列左侧。描边材质随 `UnitPresentation` 显式引用，使用 TMP SDF 基础通道渲染外轮廓。提示词按 HUD 的可见时间计时，避免在长帧或全屏遮挡中出现并消失。只对已有明确事件的效果显示名称。已持有的不死实际挡住致死伤害时，权威伤害事件标记本次触发。直接攻击在最后一个命中点显示「不死」，持续伤害在结算时显示。

战斗场景使用原作 HUD、两套森林背景和双方各四个站位。默认八名英雄互不重复，使用同一个 `Res/Prefab/BattleActor.prefab` 的八个实例。相关规则及画面证据见[战斗资料](../../../../Docs/Development/EpSevBattReferen4159.md)。

模拟战在线入口接收服务器创建的 4 对 4 对局，按本方视角显示阵型。开局快照、回合就绪、命令和事件轮询复用同一个托管 HTTP 客户端。走本机回环地址时直接连接服务端，退出对局时取消请求并释放连接。蓝光闸门遮住加载。开门后我方原地显示感叹号，对方沿地面跑入，入位时播放原包 `dust_landing` 的浅色脚边扬尘，双方就位后镜头拉近。联机按 16:9 参考帧校准决斗场地板透视、两队脚点和最终镜头，入场期间背景固定在世界坐标，镜头约收近 15% 并小幅下移。超宽屏保持战斗的垂直取景。决斗场的白帷幔源层 `rta_021_m_5` 位于地面层后方，缆线下方的原版红色落地光 `rta_021_m_3` 叠在地面上。用 `Tools/BattleScene/ImportRtaStage.py --check` 验证合成及源清单。参见[联机选禁与入场](../../../../Docs/Development/ArenaDraft.md)。

## 打开与编辑

1. 在 Unity 使用 `Tools/战斗场景/打开场景`，或打开 `Scenes/BattleScene.unity`。
2. 点击 Play 自动开始。Game 视图可用 16:9、全面屏横屏或平板比例。静态舞台和界面在编辑时可见，Spine 网格在 Play 时创建。
3. 双击 `Res/Prefab/BattleHud.prefab` 可直接编辑。顶部按钮、行动条、单位血条、当前角色、魂力和技能分组排列。通过 `Tools/战斗场景/验证 HUD 绑定` 检查引用。
4. 白天舞台使用 `Res/Prefab/Forest2Stage.prefab`，暮色舞台使用 `Forest3Stage.prefab`。替换场景中舞台实例即可换景。每个图层可单独调整。角色脚点在 `Units/Allies` 与 `Units/Enemies`，每方有前、下、上、后四个组。编辑态信息条使用HUD作者摆位；运行时按动画top挂点投影跟随人物及镜头缩放。

`BattleSceneBuilder.Generate` 是可从隔离工程调用的作者工具，会重建示例场景、三个预制体和生命数字位图字体。编辑好的正式布局以保存的 Unity 资产为准。其完整批处理方法名是 `AstralOath.Client.BattleScene.Editor.BattleSceneBuilder.Generate`。

技能演出编辑器的时间轴按帧显示。重叠片段在同轨道的不同子行可单独点选，悬停同时显示播放帧和源时点。双目标演出可换边预览，支持撤销整套还原。见[编辑器操作](../../../../Docs/Development/BattSkiTimeliEdi41F1.md)。

## 结构和后续接入

- `BattleHud` 继承 `UIBaseView` 并验证 BindingMap。场景 Canvas 上的 `BattleHudPreview` 管理普通 C# `BattleHudBinder` 生命周期。预制体使用 GameText、GameButton 和 BindingMap。Burn 与三枚技能按钮接受点击，布局模式的魂力与角色固定为当前拉斯。
- `BattlePreviewActor` 通过现有 SkeletonPlayerFactory 读取原版骨骼及图集，进入 Play 时生成，禁用或卸载时释放网格和材质。每个 `BattleActor` 实例用 `Hero Id` 指定角色。站位保存朝向、大小和排序，角色模型、技能、头像、语音及战斗面板从现有角色目录与配表解析。
- `BattlePreviewViewport` 在安全区内保持 16:9，世界与 Screen Space Camera HUD 使用同一摄像机。HUD 作者坐标以 1280×720 左下原点记录，生成时乘 1.5。地图图层位置和站位来自对照后的手调。Forest2／3 的草地按原宽高比布置，底边固定在设计坐标 Y=-2，连续草带覆盖八个站位及其影子。替换舞台时用各槽位的世界坐标核对可站草带。梅赛德丝的待机保留原骨骼悬浮。
- 场景通过独立试玩入口和直接资产引用运行，正式启动和 YooAsset 收集另行接入。正式流程接入时另定资源地址、数据契约和服务端准入。

## Burn 和技能选中预览

- 进入 Play，Burn 播放原版入场和 0.6666 秒闪动。普通技能选中叠加 `hud_skill.csb` 的 `selected` 图层（`cm_select_skill.png`，114×120，中心相对技能图标左 3、上 4 个设计像素）、Spine 闪动和粒子。切换时清除上一枚的效果。
- 点击 Burn 立刻播放魂力闪光并切换为 Cancel，同时拉斯的 S2 播放燃魂起手。231 毫秒后出现蓝色燃魂描边与粒子。点击 Cancel 中断闪光并解除燃魂，刚才选中的燃魂技能继续以普通样式选中。
- 这段说明适用于进入 Play 后的布局模式。试玩模式的消耗、目标与技能结算见下节。关闭或隐藏 HUD 时释放粒子、骨骼与按钮监听。
- `Res/Effects/Hud/Source.json` 记录原版 SCSP、SCT、atlas、CFX、粒子和按钮 PNG 的来源及哈希。Git 保留原版 atlas 的字节及换行。使用项目素材 Python 环境运行 `Tools/BattleScene/ImportHudEffects.py --check` 验证，去掉 `--check` 复现素材。Unity 编辑器批处理入口 `AstralOath.Client.BattleScene.Editor.BattleSceneBuilder.InstallHudEffects` 只更新 HUD 点击配置与场景组件，可用于保留已编辑的站位和布局。
- 源 CFX 的顺序、描边颜色和 Spine 曲线沿用原数据。粒子在 Unity 中按原参数播放，专有的发射模式按爆发与持续发射重建。视觉外观参考原版战斗截图，按钮和技能锚点按当前布局对齐，原作连续录像逐帧对照仍待验证。[原作战斗截图](https://d3kxs6kpbh59hp.cloudfront.net/community/COMMUNITY/718883b8c9f34eaca8e89ee116e1e29d/1f0480fa6b5144a584877ad1c1d10df7_1617085685.png)
- Unity 2022.3.62f3 实际 HUD PlayMode 回归 2/2，EditMode 215/215。PlayMode 带图形运行 `BattleScenePreviewTests`，设置 `ASTRAL_BATTLE_CAPTURE_DIR` 可导出 Burn、技能选中和使用反馈的 1920×1080 截帧。

## 战斗试玩

进入 Play 后自动开始本地试玩，无需点击入口按钮。单击技能可手动选择友军或敌军。以技能高亮和可选单位表现选技状态；中央不再显示选技或点击目标的引导，实际释放仍播放原版技能标题。0.5 秒内再次点击同一技能时，AI 仅代选该技能的目标。敌方自动行动；右上 Auto 可将己方交给同一套 AI。燃魂准备期间保留已选技能，只允许该技能出手或使用 Cancel。点击 Burn 准备时播放原版 FMOD 音效，实际魂力仍在接受施放指令时结算。
技能冷却、生命、状态和魂力按共享规则更新。右上暂停提供继续与重新开始；编辑器菜单 `Tools/战斗场景/开始试玩` 仍可用于重开。退出并重新进入 Play 会创建新局。

已导入的 STG、CFX、Spine、粒子与角色 timeline 驱动动作、位移和命中特效，FMOD 在 Windows 播放原版技能音效和日语语音。敌方回合隐藏技能组和 Burn。行动条头像按行动值从上向下移动，当前行动者在下端。我方头像使用白色边框，敌方使用红色。点击左侧沙漏展开原版行结构的行动值、生命、技能冷却与状态，点击空白关闭。技能冷却使用贴合图标的遮罩与回合数，伤害与治疗使用独立浮字。动画消费有序事件，状态由同源规则决定。试玩场景依赖共享战斗程序集，`BattleScene` 已登记为 HybridCLR 业务程序集。双人 HTTP 验证、规则口径及当前差异见[战斗第三步](../../../../Docs/Development/BattleExecution.md)。

非行动角色循环播放 `idle`；轮到角色时单次播放 `b_idle_ready`，随后循环 `b_idle`。受击或技能可以中断入场准备，同一回合恢复时沿用当前待机。多段命中逐段播放受击、护盾消耗、绿条扣血和飘字，同一目标的红色损血区间在末段命中后才开始收缩。死亡由已接受的事件触发。收起头顶信息，保留末击后转入失衡姿势并暗化。2026-11-08 E7WC Knockout Stage Day 6 约 50:28.27–50:28.87 的右侧目标脚部留在原位并弯身变黑，角色形态与倍速未确认，动作名是根据本地骨骼姿势选择。爆发开始时剪影短暂保持，随后身体逐渐淡出，粒子独立播放余韵。联机模拟战用原包红色 `death_eff_02 / death_pati_01`，试玩用原包紫灰色变体。死亡粒子的源色在提交给 Linear 渲染前转换，保留原版深色外雾与红色亮部。见[战斗演出修订](../../../../Docs/Delivery/BattVisuRefinemeA42A.md)。

## 魂力和战斗说明

- 标准魂力上限 80，每满 10 点点亮一个原版蓝色火魂。剩余点数显示在进度槽，燃魂按权威事件消耗。原版 Burn 和 Cancel 在对应阶段暂时覆盖右侧槽位。
- 长按底部技能、角色头顶状态或行动条详情图标查看说明。技能附带关联状态、夹攻和燃魂信息，主技能区还展示强化列表。松手、拖离或取消按压立即关闭说明，长按松手不触发施法。
- 世界铺满横屏，互动 HUD 对齐安全区。高宽比、技能标题和音频的验证见 [说明与录像对照](../../../../Docs/Delivery/BattleInspectionUi.md)、[全面屏](../../../../Docs/Delivery/BattleWideViewport.md)、[魂力](../../../../Docs/Delivery/BattleSoulGauge.md)、[日语变体](../../../../Docs/Delivery/BattleVoiceVariants.md)、[技能标题](../../../../Docs/Delivery/BattleSkillBanner.md)。

## 头顶状态与护盾

头顶 Buff 图标与回合数字保留源分辨率和无压缩，使用双线性采样缓和跟随镜头时的非整数缩放锯齿。行动条详情状态图和等级贴图沿用点采样。等级显示使用原 `itxt_num*_b` 位图和 `hp_bar.csb` 的位置；左下 HP 和伤害字体维持各自字体。AI、双击、资源及验收见[本次交付](../../../../Docs/Delivery/BattleAiHud.md)。

- 状态图标和回合数字挂在血条 Frame 下，沿用角色的骨骼 `top` 投影、镜头缩放和显隐。普通增益、减益由 15 项原图映射支持。左起每行最多三个，从贴近血条的一排向上折行，同类刷新复用格子。
- 白色护盾段紧接绿色生命，盾值由权威事件驱动。多段攻击共用原技能 HIT 时间逐段消耗护盾，末段触发生命扣减。普通护盾播放原版 `stse_protect.cfx` 的六层白蓝护盾，挂在身体节点下，每帧读取原 `shadow` 骨骼位置并叠加 CFX 偏移。缺骨骼时使用初始化的地面锚点。盾消失、角色被遮罩或死亡时隐藏。见[挂点与待机复核](../../../../Docs/Delivery/BattlShieAnchRea07A6.md)。状态图标在导入时对齐 Linear 工程的底板透射率，保留原始轮廓与回合数字。
- 使用 `Tools/BattleScene/ImportStatusHud.py` 和 `Tools/BattleScene/ImporBattlShieAuE7A8.py` 重建小范围源资源，追加 `--check` 核对哈希。通过 `Tools/战斗场景/更新血条、状态与死亡资源引用` 更新 UnitPresentation。配置、数据流和原版证据见[头顶状态与护盾复核](../../../../Docs/Delivery/BattleStatusShield.md)及[原版六层护盾和底板校正](../../../../Docs/Delivery/BattShieRefineme685D.md)。

## 角色配置

Luban 快照 `Configs/BattleCatalog.json` 含四十名英雄、成长模板、觉醒节点、120 个技能槽及文案。编辑入口及来源见[战斗角色数据](../../../../Docs/Development/BattleCharacterData.md)。换人时在场景选择 `Units/Allies` 或 `Units/Enemies` 下对应槽位的角色实例，修改 `BattlePreviewActor > Hero Id`，进入 Play 或重开应用。可用 `Tools/战斗场景/更新角色资源引用` 刷新布局预览使用的缓存引用。默认阵容及验收见[八英雄通用预制体](../../../../Docs/Delivery/EightHeroBattle.md)。

## 素材和验证

- `Res/Textures/Hud` 含原图、三人头像和九张技能图标。来源清单记录 13 份原始 CSB 布局证据和 PNG 的尺寸、透明边界、SHA-256。燃魂按钮的英文是原图的一部分。
- `Res/Fonts/BattleHpDigits.asset` 用本地原版 epic7num 图集和度量生成。原作行动者动态节点的实际字体绑定尚未证实。沙漏、完整头顶条、技能框与半透明底条的源图和摆放依据见[HUD 复核](../../../../Docs/Delivery/BattleHudFidelity.md)。
- `Res/Textures/Backgrounds` 含 Forest2/Forest3 各六层。裁块保持原尺寸，PMA 边缘转换为常规透明，适用于 Unity SpriteRenderer。完整原图集及其余关卡留在只读来源。
- `Res/Units/Slime` 含一个怪物的 SCSP/图集/SCT 转换产物，保留原骨骼版本。其 PMA 图集保持无压缩且关闭透明边缘扩展，复用现有 Spine 渲染桥接。
- 用项目角色素材 Python 环境执行 `Tools/BattleScene/PreparePreviewArt.py` 可核对 HUD/背景；加 `--restore` 按同一来源复现。怪物导入入口为 `Tools/BattleScene/ImportPreviewUnit.py`。原始目录始终只读，GUID 由已提交的 meta 保持。
- 实际执行见[HUD 复核](../../../../Docs/Delivery/BattleHudFidelity.md)和[首次场景验收](../../../../Docs/Delivery/BattleScene.md)。试玩验收记录见[战斗第三步](../../../../Docs/Development/BattleExecution.md)。

## 全屏演出与音频维护

战斗读取现有角色的原始 CUTIN 帧、镜头、背景、CFX与骨骼事件。拉斯和安洁莉卡 S3 播放各自的 Cut-in，梅赛德丝 S3 采用源背景与镜头；部分 S2 的镜头/压暗也由各自源数据驱动。有 LAYOUT 的特写暂隐非参与单位的 Renderer，完成或中断恢复，不改站位及权威结算。镜头期间浮字投影到实际目标位置。

史莱姆攻击使用原始 model/slime/ani/skill1，命中按原 hit 时间0.7秒播放钝击和目标自己的日语受击事件。新增 Res/Sounds/gerneal.bank.bytes 通过 Git LFS 保存，来源在相邻 source.json。行动条四种史莱姆头像与本场皮肤目检匹配，记录于 Hud/Readiness/source.json，不等同于原版怪物数据库已解码。

素材校验与恢复入口分别为 Tools/BattleScene/ImportBattleAudio.py、ImportReadinessHud.py、PreparePreviewArt.py，使用项目的 .tools/character-assets/Scripts/python.exe。场景序列化更新仍使用 InstallHudEffects，保留作者布局和现有 GUID。[完整调用、复现与限制](../../../../Docs/Development/BattleExecution.md#2026-11-12-演出对照修订)

本轮网络参考限定近期实际查看的画面，并明确录像版本不可确认的范围；详情面板以本地原版 CSB 为结构依据。[参考记录](../../../../Docs/Delivery/BatPresentaRefer9137.md)。部分后处理、镜头锚点、移动曲线和精细布局仍有诊断，不能称所有技能逐帧还原通过。

## 2026-11-13 通用演出规则

源 ANI_SCOPE 的 jump/landing 驱动接近与归位；camera Spine 曲线与基础镜头分离，原脚点构图和可见地图边界约束统一处理。PPEFFECT sprite_blur 使用短时世界相机合成，CUTIN 与HUD独立叠加；SINE调制为明确标记的重建公式。角色和地面影子分别移动，不按角色ID修补。

原 damage.fnt 位图字形按实际片段逐字弹跳、渐变和短暂停留；每段显示额按原 HIT 时间从权威总额分配，协攻继续累计，死亡显示等待末击。ImportDamageFeedback.py --check 校验12张原 combo 图及字体/CSB来源，InstallHudEffects 更新资源引用并保留场景布局。

新增角色必须遵守[源演出通用规则](../../../../Docs/Development/BattSouPresentatABF0.md)，证据和推断见[镜头调查](../../../../Docs/Delivery/CameraSourceAudit.md)。本轮无需新增外部插件。Shader/内置资源更新仍遵守母包与热更边界，Player平台另行验收；EditMode/Editor画面不能替代目标平台构建。

## 自动试玩与连续表现（2026-11-13）

直接运行BattleScene进入本地实战，敌方读取真实60级实体。右上暂停提供继续/重新开始，暂停保留选技和燃魂；燃魂后仅对应技能可操作，其他图标变暗，只有Cancel撤销。大行动头像在行动条后方。AutoStartBattle=false仅用于编辑布局和独立源演出测试。

源数据预备在进入交互前执行。Cut-in有独立时钟，舞台和命中等待其结束；夹攻在主末击开始，旧演员回位和新动作并行，只有新舞台拥有镜头。角色、镜头、粒子和反馈使用源时间；暂停不修改全局时间或权威状态。音频暂停限定本场FMOD。操作和时序规则见[源演出规范](../../../../Docs/Development/BattSouPresentatABF0.md)与[录像复核](../../../../Docs/Delivery/AngeliTimiRefere50B2.md)。最终测试和性能数值以本轮交付记录为准。

本次通用时序还包括：CFX primitive显式ani与寿命一致、有限DARK的duration后追加fadeOut、CUTIN按源幕布颜色/透明度覆盖普通HUD但保留暂停层。完整失败回归、实帧和性能条件见[时序与试玩验收](../../../../Docs/Delivery/BattleTiming.md)。

## 性能诊断与字体维护

2026-11-13 起，重复站位共享场景内不可变骨骼源，播放实例保持独立，最后持有者禁用后释放源缓存。版本头不再反序列化整个骨骼 DOM；完整原生解析结果须核对版本，避免冲突头选择错误运行库。

`Tools/战斗场景/重建数值字体` 只重建 HP 与伤害数字字体，保持原图和数字指标，补齐 TMP 保留字符。`Tools/战斗场景/构建 Windows 性能诊断包（Mono）` 生成独立性能包；不修改正式母包、热更或发布配置。用法与实际验证见[性能报告](../../../../Docs/Delivery/BattlePerformance.md)，长期规则见 [ADR 013](../../../../Docs/Architecture/Adr/N013BattPerforma45BE.md)。

## 信息条与动作恢复

角色技能收尾按模型的实际落地事件衔接。回跳图没有回程位移时，在起跳至落地之间让身体和影子同步归位。落地后仍有至少 0.15 秒且位移已结束，才使用末段混合待机。按落点提前结束的跳跃仍由原图打断，雅卡泰斯与安洁莉卡的普通攻击沿用单独校准。远程动作完成后若还需等待镜头或特效，只有原位可见且没有后续走位的施法者会提前进入待机，离场剪影继续等待原回场节点。对应回归见 `BattleLateStageTests`。

普通攻击/技能的 CAM、BGHATCH 不整体隐藏生命、等级和状态；各单位信息条随身体Renderer显示，LAYOUT排除旁观者时其条组同步隐藏；全屏 CUTIN 使用幕布覆盖这些信息。技能与 Burn 控制仍按回合/演出管理。BGHATCH 同时保留原 PNG alpha 与预乘混合，不能通过换图或角色参数调整掩盖纹理编码问题。

动作回待机须连续衔接并收敛到完整的目标姿态，检查旧版运行库遗漏键、尾轨清理、循环、暂停和实例隔离。源码、红绿测试、平台边界见[本轮修复记录](../../../../Docs/Delivery/BattPresentatiFiB2B9.md)；后续角色导入遵守[源演出规范](../../../../Docs/Development/BattSouPresentatABF0.md)。Core 桥接改变需新母包，不能只发布业务 DLL。

## 多段受击、个人资源与切换骨骼视角

- 每个源 HIT 重播通用受击，包括完全被护盾吸收的命中。源 NODE_ANI 优先，终结命中交给击倒；受击音仍沿用原有首段触发规则。
- 角色表现 View 统一拥有血条、等级、Buff、个人资源条和护盾。头顶组沿骨骼 `top` 投影到共享 HUD Canvas，护盾光效挂在角色身体 Mesh 下；两者读取同一身体显隐条件。共用 Canvas 让文字和图标保持正向并使用统一排序。
- 战斗中无个人资源的单位使用原版无资源槽底板。角色快照含真实专注或斗志类型且最大值大于0时，头顶HP下显示对应黄条或红条，左下当前行动者也按相同条件显示；配队不显示个人资源。行动值在左侧行动条维护，席可头像按原图等比缩放并固定左下角。
- Spine 2.1 兼容桥根据当前与入场姿态的可见附件识别互斥的同级视角分支。跨分支按源关键帧切换，兼容姿态继续混合。测试与发布边界见[本轮交付](../../../../Docs/Delivery/BattleUnitFeedback.md)。

## 血条跟随、损血与死亡

`BattleUnitStatusPresentation` 按实际命中时刻扣减绿条。英雄头顶条使用 `hp_bar.csb` 的 56×6 设计尺寸，跟随骨骼和镜头，排除角色模型的静态放大倍率。护盾与损血段共用 `GameHudBarSh` 贴图，各自控制区间和颜色。多段攻击累积失血，每次实际扣血只让这段短闪三次。末击后保留 0.5 秒，再用约 0.67 秒匀速收回。夹攻、追加攻击和反击各自记录起始生命。

裂伤按原始生命上限与当前有效上限之差占据血条末端。头顶条的 `hp_dhp` 与行动者面板 `unit_plate.csb` 的 `hp/dhp` 使用同一暗红色（RGB 129、50、45）。左下角生命数字显示当前值和有效上限，斜边血条按原始上限保留裂伤段。治疗至有效满血、护盾变化和受击尾条收回均不覆盖该段。换人时读取新行动者已播放的生命状态，退场复用时清空。回归见 `BattleUnitPresentationIntegrationTests.Injury` 前缀用例。

`DungeonBossHud` 读取同一受击进度，以 `DungeonWaveArt.healthTrail` 保留橙红上沿。首领条按二十等分显示，四分点使用长刻度。以命中为第 0 帧，60 帧每秒时首领第 30 帧开始回收，英雄第 31 帧开始回收。暂停和倍速跟随动作时间。首领属性使用公共编队的无环图，更新已有配置可单独执行 `DungeonWaveAuthor.InstallBossElements`。竞技场双方总血条由 `BattleOnlineHud.TeamBar` 独立显示。

`Res/Configs/UnitPresentation.asset`集中锚点、刻度、非命中数值过渡和死亡资源配置。`Tools/战斗场景/更新血条与死亡资源引用`保留作者布局，`ImportDeathEffects.py --check`核对源依赖。死亡开场预备、末击黑化并淡出，原烟雾碎片到期释放；暂停、复活和重开不污染其他实例。Core shader/挂点接口需要新母包，不改变服务器规则。

## S1 镜头与 S3 目标恢复（2026-11-13）

拉斯/安洁莉卡S1缺省time的CAM/ZOOM继承jump→landing事件窗口，保留各自原倍率、偏移和曲线。拉斯S3起手离屏布局在目标群镜头切入时恢复接受目标，旁观者继续隐藏；梅赛德丝有限布局的目标保持显示。View按当前骨架Renderer联动血条/等级/状态，死亡与布局复位互不覆盖。每个HIT、两朝向、中断和重开回归及证据范围见[本次交付](../../../../Docs/Delivery/CamerVisibiliFixAC9C.md)。

信息条投影使用根Canvas局部坐标与相对比例，避免ScreenSpaceCamera在Render阶段更新位姿后重复移动/缩放血条。验收检查Camera.Render后的同帧挂点，不只检查渲染前RectTransform；无逐单位Canvas强制重建。

## 十人阵容

双方各四个站位使用同一个 BattleActor 预制体。退出 Play，在场景里选中站位下的实例并修改 `Hero Id`，再运行场景。模型、技能图、头像和音频引用由配表与导入清单生成，`Tools/战斗场景/更新角色资源引用` 可更新现有场景的引用。主动技能按权威流程提交，被动槽按配表触发。十人名单、使用方式、源差异和回归见[十名角色接入](../../../../Docs/Delivery/TenHeroRoster.md)。

技能、头顶状态与行动条长按共用 Common 弹板。折叠行动条时只更新可见头像和进度，展开时刷新详情行。技能和效果卡的字体、底板及分区按原始 CSB，详见 [录屏和素材对照](../../../../Docs/Delivery/BattleInspectionUi.md)。梅赛德丝 S3 立绘及入回合的 Spine 扬尘事件分别见 [立绘](../../../../Docs/Delivery/MercedesS3Cutin.md) 和 [交接帧报告](../../../../Docs/Delivery/BattleTurnHandoff.md)。

行动顺序展开底板由模拟战、爬塔竞技场共用。原始 `wnd/inbattle_order_detail.csb` 的 `bg_glow` 将 20×113 的 `_grow_s_white` 旋转 90°，颜色为 RGB(23,29,35)。九宫格中心在原图左上坐标 (6,32)，宽 8、高 7，对应 Unity 的左、下、右、上边距 (6,74,6,32)。Linear 项目内对这张小图的透明通道使用与玩家资料页相同的暗面遮盖率转换，保留原色和渐变位置。原角色录像 `s3-readiness.png` 与同场收起帧 `full-field.png`（2608×1200）中，将固定背景区域两帧对照，横坐标 550、950、1350、1750、1950 附近的遮盖率中位数约为 89%、88%、68%、12%、0%。验收可在设置 `ASTRAL_BATTLE_CAPTURE_DIR` 后运行 `PlayableBattleCommitsOnlyAfterTargetAndPlaysSkill`，对比其收起与渐显完成后两张图。

2026-11-29 实测 `.artifacts/r55-verification/battle/battle-readiness-closed.png` 与 `battle-readiness-details.png`。在按高度等比折算的原片横坐标 950、1350、1750、1950，取 y=60 至 310、宽 21 像素色带，按 RGB(23,29,35) 求展开前后的遮盖率中位数，原片约 88%、71%、14%、0%，这轮 Unity 1920×1080 实拍约 89%、73%、15%、0%。源 PNG 与 CSB 通过 `Tools/BattleScene/ImportReadinessHud.py --check` 核对。

长按浮层的世界坐标由角色状态条重投影后传给 Common Binder。独立 Buff 卡在触发图标右上并跟随移动，技能关联效果卡按主框可见边缘对齐。原版帧的测量值与边距见 [长按对照](../../../../Docs/Delivery/BattleInspectionUi.md#长按浮层位置和透明度复核)。

## 状态规则与客户端反馈

- 本地手动点选、双击代选、自动行动都读取共享战斗的合法目标规则。挑衅只在来源仍存活时触发自动普攻，强制动作期间隐藏技能与燃魂组。原版挑衅图标使用可复跑的 ImportStatusHud.py 导入并登记来源。
- 状态应用、抵抗及回合变化都从已接受的战斗事件排入演出。状态回合数在当前动作的末段命中后更新，行动交接再按权威快照校对。共享规则保持纯 C#，HUD 不计算概率、不写战斗状态。
- 免疫、效果抵抗与禁疗按权威拒绝原因分别显示，未命中沿用命中反馈，随机未触发保持安静。潜行使用既有骨骼透明度参数，死亡开始前归还该参数；0.55 的透明度和状态粒子范围尚需原作画面对照。
- 维德瑞的攻击型被动使用对应源演出与技能图标，等待前一动作反馈后播放并延续组合计数。被动技能槽保持不可点，存在冷却时仍可查看遮罩与回合数。

技能编辑入口为 **Tools → 战斗场景 → 技能演出编辑器**。轨道与视口复用战斗播放器，并显示模型时间轴附带的特效、震动和命名事件。拖动节点时按 Cut-in 暂停区间换算回源时间。保存的节点覆盖随场景资源发布。见[操作说明](../../../../Docs/Development/BattSkiTimeliEdi41F1.md)和[前十名演出基线](../../../../Docs/Delivery/SkiPresentatiFiTAD33.md)。

第 11 名杰拉图 c1010 的场景引用包含三个技能图及递归特效依赖。更新角色资源引用只重建目录，不修改作者已设的八个站位。

卡琳 c1011 已接入角色内容；三技能、音频及已知缺项见[角色扩充手册](../../../../Docs/Development/BattlRostExpansi6365.md)。

卡琳「拔刀：一闪」在 0–2 阶觉醒时依然在暴击后尝试施加一回合防御力降低。自 3 阶起暴击另授额外回合，破防被抵抗时仍授予。长按说明和自动选技均读取当前单位快照的实例觉醒数，缺失该字段的旧录像使用未觉醒说明。服务端门槛定向测试 13/13 通过。[原始文案](../../../../Config/BattleText/OriginalZhs.json) · [定向测试](../../../../.artifacts/DecFinish/BattleKarin.trx)

戴丝蒂娜三觉后的群体复活仍由战斗内核判定。客户端收到每个 `UnitRevived` 后恢复对应角色模型、生命与行动条，保留现有复活文字。联机觉醒信息回归见 `BattleInspectionContentTests`，双人阵亡退场后回场见 `BattleUnitPresentationIntegrationTests`。

萝菲 c1019 已接入三张演出图及原版日语。新增原版 voc3 银行，战斗按阵容选择；裂伤有效生命独立于基础面板。规则、表现诊断与音频来源见[角色扩充手册](../../../../Docs/Development/BattlRostExpansi6365.md)。

## 角色预制与回合反馈（2026-11-14）

- 八个站位继承同一个 [BattleActor.prefab](Res/Prefab/BattleActor.prefab)。预制根下的 Shadow 管理共用阴影；StatusTemplate 管理头顶框、血条、等级、护盾填充和 Buff 挂点，预制组件引用共用 UnitPresentation，其中包含护盾与无敌光晕。角色 ID 仍在站位实例上配置。
- 战斗把头顶模板复制到 BattleHud 的 Unit Status/阵营/站位，沿用骨骼跟随投影与长按。场景共用一个 Canvas；光晕跟随身体，阴影走地面路径。重开释放旧状态条与粒子，再建立八个实例。
- 取消燃魂保留刚才选中的技能，可直接点目标普通施放。己方燃魂在权威指令确认扣费时，于减少的整魂槽原位播放 hud_soul_consume；准备、取消和魂力收入不触发消散。
- 近身 MOVE 根据角色地面尺寸拉开距离并限制过度前冲，保留源时点。实际显示新回合时尝试一次该角色的日语 b_idle_ready 事件，刷新与暂停继续不重复触发。梅赛德丝尘土事件仍由骨骼触发。

操作与验证见[本轮验收](../../../../Docs/Delivery/BattleActorBurn.md)。

## 技能演出编辑器交互修订（2026-11-14）

隔离预览只向 Unity 原生场景管理器查找内部接口，项目命名适配类仅用于公开路径操作。角色及共享特效由预览自己的分包生命周期持有，不借用运行中战斗的资源所有者。使用入口见[技能演出编辑器](../../../../Docs/Development/BattSkiTimeliEdi41F1.md)。

技能列表、预览与参数区分栏可调，底部时间轴独占整行；播放/暂停、逐帧、循环、声音和速度统一位于轴上方。F聚焦、A看全、C定位播放头；选中节点在回退重建、重播和循环后保持关联。编辑器区分主演出与完整余辉范围；原始粒子多组颜色渐变分别解析，不再因第二组从0开始而丢弃发射器。操作、实测与边界见[技能演出编辑器](../../../../Docs/Development/BattSkiTimeliEdi41F1.md)及[本轮验收](../../../../Docs/Delivery/TimelineUsability.md)。


### 被动技能、状态说明与受击反馈

底部技能栏和行动条详情使用同一被动判定。被动使用原生切角框与图标，只有进入冷却才显示对应的黑色遮罩，长按可查详情。当前 50 名角色默认为六星六觉醒，技能强化档仍是 +0。技能、燃魂和状态正文来自与本机原始素材同版本的官方简中资源；已知差异以单独的项目说明记录。

红色血条以视觉回合开始时的生命为上边缘。每次实际受击推进绿色血条并闪亮红段。最后一次命中后，所有当回合受击角色的红段开始缓收，群攻、夹攻、追击和反击沿用同一回合边界。行动条对应头像随命中短暂闪动，行序与站位不受影响。

第 21–30 名接入后场景目录达到 30 人。复活与新增状态通过权威事件更新角色、血条及行动条；燃魂独立演出和额外攻击仍走同一动作播放器。 [第 21–30 名角色验收](../../../../Docs/Delivery/Roster2130.md)

## 在线决斗场入场与队伍 HUD（2026-11-15）

在线入口通过 `BattleOnlinePlayers` 传入对局双方的显示名、头像 ID 和已分类的头像 Sprite；头像由大厅持有到叠加战斗场景退出。无资料时使用本地化的阵营称呼，不填入虚构玩家。离线场景继续使用原有波次 HUD。

`BattleOnlineHud` 在战斗安全区上缘展示双方头像、名称、分段总生命条和原版 VS。生命聚合当前实际呈现的单位生命，随受击演出更新；回合文字与原版红／蓝计时环只在权威决策窗口显示，入场、动作播放、断线和结束时隐藏。双方演出完成通过会话 ready 接口同步，服务器保存期限并处理超时合法默认动作，客户端只投影剩余秒数。服务版本不支持计时时显示明确错误并停止输入。该图层不接收射线，不改变鼠标和触摸命中。协议、等待上限和验收见[在线计时记录](../../../../Docs/Delivery/OnlineTurnClock.md)。

联机参与者的对手魂量在右头像旁显示为八格。以 `pvplive_global_hp.csb` 中 `n_gauge_right/n_soul_burn` 为依据，使用 `game_hud_soul_dot` 和已有的原版 `soul_01` 动画，满十点亮一格，从右向左。P2 8:12 的右头像旁可见一格，13:41 对手魂燃时扣除当次消耗，13:44 的头像火环另由权威魂燃动作控制。本机魂量继续显示在底栏。队伍镜像解析、战斗快照恢复、魂量事件和魂燃预扣沿用权威服务端数据。

入场标题在 IGNITION 下方显示金色竞技场与白色决斗场，入场结束释放标题，队伍 HUD 持续显示。独立图层避免被普通 HUD 的入场淡出一同隐藏，退出战斗恢复原波次与速度按钮布局。

素材入口为 `Tools/BattleScene/ImportOnlineHud.py`；`--check` 验证 15 张来源 PNG 逐字节一致及 10 张原版 `score.fnt` 位图数字按字框裁切，`Res/Online/AstralOathOnlineHud/Source.json` 记录每张文件与 `wnd/pvplive_global_hp.csb` 布局证据的 SHA-256。CSB 仅作布局依据，不进入运行时。联机 HUD 与入场演出由签名资源包地址 battle/online-transition 持有，联机预加载阶段一次取得。Unity 编译与 16:9、21:9 实帧截图分别验收；资源校验不能替代视觉对照。

联机转场配置和战斗场景由当前 Foundation YooAsset 包在热更新程序集加载后读取。选位确认后先加载关门素材，再增量加载场景；退出时卸载该场景，释放转场资源句柄并恢复主页。Windows 安装包验收见[模拟战选禁与入场](../../../../Docs/Development/ArenaDraft.md)。

联机入场改用原包 `effect/eff_pvp_intro.cfx` 指定的 `eff_pvp_outro_draw / ignition`。源轨包含白色衬线字、半透明横条和红光柱，时长 1.8667 秒；原火焰粒子不再由联机入场引用。进入在线场景时以本机视角区分阵营。我方留在站位上播放原版 `effect/encounter_01.cfx` 的白色星芒和红色感叹号，对方按入场顺序从镜头右侧沿地面跑进各自站位，停止后按足底位置播放原版 `effect/dust_landing.scsp` 的浅色尘团，保留源网格变形、配色和约 0.567 秒时长。头顶等级和生命值从入场开始跟随角色。最后一名对手入位后镜头才平滑推近，镜头完成和 IGNITION 播放结束后才开放权威战斗输入。素材通过 `Tools/BattleScene/ImportOnlineArrival.py --check` 核对，来源及哈希见 `Res/Online/AstraOaBattArriv8916/Source.json`。局内权威倒计时用源位图数字，保持原字距，并把整组数字的可见像素边界居中对齐回合环；回合环仍按己／敌方着色。队伍顶栏恢复 `pvplive_global_hp.csb` 的 `_grow` 半透明底和通用昵称微投影，仅显示实际可取得的玩家资料与本机请求延迟。

技能预览工具支持 preview.slime 目标。召唤预览录制固定使用冰皮肤及原版 slime 骨骼、图集和纹理，保留伊赛丽亚 S3 的单体目标数与命中时间。

## 第 31–40 名英雄

场景角色目录扩至泰温。法济斯的普通被动图与反击图分别预加载并按权威事件选择。固定分辨率回放时使用输出画幅布局舞台，分别保存命中、立绘与归位帧。局部倍速和镜头骨骼的验收见[演出规范](../../../../Docs/Development/BattSouPresentatABF0.md#逐角色的帧与镜头验收)。[第 31–40 名角色与实测记录](../../../../Docs/Delivery/Roster3140.md)

## 第 41–50 名英雄

洛曼至济纽亚的十人可在 BattleScene 布阵。肯恩起手有 40 斗志，大招需 80。普通 S1 和魄力 S1 按状态匹配各自表现图，均随角色预热。济纽亚的 S2「A计划」调用带立绘的第三号图，S3 与追加攻击调用四次命中的第二号图。编辑器按权威地址标注槽位和状态变体。克萝爱的两段立绘各自停表并抓取中段。十人的正常回合 HUD、逐图回放、公开录像定位和画面复核见[本批实战记录](../../../../Docs/Delivery/Ros4150Presentat602F.md)。
## 第 51–60 名英雄

战斗阵容从修尼尔扩至菲奥雷托。塔玛林尔按 S3 的 MODEL_BODY 节点换用偶像骨架，偶像 S1、S2 读取各自模型时间轴、按钮图标和长按说明。露娜 S1 的三个档位和克劳乌 S3 燃魂图均随入场预热；克劳乌两图均有三次独立的立绘停表。开场冷却、真实变身回合、原图采样和归位见[本批实战记录](../../../../Docs/Delivery/Ros5160PresentatF1CA.md)。

## 第 61–70 名英雄

实战横幅通过权威追加事件选择隐藏技能的原名。卡瓦朱 S1 触发「火焰之息」时保留火焰强击图标；S2 被动「咬牙切齿」保留自己的技能名与图标。两者使用同一演出图，可在 PlayMode 的 `CeriseKhawazuAndVivianDispatchTheirAcceptedFollowUpGraphs` 分别复现。 [效果复核](../../../../Docs/Delivery/Roste6170EffeAudE8E0.md)

洁若米亚、赛瑞丝、卡瓦娜和尤贝乌斯的单受术者 CAM 2 跟随实际受术者。杰诺 S3 从目标自身骨架播放腾空动作首遍；受术者的姿势、队形节点和镜头分别推进。 [实录对照与回归](../../../../Docs/Delivery/Ros6170PresentatE240.md)

迪埃妮至薇薇安进入同一布阵和演出入口。十人共 29 张源图，杰诺 S2 为无图被动。赛瑞丝的蓝束使用受术队形的位移轨，卡瓦朱的净化与追加通过各自权威动作调用同一张 S2 图。迪埃妮和杰诺的三种新状态在血条及详情共用原图，璐璐卡的隐藏攻击成长保留在权威快照。普通形态视频、实战帧及回归结果见[本批镜头记录](../../../../Docs/Delivery/Ros6170PresentatE240.md)。

### 冻伤的施加特效

状态 239 的新施加事件按战斗命中时间播放一次 `deb_freezing.cfx`。冰晶绑定受击者的 `target` 骨，使用源偏移 -10/+30、排序 +30 和 1.8333 秒的 Spine 动画；动画结束、角色退场或表现销毁时释放。重连只从快照恢复冻伤图标。原件的只读导入由 `Tools/BattleScene/ImporBattlStEffeD397.py --effect frostbite` 复现。状态 153、244 的原始记录分别指向 `stse_penres_up.cfx`、`stse_rupture.cfx`，r4262 固定文件清单未收录这两份特效，当前展示已验证的 HUD 图标和状态反馈。 [资源和验证记录](../../../../Docs/Delivery/Roster6170Assets.md)

### 伊赛丽亚三技能

「盛开」开场按源 `BGSHOW` 指令在 200 毫秒内淡出关卡。带时长的背景指令从当前亮度过渡，没有时长则即时切换。终结段按命名效果对象的位移与缩放驱动整套剑阵，反打镜头同时框定剑阵与受击者，回到战场后恢复队形和镜头。技能专项覆盖开场像素、六剑亮部、两侧藤蔓、两方施放和返场。[原片逐帧复查](../../../../Docs/Delivery/IseriaS3R24.md)

### 在线结算返回

完成战斗入场后选禁界面即隐藏。结算返回时，战斗场景保留到竞技场导航查清当前房间。服务端仍返回房间时恢复房间页，成员关系已结束则显示竞技场大厅。目的页选定后才恢复起始场景的 Canvas、摄像机和输入。角色试用按其原入口恢复。

`BattleReturnNavigationTests` 通过两个真实 additive 场景延迟房间响应，逐帧检查主客双方返回时旧选禁不可见，并检查最后激活的场景。`ArenaDraftOnlineTests.HomeAndAuthenticatedOpponentDraftAndLoadBattle` 在真实双人对局的退出通知和画布渲染时采样。`HomeStartupPreparationTests.ClosingTheReturnedDirectoryWhileItsRoomReadIsPendingIsANormalExit` 覆盖在实际 HTTP 请求期间关闭大厅。

回到原房时恢复选禁轮询，记录本次登录刚刚退出的选禁 ID，新局 ID 可正常进入。若当前房间返回 204，大厅接管画面，用户可以在列表返回前退出大厅。

`BattleReturnReopensTheOriginalRoomWithoutLeavingOrReplayingDraft` 通过主页入口和真实房间 Binder 验证零次主动离房、旧局跳过和新局可进入。`ReturnedDirectoryCanCloseWhileTheRoomListIsStillLoading` 验证返回已完成时大厅可退。

公共频道的只读英雄资料复用了 BattleInspectionContent 的技能说明、灵魂燃烧、强化条目及关联效果查询。Editor 使用战斗配表与同一查询生成 HomeHeroArt，不在运行时依赖 BattleScene。

BattleInspectionContent.SkillAuxiliaryEffects 按技能效果顺序取出全部关联状态与夹攻，按效果 ID 去重。战斗长按与公开资料页均交给 Common 的 InfoPanelBinder.ShowSkill，右侧每项单独一张 SkillEffectPanel。技能强化说明读取开战时该实例的 SkillRanks。已习得的档位点亮，剩余数字和说明置灰。缺失档位的旧录像按未强化显示。战力计算仍沿用 CombatPowerCalculator 的已实现系数。

2026-12-06 现有额外回合操作及额外回合魂燃在长按时共用 `SkillEffectPanel` 的金棕色机制卡，原技能和魂燃说明继续分别写明条件。原始简中 `pack-15-r4262` 的 `stic_addturn_skeffnm` / `stic_addturn_de` 为「额外回合」「令目标可以再行动一次。」由官方文本导入器和 Luban 生成两条文案快照。2026-12-05 录屏 02:53–04:36 查看了普通形态迪埃妮训练的状态与魂燃说明，未出现同状态的额外回合卡，采用既有机制卡色，未确认原卡的精确颜色。定向说明查询修前 2/6、修后 6/6，Unity EditMode 同样通过 6 项，覆盖直接、条件、概率及魂燃四种授予和两个无关技能。原片采样在 `.artifacts/TieriaFormation/SkillOriginal01.jpg` 至 `SkillOriginal04.jpg`，修前后回执在 `.artifacts/SkillExtraTurn/{Red,Green}.log`。[Unity EditMode 结果](../../../../.artifacts/DecReview/UnityEdit/Results.xml)

### 竞技场入场纹理内存调查（2026-12-03，基础绿灯通过，重复驻留待验证）

脱敏 PriorEditor.log 记录 311 个不同纹理分配失败（8007000e）及 311 次对应资源视图失败（80070057），与 EventSystem 输入问题分开处理。旧生成器把全部 70 角色、217 技能图及 2,293 项技能资源写成场景强引用；修改前源场景直接 2,837 PNG，按原尺寸 RGBA8 单层计 7,122,410,632 B。该数值不是实际显存或进程峰值。在线预载先打开场景，再按双方 ID 预热 CPU 模型，因此后者不能阻止全部强引用提前装载。

候选方案采用字符串轻索引和每角色完整资源包，仍支持 70 角色和全部形态、图、切入原帧；通用状态/命中反馈另归同场共享包。BattleOnlineLaunch 显式向 Host 注入该场 IAssetService 与 BindingScope，历史回放使用其 archive provider，禁止从全局 current 或 Editor 资源回退。每场、每包独立 scope；重复预热去重，最终权威名单释放被 ban 的包，关闭、取消和失败释放本场资产。相同 source 仅在完整资源身份相同时合并，冲突明确失败。Editor 直接打开场景的离线入口保留每 Host 的显式 AssetDatabase 适配器和可等待、可取消的预览任务，不用于在线/历史回放。

Root 实际 RosterRed/EditMode.xml 的 14 个失败须分类：只有 RuntimeHost 1 例与 BattleRosterDeps 5 例是有效行为 RED；另 8 例 async Task 测试被 Unity NUnit 标成 NotRunnable（non-void return value），并未执行断言。原先将其统称 14 例有效 RED 不准确，现予更正。同批按钮基础 4 例通过，零 skip。更早的 ThrowsAsync/CatchAsync 编译错误也不算行为 RED，Root 已改用 await RejectsAsync helper。

最初 RosterGreen/EditMode.xml 也只有 6 个可运行测试通过，另 8 个 NotRunnable，不能称全绿。改成 UnityTest IEnumerator wrapper 后，Root 在隔离旧 f116 host/launch、移走新 RosterAssets 的 CoroutineRed/EditMode.xml 中独立补出 9/9 Runnable 行为失败、零 skip；Restored.json 四文件 before/after SHA 全部相同。该跑次与最初的无效 async Task 结果分开保留。最新 .artifacts/anchor-review/RosterGreen/EditMode.xml 实际 23/23 通过（Roster 9、Deps 5、Cache 7、卡 2），PlayMode.xml 实际 5/5，包括真实瘦身场景八 actor/HUD 与输入验证；这仍不是网络竞技场重复驻留/Native 内存通过。

轻索引、场内租约、Editor 离线适配器与字段级生成器已实现。Root 已按 Adopted.json 严格审查后采用到 Main：仅 Host 5 字段与 8 prefab 的 32 个模型 override，其他用户场景文本、其他 collector 组相同，输入 214042781 禁用保持；全部既有 GUID 保留。实际网络入口、全技能与首次/重复/换队内存仍待 Root，未声称崩溃已修复。后续必须复测真实入场/全技能演出/退出重开、历史 provider 及实际内存；不以降低品质、删除演出、限制开发英雄或改 OS 配置处理。详细 API、生成与 collector 接入、源规模和待验边界见 [RosterPlan](../../../../.artifacts/arena-editor-crash/RosterPlan.md) 与 [SceneDeps](../../../../.artifacts/arena-editor-crash/SceneDeps.json)。

战斗内按住技能和状态图标复用热更 `InspectionPanel`，继续使用通用技能说明与关联效果预制。抬手或移出时开始淡出并禁用提示交互；长按释放不会触发施放。

12 月 1 日复查 MVP 徽记。原版 `result_stat_item.csb` 的 `n_mvp/_small_white` 是 84×49、缩放 0.49 的九切图片，纹理为 `_btn_small_white.png`，与项目 PNG 的 SHA-256 完全相同。R58 的整图拉伸使角部接近椭圆，现使用原有 `BattleResultColumn.prefab` 的 Sliced Image。标签位置取原坐标（−1，+1），九切模式及倍率由 `BattleResultTests` 检查。[05:04.5 原版与 R58 原尺寸局部](../../../../.artifacts/r59-avatar/mvp/from-original-and-r58.png)


Root 已在 BattleHudPreview.OnEnable 接入 BattleOnlineLaunch.EnableSceneInput，场景输入组件 214042781 保持 disabled；仅在主页输入停用后启用战斗输入。BattleInputTests 的双 synthetic scene 真实 PlayMode 1/1 通过（anchor-review/Red/PlayMode.xml 同批另一个锚点失败，不把总批次称全绿）。真实竞技场入场尚待本轮资源生成后一起验证。本轮生成器不写该输入组件，也不改布局、站位、朝向、阴影或其他演出字段。

资源接口为 BindRosterAssets(assets,lifetime)、StartPreviewAsync(assets,token)；后者可等待、可取消，旧 StartBattle 仅拥有并观察该任务的异常。普通 Editor 直开场景按每 Host 的显式 AssetDatabase 适配器加载，不会覆盖已绑定的在线/历史 provider；Player 离线预览必须明确提供包服务。Draft 预热仅提前加载包，模型 CPU 解析改在权威名单后执行，避免被 ban 的资源释放后旧 CPU 任务仍持纹理；尚未测量这项取舍对门关闭时长的影响。最终场次合并公共与英雄资源，ActionFeedback 旧 AppendTo 覆盖的 source 使用 Shared 的原权威 GUID；不同导入身份不静默互相覆盖。

Root 在隔离镜像运行 AstralOath.Client.BattleScene.Editor.BattleSceneBuilder.InstallRosterAssets；它不打开场景，也不加载英雄完整包，只按 GUID 写 70 hero 包、Shared 与轻索引，按字段清空 Host 原四数组及 actor 模型源引用，输出 .artifacts/arena-editor-crash/RosterGenerate.json 的前后 SHA/组件字段清单。Root 在 BattleOnlineLaunch.StageSceneAsync 取 Host 后注入 host.BindRosterAssets(assets,scope)，并在 ArenaUiBuilder.ConfigureCollectors 的 HelpImageRule.Configure(package) 后调用 BattleRosterCollect.Configure(package)。72 个入口独立收集，生成组只改自有 BattleRoster。旧序列化数组字段保留以支持既有 collector 单图测试，保存场景必须为空；真正卸掉依赖由生成 YAML 和 AssetDatabase.GetDependencies 验证，不能仅凭 C# 字段判断。


纯文本字段夹具另核出当前场景 8 个 nested BattleActor prefab 的 32 个模型 override；精确匹配 prefab GUID 和组件 fileID 后清理，未触其他 override。FieldPatchCheck.json 记录 Host＋8 prefab 的 9 块、其余文本与 disabled 输入块不变。它是源文本夹具结果，不是已运行 Unity 的生成收据。实际生成后的字段和依赖仍须 Root 对照 RosterGenerate.json/AssetDatabase 结果确认。历史不可变版本若缺轻索引及 pack 地址不会用 current/Editor 补齐，本次内存组织仅适用于包含该合同的新签名内容；旧归档边界不因此宣称修复。旧独立 Mono 性能诊断若直接启动此场景，也需明确注入 provider，未改该 Root-owned 工具，不能把本次编译检查当其运行验收。


本轮只读复核另见 [Review](../../../../.artifacts/arena-editor-crash/Review/Review.md)。当前生成器虽会回读 71 个已有输出而不会在普通第二次生成时直接变空，但清洁重建不能把这些输出当权威输入：19 个非 Skeleton source、共 34 行现为 false/0，而缺 outputs 会退到 true/.01；原 Collect 非 Skeleton 未显式写这两个字段，未证实是手工配置。全部 419 个 sprite 已只读核为可从 catalog/命名表/源目录恢复。另 70 个新资源 m_Name=cNNNN 与 Pascal 文件名不符，待 source policy/命名合同测试取得 RED 后再修 Editor 源并重生；不动现有 meta GUID。

Editor 在线实际是 YooAssetService 的 EditorSimulate → VirtualBundleLoadAssetOperation → AssetDatabase，离线 adapter 也用 AssetDatabase；VirtualBundleResult.UnloadBundleFile 为空，场景卸载和 handle 释放都不能当 Texture 实测回收。代码尚无每次战斗退出的 Unity unused-assets pass。现阶段只证明避免入场强载全 70 人，首次/重复/不同名单/退出后重进的 Texture、进程和 GPU 峰值尚未测；不能只凭 managed 引用已清而宣称有界。仅建议 Root 在明确场次退出边界做包级 unused 后再做有所有权的 Resources.UnloadUnusedAssets A/B 测量，不逐张 UnloadAsset 伤其他 lease；native operation 开始后不能用 caller cancellation 假称已中止。

新增 RosterBuildTests 两例与 BattleStageTests 一例仅通过独立 SDK 编译，尚待 Root 真正 Unity RED：前两例约束纯源计划和 m_Name；后一例覆盖场景已加载后 Bind 抛错仍由 handle 卸载一次。Stage 源由 Root 修，运行时代码本轮只读保持冻结。Yoo 取消已在加载中的零引用 provider 可能错过完成后的第二次回收，已给隔离 tiny fixture 与 SDK 2.3.19 现有 API 的独立复现方案；未改 AOT 或第三方，也未执行全局 unused。


纯源重建修订（本轮源码待 Root 重生）：RosterBuildTests 在 filter-anchor-review/Red/EditMode.xml 实际 2/2 Runnable 失败、0 skip 后，已新增同模块 Editor 的 BattleRosterPolicy。新 YAML builder、原 Collect/SetSkeleton 与 ActionFeedback 的数据选择共用该 policy；BuildPlan 显式接收文本/GUID/文件 readers，不读场景、BattleRoster index 或已生成包，按权威 catalog/descriptor/CFX source/公共 HUD 规则重建 72 文档。场景只供允许的字段级裁剪，不反哺资源数据；m_Name 用 Pascal 文件 stem，heroId/address 不改；原 meta GUID 保留。

PMA/scale 初始化明确为：Skeleton 原 descriptor、ActionFeedback 原 true/.01、其他类型原 Collect 的 fresh false/0，避免复用 SerializedProperty 槽继承骨骼参数。原 19 source/34 行 false/0 全部保留，不称手工配置。独立 SDK 内存计划比较首代后，另 1069 个非 Skeleton source、1436 行从继承 true/.01 规范为 false/0；70 个名称修正，模型/形态/图、全部资源 GUID/帧顺序、shader、419 sprite 和 index 的意外语义差异 0。反序目录枚举构造的 72 文档字节相同。这不是 Unity 生成/视觉通过。具体逐行差异和实际 texture/particle/cutin 混合路径核对见 [Policy](../../../../.artifacts/arena-editor-crash/Review/Policy.md) 与 [Delta](../../../../.artifacts/arena-editor-crash/Review/PolicyCheck/Delta.json)；PMA 字段的实际读取均追到 scsp 构造/接触计算，粒子使用独立 constructor 参数与原 JSON blend，CUTIN 使用原 document/pages/blackCurtainShader，仍需 Root 的代表技能与原片/首代同条件实拍验证，不能以 policy 数据测试代替。

该修订只通过独立 Editor SDK 编译与纯数据检查，未生成/覆盖任何 Main 或 Mirror 的资源/场景/collector。Root 后续统一重生、同源第二次与清洁源幂等、首代语义对比、两项合同/旧 14/原 Collect 回归及实际入口。运行时资产回收/Yoo/GC 保持冻结。Root 拥有的 Stage 失败 handle 修复已另取得 StageRed 2 败→StageGreen 3 过（含正常预载邻居），不是本 policy 的绿灯。

后续实际政策验收已补齐：Root 的 `.artifacts/arena-editor-crash/PolicyGreen/EditMode.xml` 为 22/22、零 skip（RosterBuild 2、Roster 9、Deps 5、Badge/Back 6）；SecondGeneration.json 的 145 个文档及 meta 全部 before/after 字节相同。PolicyGreen/Adopted.json 已按严格语义审计采用新命名/1436 行非 Skeleton 初始化修订，全部其他字段、骨骼参数、场景/index/collector 保持。以上替代上一段“待重生”的当时状态，仍不等于重复纹理驻留或实际技能画面通过。

新增独立 `YooBattleLife` 两项 PlayMode 测量测试，源冻结与命令见 [YooLifeSource/Plan](../../../../.artifacts/arena-editor-crash/YooLifeSource/Plan.md) 和 [YooLifeReady](../../../../.artifacts/arena-editor-crash/YooLifeReady.json)。第一项用真实 Yoo EditorSimulate 的 60 帧参数证明加载中取消→迟到完成时序，再做自有 package unused 正控并保留旁活 TextAsset；第二项走真实 staged scene/显式 Yoo provider 的 A/A/B/B 四场，每队四个唯一英雄，记录 provider/handle/loader/共享模型缓存、Texture 对象 ID/native size 与进程读数。测试不改运行时，不加全局 GC，不把离线 local match 称真实网络竞技场。当前只有隔离 SDK 编译 exit0，Unity RED/结果尚待 Root；即使租约断言通过，也必须另读驻留样本，nativeTexture bytes 不是 VRAM，不能宣称 Editor 开战崩溃已修复。

后续真实 YooActual 测量已更新上述当时状态：Cancel 有效 RED→CancelGreen 1/1；Repeat 1/1 仅证明四场 provider/loader 回 1、scene/cache 为 0，Texture 仍从 310 张/900,293,245 B 累至 446 张/1,599,111,301 B。process 两项 0 读数不可用，不解释为零内存。ParentCloseRed 实际 1 fail；TextureRed2 在精确保留 TMP MaterialReferenceManager 的 BattleHpDigits/Epic7Num0 atlas 后，正控其余纹理 0、正常退出仍留 309 张，取得有效 1 fail。较早 TextureRed 因共享 atlas 使正控未全零而失败，独立保留，不混称正常退出断言已运行。

2026-12-03 资源收尾现行实现：可选 Core `IAssetCleanup.CleanupAsync()` 由 provider 拥有，Yoo 监听 archive 自身及父 runtime 关闭，asset caller 取消仍立即 release。场次正常退出先成功卸载 scene，再 Dispose/等待 Preparation、清其 Assets/scene 任务结果和 active/pending 静态引用，最后显式收尾；失败卸载保留原 handle/Preparation，收尾失败保留 owner 供 Exit/Shutdown 重试并阻止新场。pending draft 取消也在完整释放后收尾；失败入场的 gate 在 finally Dispose 后才执行已排队收尾。加载中取消、且尚未返回业务的成功 scene 若自动回滚卸载失败，则由 Yoo provider 保留原句柄与失败任务；同句柄进行中的回滚单飞，后续显式 cleanup 先重试成功，才继续等晚到 asset 取消清理及执行自有 package unused。仅实际 EditorSimulate 额外执行一次并等待 Unity native unused；Editor Offline/ReplayArchive 与 Player 的显式 cleanup 不调用这条全局原生回收，不引每帧 GC 或逐图 UnloadAsset。

新 load/scene 统一等待 provider 的 singleflight cleanup。新 scene 因待回滚句柄自行发起 cleanup 时也走同一可取消等待门禁：自身 token/20 秒 deadline 只停止 caller 等待，底层回滚及已开始的 native unused 仍由 provider 保留并等待，不能丢弃或重叠发起。SDK 入口前及异步等待后均核对自身/父 runtime 生命周期；SDK unused 等待超时保留 operation 供明确重试。

实际证据已更新最初 [CleanupReady](../../../../.artifacts/arena-editor-crash/CleanupReady.json) 的“待 Unity”状态：[CleanupGreen](../../../../.artifacts/arena-editor-crash/CleanupGreen/PlayMode.xml) 7/7、[RollbackGreen](../../../../.artifacts/arena-editor-crash/RollbackGreen/PlayMode.xml) 10/10，最终 [GateReview/Green](../../../../.artifacts/arena-editor-crash/GateReview/Green/PlayMode.xml) 为联合 12/12、0 skip，不重复相加。原四项 YooBattleLife、两项 BattleStageTests、一项 YooCleanupTests 与五项 YooRollbackTests 全部包含在最终12例中；ParentCloseCore/TextureCore 断言保留。A/A/B/B 实际退出样本 provider/loader 回1、scene/cache为0，每次仅保留TMP共享 atlas 127688 B；该纹理 native size 不是VRAM。新增门禁两例 [GateReview/Red](../../../../.artifacts/arena-editor-crash/GateReview/Red/PlayMode.xml) 先有效失败2/2，修后分别证实 caller 取消时底层回滚仍pending，以及cleanup初始yield期间父关闭后不再进入SDK。[Implementation](../../../../.artifacts/arena-editor-crash/GateReview/Implementation.json) 固定最终源/测试SHA，[最终独立复审](../../../../.artifacts/arena-editor-crash/Review/FollowupFixed.md) 未发现本次修复新增P1/P2。

上述回滚失败与pending边界使用真实夹具场景加 ILoadedScene 装饰器/helper seam，未强制注入真实Yoo/native卸载失败；父关闭archive测试使用未初始化child，未覆盖完整历史native归档负载。YooLifeProbe.Cycle 为真实staged scene/显式Yoo provider加local match，未替代完整HTTP竞技场LoadCore/Exit入口。直接独立BattlePreviewAssets换队/退出、普通Main Editor实际竞技场/代表技能/连续音画、Native、新母包及分发均未验收，本轮不能声称Editor开战崩溃或全部玩法还原已通过；Core/Bootstrap AOT修订仍须新母包。

## 国际服缺失名单首批十人

本批接入10名英雄，战斗目录80人、240技能槽，资源按实际入场队伍加载。规则版本18，攻击前的 `HealthSpent` 先同步头顶与左下生命、显示独立白字，0.1 秒后启动技能，不记连击、不触发受击或消耗护盾。血剑卡琳 S1 的基础拉条和击杀加成连续出现时保留两次速攻变化，只显示一次提升提示。S3 按前景骨骼的落雷点对齐敌群，保留原图的移动偏移和命中时刻。精灵祝福使用原版图标。群体攻击的同次减伤和防御光环按受击前快照结算。逐人依据与验证见[接入记录](../../../../Docs/Delivery/HeroReleaseBatch1.md)。

2026-12-03 ReplayBar14锚点改用原控件上的ReplayControlsLayout，原pause/speed/exit及其Gold共享来源保持；保存限定8原Rect四向量、3原实例上6根/标签的布局轴及一个原GO通用组件，无新GO/层级。原/宽/窄四比例与播放/暂停/禁用显示状态实际2/2，180记录/360矩形最大角点差0.000370像素。仅节点验证，未重新声明回放战斗、声音或像素验收。

2026-12-07 回放底栏按原版 2022-12-22 公告成品图、内置教学图和 `wnd/inbattle_replay.csb`、`wnd/replay_bar.csb` 恢复。底边使用原透明渐变和分段条，橙色回合号显示当前和总回合，单箭头、暂停和双箭头沿用原图及原位置。五处透明点击区复用 Common 按钮，等待倍速和退出由右上暂停键打开既有战斗暂停菜单。倍速只作用于记录的等待时间，关闭菜单会恢复打开前的播放或暂停状态。[官方成品图](https://d2x8kymwjom7h7.cloudfront.net/live/application_no/96001/default/COMMUNITY/17b70f50f4b844d98e4665419b5c9688/d04108e33855495ab5a1052c9e752503.png) [教学原图](../../../../.artifacts/battle-record-review/Reference/help_inforta_10_1_image.png)

单箭头按本项目需求在技能内也可即时操作，底栏提示使用当前行为。左键恢复上一操作的记录快照，右键可结束当前演出、跳过一次决策等待，暂停中保留暂停。稳定状态下向右到下一操作的结束快照。跳转清理技能、镜头、字幕、血条反馈、音频与阵亡尾效。血量、状态、准备度和结果由记录快照恢复，旧磁带与签名历史归档沿现有入口读取。生成入口 `ArenaUiBuilder.GenerateReplayBar`。九张回放原图进入同一个 `Replay.spriteatlasv2`，导入器依据各 Sprite 的现有 GUID 同步图集成员。`Tools/BattleScene/ImportReplayArt.py --check` 核对原图字节、来源清单和图集成员。图形验证由 `RecordUiTests` 及加载已签名历史归档的 `ReplayYooTests.MountedHistoricalBattleStepsInFlightAndRewindsAfterFinalSnapshot` 覆盖。

外侧双箭头的图形、位置和命中区域已按原资源保留。原版成品图只展示开局可用状态，原版日文与简中配置只描述按回合移动。本轮未找到展示双箭头按下一刻和所到回合的原版录屏，外键的交互仍待确认。

图形校准以官方 1600×900 成品图的实际像素为依据。Unity 以 1920×1080 参考尺寸截取同宽高比画面后归一对照，底栏沿原 CSB 内部尺寸整体下移 4.5 个设计单位，校正进度条、图标及提示原先约 3–4 像素的垂直差。共用 `EpicSeven.ttf` 与原 CSB 引用的 `font/daum.ttf` SHA-256 相同。

最终归一对照中，进度条、四枚箭头和提示图标的垂直中心偏差均小于 1 像素。Unity 编辑模式 52/52，最终签名历史回放 1/1，回放在技能中暂停和单步，达到记录的终局快照并可退回。原始截图可继续核对两行提示、渐变透出角色、右上暂停菜单及终局。[底栏同视口对照](../../../../.artifacts/OriginalRestore/ReplayCompare.html) [图形实测](../../../../.artifacts/OriginalRestore/Replay/HistoricalReplayInFlight.png) [历史回放验证](../../../../.artifacts/OriginalRestore/Play.xml)

2026-12-03：5个末尾弹层锚点已核对并采用：Directory选择框、Mail/Shop确认条和BattleResult徽标原点/背景条。复用原页面布局owner，结算View按实际父尺寸计算位置、Binder渲染订阅随scope释放；同步生成入口。4比例20组原根/父/完整子树前后矩形.003像素内，源仅3原PI/2原Rect四vectors，0新文档/GO且meta/GUID/其余原文不变。仅节点验收，未打包。

2026-12-03：共享按钮35已实际4/4通过并采用7个严格候选。508实例/4064状态/16968矩形最大角点差0.000732像素，颜色、资源、scale/pivot、HLG、禁用/选中/按压状态逐叶精确。4样式复用原隐式rootGO身份物化布局owner，5明确本地布局实例关闭默认owner；Tower3价格保留12个原继承零轴，Records首次隐藏模板显式发布实际宽度。未采用V1/V2失败候选，原meta/GUID与其它原文保持。节点验收，不另写报告；未打包。

## 第二批十人客户端与权威边界

HealthBalanced作为绝对HP快照同步，不产生普通治疗/伤害反馈；两处支援目标收集包含该事件，实际Present→Begin以目标实例ID回归。客户端12/12含4个血量/目标用例和8个Dual时序用例；旧Dual夹具改为实际载入Mercedes的显式阵容，时序/图标断言保留。Phantom可选hideTurns只影响头顶两数字槽和详情文本。最终Rules19有图形PlayMode25/25、EditMode62/62分账通过；原片采样、CFX默认位置/曲线和音频未接通提示仍见交付边界，不称全对局逐帧还原。


## 2026-12-04 第三批十人接入（Rules20）

已验证十人真实S1、24个播放行/23张可达源图、真实隐藏追击及十人GPU实体；五个原onehanded模型使用原battleSkin，避免只显示阴影。Escort增益复用原防御闪光；旧烧魂失败为测试命名谓词假阴性，仅修测试身份匹配，尾迹和清理断言不变。 采用、提交和发布状态及完整证据见[第三批记录](../../../../Docs/Delivery/HeroReleaseBatch3.md)。本批源码接入与现用试玩分开记录；未打包或切服。


## 2026-12-04 第四批十人接入（Rules22）

模式沿快照与Wire传递；旧规则22以前缺模式的录像保留有界兼容，在线或新规则缺模式仍拒绝。十人25张主技能图与最终贴图设置后的GPU身体检查实际通过；不据此声称原片逐帧一致。 完整分项验证与未执行边界见[第四批记录](../../../../Docs/Delivery/HeroReleaseBatch4.md)。本批未打包或切换现用服务。


## 2026-12-05 模拟战狂热规则23

BattleOnlineSession在既有MockArena入口校验服务端原英雄目录哈希，解析狂热阶段、累计回合、下一阶段及每单位MaximumHealth，拒绝非法远端阶段。这里仅提交兼容既有页面的客户端快照读取；新增观战界面接线、狂热HUD和胜利画面仍在工作区续验，不随本规则提交宣称视觉完成。

实际命令与原始TRX：`.artifacts/FrenzyReview/MinimalCommit/RunServer.ps1`、`Results/PureRule23.trx`；固定HEAD输入、候选SHA及依赖边界见同目录`Paths.json`、`ServerTreeManifest.json`。仅隔离MySQL验收，不触玩家库，未打包或部署。
## 2026-12-05 第五批十名英雄（源码与验收）

第五批已受限采用十人Roster与新增资源字段，Main场景只在audioBanks插入日语voc2的GUID，其余场景字节、布局与节点保持。最终N同步Main23+B05合并规则24后编译、EditMode1/1、PlayMode2/2实际通过；此前25公开技能槽、24唯一主图和十人GPU本体的分项记录保留，卡萝02未充作主动技能。

通用bank绑定回归1/1通过；NOSOUND实测24效果事件、24语音事件、48回调，未进行人工日文听感验收，也未穷举231 key/随机变体。本段是同提交源码验收，未发布Player。 [完整证据与边界](../../../../Docs/Delivery/HeroReleaseBatch5.md)。

## 2026-12-05 第六批十名英雄（Rules25）

本批十人对应规则25，新增隐藏强化标记与独立苏醒显示。苏醒使用原stic_bless图标、stic_revival原文及stse_revive获得效果；状态绑定仅修改对应数组字段。 [完整验收与边界](../../../../Docs/Delivery/HeroReleaseBatch6.md)。

## HUD 图集输入

HUD 的一般小图位于 `Res/Textures/Hud/General`，脸、技能、状态及行动条各用原独占目录作为 V2 图集输入。新增角色脸图和技能图不再依赖手工扩充静态 packables 列表。手动采样的伤害页、骨骼 atlas 和原始帧表保持各自取样用途；迁移路径继续由 NameMap 保留原逻辑资源身份。`UiAtlasPackRule` 在实际构建时展开目录精灵并校验唯一图集归属，普通预制的序列化精灵依赖随原图集包加载。


## ASCII 来源身份

来源清单使用 [SourceOrigins.json](../../../../Config/SourceOrigins.json) 登记的 ASCII 来源 ID 表达外部原始目录，仅 Editor／离线作者在恢复、重导入和审计时结合显式参数或 `ASTRAL_SOURCE_ROOT` 解析物理根。该来源字段不是运行时加载地址；资源的稳定地址、原生内部标识及 GUID 保持原有含义。请通过所属作者更新来源记录，不把本机完整目录或中文原目录重新写入清单。


## 公开被动与隐藏演出

公开被动的 `presentationId` 为空时不提供直接施放入口；实际追加攻击引用自己的隐藏槽或基本技能演出。隐藏槽保留独立技能名称、描述 key 与图标来源，不能用公开被动说明名称替代攻击名。

效果源表按阶段分组，阶段内顺序保持明确。重排源行时同步其 order/id，并检查外部 effectId 引用；伤害、状态、冷却、强化和奖励只由共享权威规则结算。


## 源路径起点与展示结束边

MOVE32、CAM32、CFX32 在同一有界源上下文使用共同起点解释路径，保持动画、镜头和特效的源坐标基准一致。COLOR_BLEND 按 completion 边安排后继，后继的 At 可随前置颜色链修正；展示 occupation 的 Duration 独立保持来源定义，不由颜色完成时间或缺少自身后继推算延长。

原暗祭坛世界环境由 `Res/DungeonStages/Damed` 的独占图集／Spine／CFX、`Config/Dungeons/Presentation.json` 和独立 `DungeonStageAuthor` 维护。作者返回中立 `DungeonStageArt[]`，协调者接入当前 `DungeonWaveArt.stages`；不依赖CharacterPresentation，也不把Hero改名充NPC。世界Sprite共用原atlas纹理和稳定Sprite子资产，11背景骨骼与3原CFX持续由Runtime持有及释放。25原层类型/位置/scale/宽度等保真来源和已知相机／平铺映射边界见工具README；原始来源导入通过不能替代Native原片对照。


## 副本原生顶栏与首领血条

副本波次计数复用原交叉剑、黑渐隐顶牌和已有背包图标，替换历史蓝色 WavePlate。项目掉落只在最终收据发放，中途背包计数为真实的零，不照搬参考录像已有的两件掉落。Boss 顶栏按原 `hpbar_boss.csb` 坐标/缩放使用原位图 Lv 标签与通用等级数字、角色职业图标、头像装饰、540×16 血条和原分隔图。红血尾使用现有通用 `TeamBar` 表现时钟；状态图标复用 `BattleStatusIcons`，状态来自单位视图已呈现的事件状态，避免显示服务端批次中尚未播放的状态。

首领技能按原可见排布先显示被动，再显示主动技能；长按仍按真实技能槽查询同一怪物详情。充能格使用原 `_game_hud_bar_charge_*` 图片，数值读取冻结技能冷却配置和当前权威 cooldown，不伪造参考录像初入场的 1/3 充能。原版初始充能的运行规则尚未由源表确认，不能据这个 UI 假定本项目已经恢复该机制。新 UI 小图独占 `Res/DungeonWaves/Hud`，由同用途 V2 图集收集；骨骼页和整幅背景继续各司其用。

`DungeonWaveTransition` 只播放一份原完整 Boss 时间线，其中 Warning→Boss 的边界由正式作者从原 attachment 时间提取到 WaveArt；完整首领声音在时间线开始时播放一次，不在完整时间线之前再追加 standalone Warning。CLEAR 使用独立原 start/loop，其上半屏位置与缩放集中在 WaveArt，最终仍以同相位完整原生图核对。

普通副本入场使用`BattleEntryTransition`短黑幕，竞技场继续使用其原门演出。资源与场景就绪后，`DungeonWaveTransition`依次播放待机、原地跑步、原`uieff_encounter_banner`，完成后开放操作；敌人用renderer隐藏保留已预热骨骼。阶段时长是原片可见2倍状态下的项目校准，集中在`DungeonWaveArt`，不伪称原引擎常量，也不添加固定加载等待。分层舞台随跑步位移；当前六幅替代单图的runDistance为0，不能称已还原滚动。

四头像是各英雄真实自动技能开关，关闭后自动策略选择其S1，仍向服务端提交普通指令。`DungeonPlaybackSpeed`只调整动作／角色／特效的表现delta，1×／2×四种按钮图片由WaveArt显式持有；不依赖场景战斗图标索引间接包含，也不改全局Time.timeScale、UI／网络／过场时钟或音频pitch。只读回放沿原回放时钟，不能绑定实时自动指令。

HUD窄作者`InstallSoulFrame`、`InstallDungeonIntro`、`InstallHudDetails`只刷新既有BattleHud及所属美术配置，不重生Scene。右端圆框按录像对应`inbattle_hud.csb`的粗暗金分段素材、尺寸及局部偏移设置；灵魂槽背景独立按相应源节点核对，隐藏源中不存在的容量字样。自动箭头上的A用同源字库静态字形。普通BATTLE、Warning、Boss及CLEAR分别由单一阶段所有者发起声音，不能把录屏的重复音轨实现为重复事件。

个人资源的权威量、最大值和类型来自共享快照，View单独持有`PresentedResource`，只在对应ResourceChanged的反馈时点更新。最终显示合同为：配队一律不显示个人资源；战斗头顶HP下和左下当前行动者均仅在该单位实际具有专注／斗志类型且最大值大于0时显示，无个人资源的单位在任何位置都不保留空资源槽。当前量为0仍是有资源类型的空量状态，左下保留0／最大值；专注使用原CP黄条及按容量分隔，斗志使用原BP红条。左下随实际当前行动者切换，只读该View已呈现的量，其他单位事件不能串改当前条，也不能提前读取尚未呈现的最终快照。数字复用activeHp字体和材质，关闭时随所属Simulation释放并清空显示。原图及几何已确认／未确认范围见[流程记录](../../../../Docs/Delivery/DungeonFlowReview.md)，不把恢复头顶显示冒称为已找回未知原运行时实现。

`DungeonHudCover` 在暂停时遮盖既有战斗父组和顶栏，换波／CLEAR保留顶栏。遮盖只改变scene-owned CanvasGroup及其世界Mesh显示，避免停用GameButton节点丢失当前绑定；关闭演出恢复状态，组件随Scene而非每次Simulation销毁。回放的普通暂停／逐步查看不视为实时副本菜单遮盖。原SourceConfirmation保持嵌套GUID，标题／详情分别走 `battle.dungeon.pause.confirm_*`、`abandon_detail/restart_detail` 配置key；不在Binder替换转义文本。

怪物的 `idleAnimations` 显式声明哪份原动画拥有待机环境，默认空保持英雄既有选择。Actor按该声明选择可播放的默认idle；原timeline仍由现有唯一 `ModelEffects` 执行，`idleEffects` 数组只供声明／溯源，不再额外播放一次。声明idle离开后清理本环境，重复进入或Prepare不叠加，返回idle从原帧恢复；死亡、移除、回放roster替换和关闭继续沿Actor所有权释放。

模型的 `materialTemplate` 是借用依赖，Actor预热、换形和实时来源共用同一材质身份缓存键，并传给Core六参 `SkeletonPlayerSource`；玩家只释放各自材质克隆，不销毁作者模板。相同Spine/atlas/page但不同原材质不能共享错误的旧来源。怪物大肖像也透传其来源模板，不复制一套贴图或特效。

副本舞台的 `combatBrightness` 是项目按原录像配准的 sRGB 亮度系数，不是原怪物表数值；默认1，正式场景配置可单独调整。`DungeonStage` 独占自身 Sprite／Spine／舞台 CFX 的 `_PresentationBrightness`，在线性项目只在该边界转换一次，保留原 tint／alpha及其它 MPB 字段，不改 actor 目标强调。遭遇战斗与实际施法保持暗化，换波跑动／Warning／Boss 标示恢复原亮度；CLEAR 和 FAILED 恢复场景亮度，再以同一层遮罩覆盖战场、角色和顶栏。暂停不改变当前阶段，重连／回放复原按所展示的状态恢复；不以 `CanAct` 或提前抵达的终局网络快照选择亮度。

单幅原宽图主题仅在StageArt显式 `coverViewport=true` 时按视口宽、高的较大覆盖倍率等比缩放，保持源图比例并居中裁边；相机aspect改变也会刷新布局。原Damed分层环境默认false，继续按已校准高度配准，不把新背景cover逻辑反写到原层坐标。关卡主题按正式type映射生成，同一类型的各难度不重新抽图。

## 副本跑动与结算衔接

副本的整幅背景由 DungeonStage 按实际波数分配横向移动范围，随进场及换波的跑步进度向左移动，站定后停止。分层图保留各层参数。DungeonWaveTransition 按 DungeonWaveArt 的跑步时长播放右侧箭头的 intro、loop 和挂点粒子。末波角色本体消失后即可显示 CLEAR 或 FAILED，BattleOnlineLaunch 按战斗标识保留结束遮层至收据和页面就绪。换波及结算期间继续更新死亡烟雾。

## 配队和开战性能

副本配队页的 Preparation 按当前英雄及变身的实际骨骼、图集、贴图、缩放和材质复用解析任务。队伍变化或宿主重绑时取消过期任务。音频按场景、音频库顺序和阵容校验，逐库让出主线程，匹配后移交给本次战斗。回放不借用配队预载。跑动按动画时间累计，分层图按地表速度换算各层位移，独立整图额外在 DamedSprite 中以相邻边缘重叠的方式循环采样，图集精灵保持原 UV。

## 副本首领与自动技能

首领使用顶部生命条。普通镜头移动、技能背景与命中期间按演出生命值更新绿色血量和红色残条，保留至击倒演出结束。全屏插画、入场、波次切换、暂停和结算由各自遮罩接管。首领不再额外叠加普通头顶条。

右下四个头像仅在总托管开启且界面允许时可见，手动入场与跑波都不显示。按英雄实例保存本局选择。关闭某人的自动技能后，该英雄后续可自由选招时仅用 S1，重新开启后交给原有策略选择。手动操作、强制动作、被动和追加攻击保持原规则。切回手动时不接收头像点击，再次开启托管沿用本局的选择。

## 副本的行进路线与施法提示

`DungeonWaveHud` 读取 `DungeonWaveArt` 中的路线、计数图与数字字体。入场和换波时，`DungeonWaveTransition` 传入场景跑动进度，遇敌或取消时收起路线。宝箱仅反映实际途中掉落，目前奖励统一在结算发放。副本施放技能时，`BattleSkillBanner` 在计数栏下显示原始渐隐横幅，保留当前波次。波次文本的显隐组件随原控件存活，绑定释放时恢复先前状态。

## 签名场景计数器和副本配队音频

DungeonWaveHud 在改变共享控件前校验资源。新版需要完整的小地图、材质、计数器字库和技能底图。旧签名场景以原始 TopBackdrop、WaveSwords 和完整缺省的新版引用识别，只使用同场景的计数资源与带斜杠的等级数字，技能条避开计数器。残缺的新版组合继续拒绝，历史场景不混入当前工程资产。

副本准备时 Preparation.WarmDungeon 接收敌人与已保存队伍的英雄模板。当前页面只持有一个 DungeonWarmup，按已保存队伍和当前编辑阵容的并集初始化语音库与日语事件别名。切换至覆盖范围内的非空阵容只更新精确名单，空队不触发重新初始化。加入未覆盖英雄时按当前名单与保存快照重建。实际 Join 和 Take 仍校验场景、目录、音频资产及最终阵容，退出准备页释放未交接的服务。副本入场使用整屏渐变，沿用原有分段时间。

### 副本相机、召唤与行动者

进场时保留遮罩及大厅相机，战斗相机就绪后在同一段同步操作交接显示。波次资源预热从两波出场者沿一般和隐藏技能中的召唤关系递归补全，重复的模型只准备一次。怪物在其主行动开始时接管左下状态面板，普通攻击镜头不遮掉立绘。紧凑波次栏使用白色数字和斜线。副本阵亡事件在同一帧合并播放一次 UnitDeath 音效，场景卸载时随波次音源释放。

## 2026-12-19 施法与副本结算

- `BattleSimulationPreview` 在显示技能横幅时读取当前动作第一个伤害事件之前的已接受增益，只提前呈现技能表标为 `before_attack/apply_status` 且来源、对象和状态匹配的事件。伤害时跳过同一个已显示事件。没有觉醒或未获授状态时不补造增益。追加速攻值沿用服务器绝对读数，并等待上一段伤害落地，即使受击者和获益者不是同一人。残影菲奥雷托 S3 因而在起手显示攻击力提升，前两段保留原伤害累计，第五击落地时才显示速攻值提升。
- 副本只在服务端终局、动作队列结束且阵亡角色进入允许衔接结算的淡出阶段后启动结束演出。死亡粒子独立继续更新。CLEAR 打开 0.45 秒后允许点空白处提前继续；不点击时开场结束后只保留最多 0.35 秒的循环演出。收据和立绘就绪前保留徽记，页面接管时约 0.18 秒交叉淡入，立绘从左入场，MVP 与队员随后依次出现，首行奖励从右向左依次闪白。场景切换、确认和加载失败都会按战斗 ID 回收演出。敌方获胜且没有掉落时保留 FAILED 循环，显示服务端实际返还的体力、统计和确认，不生成空的奖励整理栏，也不加载胜利立绘。
- 用户录像 `2026-12-19 01-50-26.mp4` 的 16:33.7–16:36.4 展示最后一击与阵亡，16:40.8–16:47.0 展示 CLEAR，16:47.03–16:47.45 展示交接。以 2348×1320、60 帧、BT.709 限幅标记读取。另核对项目已有的 Source15 录像约 39:13–39:21。两份新片均没有完整的战败过程，失败动画和声音取自同套 `uieff_stagefailed` 及 `effect/stageclear_fail`。失败控件位置、提前继续阈值和自动继续时间为项目适配值。账号升级只在本局真实收据有升级记录时展示。
- 用 `DungeonWaveAuthor.InstallOutcome` 和 `DungeonUiAuthor.InstallOutcome` 依次更新已有场景资源及结算预制体。PlayMode 回归为 `VioletPlaybackTests`、`DungeonOutcomeTests`、`DungeonResultTests`。设置 `ASTRAL_RECORD_CAPTURE_DIR` 采集技能、失败徽记与冰湖测试背景上的结算控件，设置 `ASTRAL_RESULT_CAPTURE` 采集正式波次与结算按钮。合成时序断言与真实客户端全流程对照需分别记录。

### 终局与演出校验边界

1. 共享 `BattleSkillResolver` 按技能效果表的 order 排序，`BattleMatch` 在 Action 后依次写入变化事件，`BattlePresentationWire` 携带 Status 和绝对速攻值。以 c2074.s3 为例，觉醒时先发 AttackUp，再发一笔权威伤害和自身速攻值变化。客户端分成五段显示，不追加服务端伤害，也不等播放完再发奖。
2. 有图形设备的 PlayMode 在共享规则驱动下实测，起手 0.15 秒已有攻击提升。技能源时钟 2.02、2.13、6.15、6.25、6.36 秒依次观察到累计伤害 212、475、802、1179、1638，均与对应扣血量相等。前四击速攻读数为零，第五击扣血后同帧显示速攻值提升。以上是回归阵容的实测值，技能演出时间不包含插画暂停，不能直接拿来和录屏墙钟相减。
3. `DungeonStore.Finish` 在同一个终局事务里写入副本收据。敌方胜利时返还入场体力的一半（整数除法），受体力绝对上限约束。无返还时收据可为零，客户端只读 `energyRefund`。战败图使用测试收据 4 点体力及真实结算预制体，含真实原始 FAILED 动画，未连接在线账号。实际胜利波次、控件合成和线上服务联调属于不同验收项。

### 结算遮罩与顶栏亮度

- 对照 12 月 19 日 01-50-26 录像 16:44.000，按 BT.709 限幅解码到 2348×1320。暂停按钮区域 x=2237–2317、y=31–89 像素的 RGB 第 95 百分位约为 59，角色衣装高光约为 110。旧版暂停图标约为 136。舞台遮罩按项目混色空间换算，顶栏单独调暗，关闭时还原原始值，避免每帧重复相乘。
- 从 16:47.033 到 16:47.067，CLEAR 后的战场先变成约 12–13 的近黑底色，再淡入 MVP。加载时保留战场，交接开始才切近黑底。FAILED 持续使用场景遮罩，返还体力的控件不再添加第二层。有独立收据但没有战斗场景时由结算面板提供遮罩。战败部分缺少对应录像，依据单层遮罩亮度稳定性验证。
- 回归入口为 `DungeonOutcomeTests` 和 `DungeonResultTests.ARealQueuedVictoryKeepsCombatHudCoveredThroughResultOverlayChanges`。按上节设置采集目录，检查 `Clear.png` 顶栏、`DungeonFailed.png` 与 `DungeonDefeatControls.png` 相同背景区域。
- 入场时参考同一录像 15:22.5–15:26.3。首波行进期间保留可见顶栏，阻止点按穿过入场遮挡，结束或中止时恢复原有输入和透明度继承。使用 `DungeonWavePlayTests.QueuedLastKillsKeepTheirOldTargetsThenRunWarningAndDisplayTheActualNextBoss` 查看 `InitialRunning.png` 与 `WaveOne.png`。
- CLEAR 和 FAILED 播放时，舞台遮罩与徽记都盖在战斗顶栏上。结算控件就绪后，将这两层移到角色上方、结算内容下方，避免收据文字被压暗和 MVP 淡入时被黑底挡住。复查战败图时同时检查背景和控件白字，单独比较两张图的战场亮度无法发现遮罩盖住按钮。
- 胜利快照到达后并行读取本局已提交的收据，复用该 GET 结果，不从动画回调发奖。若账号确有升级且通用 RankUp 资源已就绪，最后一击与阵亡结束后先展示升级，再进入 CLEAR。点击继续或 3 秒自动收起。此时长为项目适配值。网络或资源未就绪时不等待，沿用确认结算后提示的流程。体力上限变化通知保留在确认后。
- `DungeonResultTests.ARealQueuedVictoryKeepsCombatHudCoveredThroughResultOverlayChanges` 以两帧可见通知验证先后顺序和遮罩，`DungeonWavePlayTests` 验证无升级时的完整波次。在线 `DungeonCheck` 仅在真实升级提前展示时记录 RankUp 画面及 `rankBeforeClear` 标记。
