# 战斗回放、技能与结算复验

2026-12-17。本次验证使用 Windows 上的 Unity 2022.3.62f3 隔离工作区。下列本机链接指向主工作区的验收文件。录屏对照和抽样范围分别记录在对应专题中。

## 行动者与结算

- [生铁骸骨士兵实拍](../../.artifacts/ReplayDec17/Runs/FinalUI/Captures/MonsterTurn.png)与[横图来源及旧版](MonsterHud.md)。原来 DungeonMonsterPortrait 在面板中再次创建怪物骨骼。现在仅登记两种图片，行动条用小头像，当前行动者用静态半身横图。12 个怪物定义共享 8 张图。换波测试另用生铁骸骨士兵作为首个行动者，检查图名、血量、回到英雄和卸载。既有怪物等级锚点与来源哈希差异仍影响全量数值生成检查，表现检查通过，数值未改动。
- [结算和神器的入口与样式](DungeonGear.md)。核对[一般护手刺剑](../../.artifacts/ReplayDec17/GearFinal/1920x1080normal.png)和[传说装备](../../.artifacts/ReplayDec17/GearFinal/1920x1080epic.png)。按住结算掉落使用通用只读装备面板，松开关闭。神器角标只调整英雄页的右上落点，见 [1920 × 1080 实拍](../../.artifacts/ReplayDec17/BadgeFinal/1920x1080roster13.png)。

## 记录 00000007

本机竞技场第 4 关在北京时间 12 月 17 日 00:15:08 结束，共 6 回合。只读查询 battle_record 和 battle_replay_step，三份快照的事件游标依次为 2、43、62，末帧与结算吻合。服务器仍保存完整回放。归档标识从 c209fe51… 变为 da141aec…，原工作区没有签名历史资源服务，于是 StartupNavigation.Records 直接拒绝进入。两次规则版本均为 36，共享目录除 messages 文案外等价。

- [记录页](../../.artifacts/ReplayDec17/Runs/FinalPlay/Captures/RecordsAll.png)由 BattleRecordsBinder 只在赢家头像旁显示 WIN，保留放弃与平局。
- 仅限编辑器显式工作区且未挂载归档服务。BattleReplayData.ParseWorkspace 验证原记录身份、版本、帧序和终帧，BattleOnlineSession 另核对共享战斗目录。战斗字段不同仍拒绝。使用服务端快照和事件播放，不重新结算。独立客户端仍按签名归档加载。
- [第一步](../../.artifacts/ReplayDec17/UnityActual/Record07FirstOperation.png)、[播放至结算](../../.artifacts/ReplayDec17/UnityActual/Record07Complete.png)、[回退](../../.artifacts/ReplayDec17/UnityActual/Record07PreviousOperation.png)和[核验结果](../../.artifacts/ReplayDec17/UnityActual/Completion.json)。本地从数据库读取该记录，使用 EditorSimulate 加载实际战斗场景，逐次比对完整快照并验证终局回退和继续播放。未重新登录用户账号或经远程服务下载整包。含账号数据的测试输入只留在本机。

## 技能与进场

- 魔神的暗影 S3 需 5 点专注力。原在线预选只检查冷却，专注力不足仍能提交，服务端拒绝。BattleSimulationPreview 在 0 和 4 点时阻止预选，5 点时允许。快照缺少各阶强化时，按最大减耗检查最低可用量，例如 c1019 的 90 至 99 点斗志仍由服务端依实际强化判定。战斗长按与英雄页的 6 个显式消耗技能都增加消耗提示，可能减耗时标注基础值。
- [残影的菲奥雷托 S2 强化页](../../.artifacts/ReplayDec17/VioletFinal/1920x1080VioletS2.png)。被动属性缺少逐技能说明。BattleInspectionContent 和 ArenaUiBuilder.SyncHomeHeroes 共用战斗表现词条，补齐 7 类共 253 阶，涉及 54 名英雄的 56 个技能。五阶回避率分别增加 2、3、3、3、4 个百分点，基础 35% 提高到 50%。检查目录内全部 3071 阶均有说明，三种画幅的页面用测试库存和材料费用，仅核验展示。
- [竞技场塔加载](ArenaEnter.md)把两队模型的读取与解析前移至编队期。六种模板就绪后同一开场快照的阵容配置从 4753 毫秒降至 1 毫秒。这个数字不包含从点击挑战到可操作的总时间。
- [查尔斯与海边维尔罗娜 S3](CharlesCheck.md)按视频色彩标记核对 498 个共同帧，修正错误的背景挂点、切镜与人物归位。[逐帧对照](../../.artifacts/CharlesCheck/Review.html)保留原片、前后画面和差分。闪光、粒子和场景仍有差别。
- [分段受击声](ImpactAudio.md)按命中时点触发，群攻同段只响一次，保留已有声轨。对照试听包含原片、修改前与修改后。

## 验收范围

[FinalPlay](../../.artifacts/ReplayDec17/Runs/FinalPlay/Tests.xml) 34 项和 [FinalUI](../../.artifacts/ReplayDec17/Runs/FinalUI/Tests.xml) 20 项全部通过。后者覆盖 1920 × 1080、2464 × 1200、1536 × 960 的神器与技能强化页。记录 7 和生铁骸骨士兵的补充用例仅在隔离工程执行。另有技能演出 EditMode 181 项、静态怪物横图 EditMode 1 项通过。没有改动服务端战斗规则、账号和库结构。涉及 Bootstrap、Core 和 Common，下次独立发布需要新母包。本轮没有制包或部署。
