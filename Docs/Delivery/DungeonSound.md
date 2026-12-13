# 副本配队与战斗音效核对

2026-12-14，Unity Editor。首领入场保留一次完整的 WARNING → BOSS 动画和一段连续音频。新增英雄上阵、换队、副本开战、阵亡四个声音。角色上阵包括选中英雄后点加号、点空位和用同模板的另一实例替换。移动站位、下阵、打开列表或满队时不播放上阵音。换队只在服务端接受切换后响一次，点击当前队或切换失败时静音。副本开战音绑定确认按钮，保留竞技场自身行为。

## 直接对照

依据为用户提供的 `2026-12-10 21-55-49.mp4`。文件名标示录制日期为 2026-12-10，公开发布日期、游戏版本和皮肤未确认。初战执行官维德瑞施放霸剑漆黑时右上为 ×2，首领入场和维多丽卡攻击暗之雷切尔时为 ×1。配队画面没有战斗倍速。原录像音轨有重复录制，归一化互相关及相位相关都出现约 421.4 ms 的重复峰。以下时间为原录像位置。各音频对照均已试听。

| 环节 | 录像或画面 | 本次声音和观察 |
| --- | --- | --- |
| 配队 | [09:16–09:19](../../.artifacts/CameraDec14/Boss/OriginalTeams.wav) | [换队](../../.artifacts/CameraDec14/Boss/TeamSwitch.wav)在 09:18.180 与原片的归一化相关系数约 0.656。[单人上阵](../../.artifacts/CameraDec14/Boss/TeamAdd.wav)由原事件 `unit_team/add_unit` 定位。录像未分离出可确认的单人上阵操作，不能用这段换队声证明单人上阵时点。 |
| 开始战斗 | [10:19–10:22](../../.artifacts/CameraDec14/Boss/OriginalStart.wav) | [开战](../../.artifacts/CameraDec14/Boss/DungeonStart.wav)使用 `ui/battle_ready/btn_go`，在 10:20.088、10:20.509 两处相关系数约为 0.690、0.839。 |
| 遇敌与阵亡 | [10:21–10:27 原声](../../.artifacts/CameraDec14/Boss/FirstFight.wav)和[连续画面](../../.artifacts/CameraDec14/Boss/FirstFight.jpg) | 保留已有 BATTLE 横幅音。[阵亡](../../.artifacts/CameraDec14/Boss/UnitDeath.wav)原事件 `battle/die` 在 10:26.120、12:23.432、13:31.122 均检出，每次另有重复峰。副本中同一帧多名角色一起倒下时只播一次，下一帧允许再播。这是防止同一声音叠加的项目策略。 |
| 首领入场 | [12:35–12:40 原声](../../.artifacts/CameraDec14/Boss/Original.wav)、[原片](../../.artifacts/FormationFixDec12/NativeGallery/Frames77Plus/RefBoss.png)、[当前 WARNING](../../.artifacts/CameraDec14/FinalCheckWaves/Warning.png)、[当前 BOSS](../../.artifacts/CameraDec14/FinalCheckWaves/BossIntro.png) | [修复前](../../.artifacts/CameraDec14/Boss/ListenBefore.wav)与[修复后](../../.artifacts/CameraDec14/Boss/ListenAfter.wav)用项目原 WAV 按两版触发位置在 ×1 下离线合成，供单独听辨。未录取 Unity 扬声器混音。 |
| 通关与结算 | [12:30–12:36](../../.artifacts/CameraDec14/Boss/FirstDrop.wav)、[13:30–13:36](../../.artifacts/CameraDec14/Boss/FinalDrop.wav)、[原片结束流程](../../.artifacts/CameraDec14/Boss/End.jpg)、[当前 CLEAR](../../.artifacts/CameraDec14/FinalCheckWaves/Clear.png) | `effect/stageclear_base` 原声在 13:34.685 检出，保留已有 CLEAR 和 MVP 胜利语音。原片之后进入统计、战后场地再回大厅，未展示项目“离开”直接回到难度页时的独立音效。 |

## 首领重复的原因

