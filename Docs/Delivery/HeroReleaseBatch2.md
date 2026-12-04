# 国际服时间线第二批十人接入与验证记录

第二批按固定国际服Timeline接入十人，源目录由80人扩至90人；截至佛里蒂丝c1112（含本人）剩余117名，后截止3名继续隐藏。配套规则版本为RulesVersion 19。本批未打包或部署，本文不构成打包/部署回执；提交与推送的准确SHA由协调者另记。

用户已明确四项玩法规则并授权跨会话协调。Git操作由协调者在已获授权的独占窗口进行，不再等待用户授权。用户最新指令“不用关机了”已覆盖此前完成后关机的要求；本任务不执行关机或重启。

## 范围与验收行为

按固定Timeline顺序接入c2017、c2018、c2020、c2031、c2032、c2033、c2035、c2037、c2047、c2050。新增10英雄、30技能、85效果、150强化、60觉醒和4成长模板；保留旧80人已有记录。英雄应通过既有开发发放、背包、养成、BP和角色实验室入口使用；权威结算在纯C#共享逻辑中，动画回调不结算伤害或发奖励。

刻印生成90条并保持原80条；新增042成长迁移，不覆盖既有032/041。召唤仅扩展本批适格白名单：8名光暗四星与2名光暗五星共用原有50bp/15bp总组，愿望单每类7项规则不变。

## 用户已确认的四项规则

1. 流星雅卡泰丝的HP比例同步在禁疗下仍生效；禁疗只阻挡其后独立的额外治疗。
2. 同一次攻击同时暴击武斗家肯恩本人和其他队友时，只执行一次强化反击，不再追加普通反击。
3. 幻影的泰妮布里雅的死亡攻击/防御叠层在整次攻击结束后应用，只影响后续攻击。当前多目标攻击保留本次开始时的攻防口径，后续独立反击或追加攻击读取新层。
4. Phantom与普通隐身属于同优先级保护。只剩幻泰与隐身可丽时两者都可选；存在未受保护的存活队友时仍保护相应单位，既有挑衅优先级保持。

四项已在同源Shared实现并取得真实命令和负例回归，规则目录与独占Native对齐RulesVersion 19。独立源码复审、源码采用与远端核验由协调者记录；现用Host未因本批验证切换。

## 实际验证与快照分账

- 正式导表、访问器与客户端同步已通过，见PrivateGenerate3.log。完整转换器99/99；角色导入新增572份资源、旧7950条输出保持。全链另含50份英雄HUD图、2份状态图与10份Draft卡图，共634份导入输出。
- 刻印复检、150强化费用及60觉醒源字段核对通过。原80人目录/成长/刻印记录保持；旧迁移的跨副本行尾差异不作为业务改动采用。
- 旧444权威、956全服务端及四项政策后的476/476均为历史快照。476对应RulesVersion 18阶段，不能作为最终19的单独验收凭据。PolicyRed真实117项中94通过/23失败；首次修后116/117的一项曾把下一回合毒伤纳入反击断言，失败与修订记录保留。
- 最终RulesVersion 19独立MySQL验证：Run20261204T012519Z定向16/16、全套服务端984/984，均0失败/跳过。两组有包含关系，不能相加。覆盖真实数据库成长写入、同名英雄多实例/归属、召唤事务与并发幂等。仅使用新建hero_release_b02_final隔离库；自有MySQL已正常关闭，临时凭据已清理，现用试玩未切换。
- 客户端支援目标适配最终NativeSupportAndDualGreen.xml为12/12、0跳过：原绝对HP/护盾/无敌/无受击或治疗反馈2例、新增实际演出目标2例和完整DualAttackTiming8例。新断言通过Present(Action)调用真实Begin并读取cinematic.targets，以实例ID比较，不能将事件夹具写成服务端真实规则证明。
- 旧Dual测试依赖默认Scene，独占测试副本曾混入未提交UI阵容，硬发c1005事件时未载入该英雄；这不能归因为已提交产品本身的缺陷。移除本次两处目标谓词后仍复现同样图标空值失败；只修测试为既有LoadPlayerOpeningScene显式阵容，并断言ally-1=c1001、ally-3=c1005，原时序/图标断言不变。未修产品、Scene或索引。最初Transform被NUnit按子层级枚举比较的误绿和诊断失败不算有效RED；有效ID RED为expected33912/actual33940。
- 最终与暂存运行时逐文件对齐的D3D11 PlayMode：Apply/StagedNativeAudit/StagedPlayFinal.xml为25/25、0跳过，范围为HealthSpent、完整DualAttackTiming、Readiness及SourcePlayback。日志记录10人实际控制器S1命令和27源图播放/复位；382张截图在Apply/StagedNativeAudit/CommitGraphics。协调者实际查看最终c2050/c2047阵型，确认Phantom无青色1、S1高亮及被动禁用。
- 最终与暂存运行时逐文件对齐的D3D11 EditMode：Apply/StagedNativeAudit/StagedEditFinal.xml为62/62、0跳过，范围为StatusArtName、BattleCfxAnimationSelection、CharacterPresentationGraph。
- 旧无图形PlayMode25项为23通过/1图形设备设置失败/1跳过；旧无图形EditMode62项为61通过/1Dome渲染输出0失败。D3D11同源码断言复跑后才得到上述25/25与62/62。历史失败不改写，各集合不相加为一个总通过数。

984、25与62分别是数据库/服务端、Native PlayMode与EditMode的真实范围，不构成全项目、Player或打包验收。

## 原版参考、CFX与音频边界

已实际查看十人特写配对关键帧和每0.5秒采样的十组连续时间图，证据ReferenceWitness.json与ReferenceWindows/Receipt.json。采样覆盖动作入场、特写、主效果、白闪和回场，不等于完整60fps逐帧时序一致。包含相邻角色/皮肤的窗口单列，不用其他形态替代当前默认形态。