一个 3.0667 秒的骨骼动画已经包含两个视觉阶段，BOSS 附件约在 1.3333 秒出现。原代码在动画开始时播放 2.5395 秒的 `BossWarning`，揭示 BOSS 时又播放 3.0489 秒的 `BossEncounter`。两者开头 63,425 个双声道采样帧逐值相同，约 1.3214 秒，因此同一段提示重复，两个声音还重叠约 1.2062 秒。这个问题与录像自身的双声分别成立。

现由动画起点一次性播放完整 `BossEncounter`，揭示位置只切换视觉阶段。原来的独立 `BossWarning` 文件和 GUID 保留。按 ×1 时钟计算，音频尾点由约 4.3822 秒回到 3.0489 秒。原版动画、伤害、回合推进及结算时机没有因声音改变。见[采样及动画时间核对](../../.artifacts/CameraDec14/Boss/Overlap.json)。

## 修改位置

| 文件与行 | 职责 |
| --- | --- |
| [GameUiFeedback.cs](../../Assets/Game/Common/GameUiFeedback.cs#L17)、[ArenaUiBuilder.cs](../../Assets/Game/Editor/ArenaUiBuilder.cs#L225) 第 225–255、279 行、[GameHome.unity](../../Assets/Game/Modules/Home/Scenes/GameHome.unity#L883) 第 883–888 行 | 在原枚举尾部追加三种事件，启动场景只新增 21–23 三个绑定。完整生成和增量入口 `ArenaUiBuilder.InstallFormationSounds` 共用同一清单。 |
| [TeamFormationBinder.cs](../../Assets/Game/Common/HotUI/TeamFormationBinder.cs#L238) 第 238、260、364–383 行、[DungeonReadyBinder.cs](../../Assets/Game/Modules/Dungeons/Scripts/DungeonReadyBinder.cs#L60) | 共用配队入口按成员实际变更决定声音，副本单独指定开战音，避免再叠普通点击音。 |
| [ImportInventoryAudio.py](../../Tools/Common/ImportInventoryAudio.py#L48) 第 48–50 行、[ImportPvpGateAudio.py](../../Tools/BattleScene/ImportPvpGateAudio.py#L63)、[UiFeedbackSource.json](../../Assets/Game/Common/Res/Textures/UiFeedbackSource.json#L251) | 使用只读 `ui1.bank` 和项目路径解析器，给 Python 3.12 的 `wave.open` 传已解析的字符串文件名。生成 [Common/Res/Sounds](../../Assets/Game/Common/Res/Sounds) 的 `UiTeamAdd.wav`、`UiTeamSwitch.wav`、`UiDungeonStart.wav` 及各自的 `.meta`。 |
| [ImportDungeonAudio.py](../../Tools/BattleScene/ImportDungeonAudio.py#L26)、[AudioSource.json](../../Assets/Game/Modules/BattleScene/Res/DungeonWaves/AudioSource.json#L74)、[UnitDeath.wav](../../Assets/Game/Modules/BattleScene/Res/DungeonWaves/UnitDeath.wav) 与 [meta](../../Assets/Game/Modules/BattleScene/Res/DungeonWaves/UnitDeath.wav.meta) | 通过 `--clip UnitDeath` 增量生成原事件，保留旧事件来源。与已有 EntryEncounter 使用同一份 AudioProbe，SHA-256 以 `8853b391` 开头。 |
| [DungeonWaveAuthor.cs](../../Assets/Game/Editor/DungeonWaveAuthor.cs#L67) 第 67、101–109 行、[DungeonWaveArt.cs](../../Assets/Game/Modules/BattleScene/Scripts/DungeonWaveArt.cs#L32)、[DungeonWaveArt.asset](../../Assets/Game/Modules/BattleScene/Configs/DungeonWaveArt.asset#L856) | 全量生成和 `DungeonWaveAuthor.InstallDeathSound` 均绑定原声。已生成资产只追加 `unitDeath`。 |
| [BattleSimulationPreview.cs](../../Assets/Game/Modules/BattleScene/Scripts/BattleSimulationPreview.cs#L1385) 的 `UnitDefeated` 分支、[DungeonWaveTransition.cs](../../Assets/Game/Modules/BattleScene/Scripts/DungeonWaveTransition.cs#L142) 第 36、142–148、199–206 行 | 在真实阵亡表现启动后播放，沿用波次音频的暂停、回放跳步取消、关场淡退与释放。首领动画只触发一次完整声音。 |

## 验证和边界

- [导入前异常](../../.artifacts/CameraDec14/Boss/ProbeRed.log)为 `WindowsPath` 没有 `read` 方法。修复后，通用音源工具以 `--check` [先复核已有 13 条](../../.artifacts/CameraDec14/Boss/CheckBefore.log)，[新增后复核 16 条](../../.artifacts/CameraDec14/Boss/CheckAfter.log)，副本作者[独立重渲染一条阵亡音](../../.artifacts/CameraDec14/Boss/DeathCheck.log)。[录音相关性](../../.artifacts/CameraDec14/Boss/PrepCompare.json)、[第一波](../../.artifacts/CameraDec14/Boss/MarchMatch.json)、[换波](../../.artifacts/CameraDec14/Boss/RelayMatch.json)、[最后一击](../../.artifacts/CameraDec14/Boss/VictoryMatch.json)记录本次对照。近似声效之间也可能相关，仅有相关峰不作为事件身份的唯一证据。
- [InventoryFeedbackAudioTests.cs](../../Assets/Game/Tests/EditMode/InventoryFeedbackAudioTests.cs#L19) 第 19–21 行在[首次 EditMode](../../.artifacts/CameraDec14/RedSound/EditMode.xml)三条失败，原 17 条通过。补齐绑定后[组合 EditMode](../../.artifacts/CameraDec14/IntegratedEdit/EditMode.xml) 47/47 通过，覆盖实际启动场景、非静音 PCM 和对应文件身份。
- [TeamFormationLife.cs](../../Assets/Game/Tests/PlayMode/TeamFormationLife.cs#L20) 第 20–61 行、[DungeonTeamLife.cs](../../Assets/Game/Tests/PlayMode/DungeonTeamLife.cs#L20) 第 20、31 行核对真实配队预制的单次点击、成员变更和启动音。[首次 PlayMode](../../.artifacts/CameraDec14/FormCheck/PlayMode.xml)出现三个音效失败和一个已有空槽期望错误。后者保留服务返回四个 null 的输入，按 [CopySlots](../../Assets/Game/Modules/Dungeons/Scripts/DungeonSelection.cs#L24) 现有约定精确断言显示结果为四个空串。
- [DungeonWavePlayTests.cs](../../Assets/Game/Tests/PlayMode/DungeonWavePlayTests.cs#L208) 第 208、237 行分别检查同帧和异帧阵亡声音、警告到首领亮相全过程只有一个不循环的音源。保留[首领误播独立警告](../../.artifacts/CameraDec14/RedHud/PlayMode.xml)和[缺少阵亡音](../../.artifacts/CameraDec14/DeathRed/PlayMode.xml)两次实际失败。补齐后的[组合 PlayMode](../../.artifacts/CameraDec14/FinalCheck/PlayMode.xml) 58/58 通过，含实际两波表现队列。
- 原片 12:32.456 和 13:31.144 检出 `battle/levelup`。13:31.152、13:31.806 和 13:32.407 分别检出 `battle/item_drop`、`battle/item_throw`、`battle/item_get`。项目的副本奖励目前随最终收据发放，没有逐波升级和抛出、掉落、收取的同位表现事件。本次不在普通击杀或开窗时提前播放。待有对应权威事件及表现节点再接。跑动原事件 `action/walk_loop` 在当前独立探针中静音，其他脚步候选没有稳定对应，未接入推测音源。
- 本记录覆盖编辑器及原素材试听。没有逐个英雄、各音量档、操作系统输出混音或新 Windows 客户端的验收。稳定 Common 枚举、启动场景和战斗资产变更涉及母包输入，本轮未制包或分发。