十人S1通过真实控制器命令；27源图播放与共享S2/S3规则断言分别记录。不是所有S2/S3都经过Native控制器命令，不能把直接源图播放算成完整对局流程。

两段CFX修复依据真实tenebria_b_idle_orb.cfx的b_idle_ready/idle，原ready=.6666秒、idle=1.5333秒；实验室pending分段时钟及真实STG STOP入口已验证。named remove/取消清理，不因常驻效果无限延长主动作。该修复未覆盖第二个attached particle，也未将所有单clip loop语义归为已还原。

最终Native日志仍记录LAYOUT参与者可见性掩码、默认MOVE曲线/跳跃、COLOR_BLEND叠色、部分EFFECT默认位置待核，以及aming_skill_02_pillar的Fire动作未映射。62项通过说明相应用例满足断言，不能消除这些已知源表现边界。

日语使用voc2，c2050的voc4属于其他皮肤而未采用；c2018 dead_3和skill2_2源缺键保留真实缺失，法济斯S2源无独立音频事件。原生FMOD收据记录25图各8次及埃德勒S2的一次有效样本，共201次、91个实际日语样本键；后者抽中源缺键后SDK失败，原失败记录保留。NOSOUND DSP不是人工试听，不能报26×8全部成功。最终场景播放日志另有ASTRAL_BATTLE_AUDIO_UNAVAILABLE银行/目录不匹配提示；不能用这些图形测试证明对局音频已接通或已试听。

## 永久图标计数修复

原片默认幻泰1453.5/1454/1462/1463秒Phantom金色图标均无数字，同帧眩晕红色1作为可读性正对照；1463.8秒已切皮肤而排除。修改前Native有青色1，真实Image/UI测试先取得有效RED；正式生成Source manifest为Phantom增加可选hideTurns:true，缺省false，只有Phantom启用。头顶两数字槽与详情列表统一消费该字段，普通AttackUp12/2及复用恢复保持。

状态EditMode7/7、Readiness与实际c2050重放13/13的独立回执保留，并由最终19的25/62集合覆盖。原片/修改前/修改后三图使用原像素及相同Native裁框，见FidelityAudit/PhantomHud/FinalReview.json和OriginalBeforeAfter.png。视觉修复不修改权威合成剩余1；目标保护规则由本次用户已确认的Shared政策另行处理。

## 采用与发布边界

1. 完成最终Shared与候选范围的独立复审。只采用本批必要源、表、生成目录、90人数据、634导入资源、853新导入meta及另列英雄包/共享C# meta；保留旧80人前缀与已有GUID。
2. 主工程采用须按白名单和字段差异合并。4份必要生成资产、BattleRoster与HUD Source映射单列字段；旧2603份测试低清metadata不得进入主工程，Scene/Prefab不整体覆盖。新增旧Dual测试夹具依赖及更新的客户端SHA在ConfirmedRules/ClientReview/CandidateAddendum.json另列。
3. 用户已授权跨会话协调且Git窗口已取得；合并本批文档追加段落并保护并行UI内容，尤其主README。执行届时实际门禁、staged检查、中文提交、推送origin/main并核远端SHA，之后才可记本批完成。
4. 源码采用及commit/push以协调者回执为准；本记录不证明打包或分发完成。原版完整逐帧时序、全部S2/S3控制器路径与人工音频试听仍保留为表现验证边界。

## 相邻会话与后续批次

本轮实现先在RuleWork和独占Unity工程隔离验证，正式源码采用由协调者按限定清单执行。模块README、ChangeLog、Status和主README以独立段落合并，保护相邻会话UI、账号或其他文档内容。

独占Unity中不参与本批的旧角色贴图曾仅在测试metadata限制为32；本批和已知依赖保原质量。该夹具限制不进入主工程，也不作为旧角色画质验收。

B03普通形态录像已单独向用户询问本地路径/时间段，当前等待回复。搜索候选、SC/皮肤片段与0帧观看缺口分别记录；未检索到不代表录像不存在。用户已取消关机，后续继续按已授权批次推进，不执行任务结束关机。

## 提交运行时的精确对齐

冻结暂存树cdc4e5f2e352a9456b3ebe7d901e3814eab49318后，独占Native逐项核对源码、Unity对象、metadata和LFS资源。仅在自有测试工程中对齐150项，并隔离额外运行时及Editor/测试源码；2603项旧低清贴图metadata夹具保留排除，2952项LFS原始文件全部匹配。未修改主工程Scene/Prefab或相邻会话文件。最终25/62结果来自该对齐后工程，先前NativeVersion19Graphics/NativeVersion19CfxGraphics来自混合副本，仅保留历史参考。后续工具与文档改动须保持运行时blob集合不变。

## Foundation门禁的协议身份回归

冻结暂存树上各门禁分步实际通过：Node24项、25程序集边界0错误、无数据库服务端880通过/104数据库项跳过，Content通过；修正独占镜像.tools链接触发的既有安全拒绝后，Config、ConfigSmoke、Protocol及ReleaseSmoke逐项退出0。初次完整进程中断保留，不宣称单进程全套通过。真实数据库984/984另账覆盖数据库项。

协议生成虽退出0，最终重现检查发现Foundation.proto大小写改变了稳定foundation.proto身份。已按真实RED→GREEN修复生成器，并把ProtocolSmoke接入CheckFoundation；独立复审0具体缺陷。完整descriptor、canonical C#字节、重复生成、源字节不变以及Echo7/7通过，两份生成C#与冻结版本逐字节一致。未修改协议字段或手改生成代码。该工具/文档叠加保持已验证运行时blob集合不变；实际采用与最终tree由协调者回执记录。
