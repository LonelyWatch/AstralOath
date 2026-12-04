# 国际服时间线第三批十人接入与验证记录

记录状态：本批源码已按白名单采用到main工作区，下列分项验证完成；提交与远端核验另记，不表示现用试玩已升级。修后30个样本已独立实际查看，完整Python101/101通过。暂存同源Foundation13项逐项通过（Run2前7项、Run3后6项）。

本批固定为RulesVersion 20，私有目录由90人扩至100人。源码目录本批新增十人后，至分界含本人仍缺107名。任务交付计数仅在本批提交推送并核远端后推进，不能用本地采用代替。截止包含佛里蒂丝c1112，截止后的3名保持隐藏。用户已取消关机，本任务不关机或重启。

## 范围与实际行为

固定r4262普通形态：c3001屠杀部队员、c3002塔拉诺尔王宫士兵、c3003可露莉、c3004雅洛薇、c3005费莉丝、c3011茱迪丝、c3012雅莉莎、c3013鲁兹德、c3014米勒莎、c3015史宾。新增10英雄、30公开技能、2个内部追击技能、76效果、150强化、60觉醒与8个独立成长属性身份。保留原90人的业务行和已有GUID；茱迪丝与米勒莎即使同职业、星座和星级，也不能合并不同原始面板。

雅莉莎c3012.s4、史宾c3015.s4只由权威追击条件内部触发。公开Form、手动命令、背包养成、主页和实验室主技能栏仍为三个槽；伪造直接选择隐藏技能的命令被拒绝，隐藏技能不单独配置燃魂、强化或冷却。原生额外被动折入其所属规则，不虚构一个可点击的第四技能。

新增043HeroReleaseGrowth.sql只追加本批150项技能费用与60阶觉醒；原032/041/042及已有实例不覆盖。实际同名英雄仍以独立实例存储。召唤白名单由49增至59，保持原有其他组率、UP、保底与每类7个愿望单规则；本批三星分组使用既有4100bp/435bp。账号初始三人、访客发放、背包默认1000容量等已确认政策不变。

## 权威规则与用户裁定

- 屠杀部队员的单次攻击伤害上限；王宫士兵仅受暴击时反伤，按含护盾吸收的received.Damage计算，封顶为自身有效最大生命。普通命中、Miss和反伤递归均有负例。
- 可露莉回合开始治疗；雅洛薇40%Escort分担与其他队友受单体攻击后自身速攻；费莉丝受击叠防、每四次受击全队防御提升；米勒莎闪避后减少S3冷却并获得加速；茱迪丝隐身条件眩晕及受击概率隐身，按真实源条件执行。
- 用户明确费莉丝叠防在本次攻击后生效，只影响后续攻击；整次多目标伤害不追溯改变，独立反击/追击读取新层。用户明确王宫士兵反伤基数含盾；不能把公开Damage事件的HP扣血值直接当作含盾总伤害。
- 雅莉莎S1暴击追击：觉醒前50%、觉醒后100%；史宾S1在本人回合且生命严格低于50%时追加。每回合触发限制、真实技能图、夹攻/反击排除和强化等边界均有回归。史宾未觉醒S3先扣15%当前生命再计算伤害；觉醒源行清空该成本，不能从基础行继承回来。
- 用户确认隐藏被动叠层/计数按常驻处理，死亡/复活重置。费莉丝DefenseGrowth/GuardHitCount已验证超过99个本人回合保持；真实死亡当下清零并发送StatusRemoved，复活后从一层重新计数。本次死亡清理只扩至这两种新状态，未顺带改写旧90人其他状态的死亡政策。

这些规则由服务端和纯C# Shared同源结算。动画回调只负责表现，不结算伤害或发放奖励。旧批已确认的“真实击杀后目标立即复活仍算击杀”、同次攻击减伤光环快照等政策保持。

## 实际检查与快照分账

下列结果来自各自记录的源快照，集合有包含关系，不能相加成一个总通过数；也不能替代采用后最终门禁或Player验收。

- 正式Generate -VerifyAccessors -SyncClient通过，后续五行battleSkin修复后的GenerateSkinFix同样通过访问器与同步。Runtime BattleCatalog SHA256保持25cf05cd525e9eab524858ce56daccadd56a08cf490f732541012c0e1503f40d。当前100英雄、300公开技能+2内部技能。真实完整Export边界18例通过，保留hidden、旧readiness、叠层、回合开始治疗及新CD1等正反输入约束。
- 最终死亡重置源的MySQL：Database/RunFinal20261204T055035Z中定向23/23、完整Server1140/1140，均0失败、0跳过。逐个TRX结果节点核对通过，10份Shared、runtimeCatalog及111份测试源前后SHA不变；独立33586新库，自有PID63652已退出，凭据文件已删，端口已重新绑定确认释放。旧Run20261204T051124Z的1137/1137属于死亡清理修复前快照。
- 无数据库同源回归：第三批及召唤150项通过，另1个数据库专用例明确跳过；既有Battle665项通过，另3个数据库例跳过。它们由上述最终有数据库1140集合覆盖，不能把跳过写成当时实际执行。
- 最终资源转换工具13个模块101/101通过、零跳过，新增原skin单文件5/5包含在其中；13份测试源及63份明确输入前后SHA稳定。旧完整99/99作为历史记录保留。原90人的8522条资源地址/路径/原始字节/meta保持，本批新增258条地址；原包只读，不提交整个解包目录。
- D3D11 EditMode的InspectionFullGreenFinal.xml为17/17、零跳过，覆盖StatusArtName、HiddenSkillUi及BattleInspectionContent；先前公开状态/隐藏枚举夹具误判与真实Home隐藏技能泄漏均保留各自RED记录。修复后三槽UI与内部S4边界通过。
- ActionFeedbackGreenFinal.xml为5/5、零跳过。旧烧魂单例实际失败后，观测确认三个仍活动的HUDParticleWasPati网格有500/224/224个顶点。测试旧Original(name)前缀无法逆推命名fallback，导致假阴性；仅测试改用经过NodeLabel.Format的完整源身份，尾迹非空和最终清理断言保留，产品寿命/源粒子未改。Escort新增原防御闪光与清理通过。
- HiddenFollowupActual.xml为1/1：真实权威命令触发雅莉莎/史宾隐藏追加，并进入原S2/S4图；不是直接调用源图替代追加规则。
- BodyVisibilityGreen.xml为1/1用例覆盖十人：真实GPU差分检查身体网格和像素，排除阴影后有角色实体。前五人修前因default skin错误只剩阴影的失败保留；按原表将五行battleSkin设fire/ice/wind/light/dark，正式生成后再验。只更新对应五包，其他五包字节及十包meta/GUID保持。修后30样本独立实际查看，前五人实体恢复、后五人无明显退化；协调者另实际查看c3001阵型、c3005回场及修前图，原片一致性不在此结论内。
- Batch03SourcePlaybackFinal.xml为1/1：十人真实S1控制器命令，以及24个播放行/23张不同可达源图的播放与复位。雅莉莎S4复用其S2图，所以不再计作一张新图。王宫士兵S2另保留inspection用原图；原反伤链没有动画触发，不能造一个主动S2或把取证图算作实际被动播放。

修前缺目录RED、夹具API/目标参数错误、米勒莎HP/初始速攻夹具问题、旧Native名称假阴性和混合快照失败均保留原回执。最终Rules20数据库结果以RunFinal目录为准；完整SourcePlayback以SourcePlaybackFinal为准，不沿用修前播放次数或混合输出。

## 暂存地基门禁与共享模板夹具

精确暂存运行源在复用CI镜像中按32502个Git对象逐文件核对。最终测试树为a1f5bda47f39aa0e1b420b588978db8028ac7a1e，前后仅ConfigSmoke测试夹具改变；本节之后的提交差异只含本文验收说明，不修改运行代码或配置。

Run2前七项为环境、校验器测试、项目边界、锁定恢复、Server、Content及正式Config，全部通过；其中未配置MySQL的Server为1031通过、109显式跳过，总1140。真正数据库1140/1140零跳过的独立结果另列，不能把两者混称。

原ConfigSmoke修改共享knight_libra_3速度时只同步首个英雄；c1001与新c3004共同引用该模板，形成不一致，故真实失败。修正只作用于测试：保存同模板各英雄原速度，全部加1，并逐人断言导出快照同步；生产模板、面板和严格校验未改。无tar、二进制、非法输入和清理断言保留。

修后Run3的ConfigSmoke、CatalogBounds、EffectBounds、HiddenSkills、Protocol、ReleaseSmoke六项全通过。结合前七项构成13项同源门禁，准确命令、退出码和失败原件在StageCI目录。未安装或升级依赖。代码、Markdown、XML、PowerShell、Python的暂存空白检查为0；Unity原生序列化和原字段字符串中的尾部空格保持，不为消除样式提示改写原数据。

## 回归入口与证据路径

本轮证据根为.artifacts/HeroRelease/ToPolitis/B03。关键收据：RulesWork/PersistenceFinalReceipt.json、Database/RunFinal20261204T055035Z/FinalAudit.json、RootData/FullExportRun.log、Native/SourceSkinFinalReceipt.json，以及上述同名XML。独占Native使用.artifacts/UnityHeroRelease；证据名不可覆盖，重跑须使用新Name。

已执行的正式导表入口（位于私有RuleWork）：

```powershell
pwsh -File Tools/Config/Generate.ps1 -VerifyAccessors -SyncClient
```

最终独立MySQL由Database/TestFinalServer.ps1新建随机凭据和隔离库；其中实际执行的核心命令如下，运行目录为私有RuleWork，数据库变量只由该脚本注入：

```powershell
& D:/UnityProjects/AstralOath/.tools/dotnet/dotnet.exe test Server/Tests/AstralOath.Server.Tests.csproj -c Release --no-restore --filter 'FullyQualifiedName~HeroReleaseB03GrowthTests|FullyQualifiedName~HeroReleaseB03SummonTests|FullyQualifiedName~HeroB03GrowthVisibilityTests|FullyQualifiedName~BattleBatch03PersistenceTests' --logger 'trx;LogFileName=B03SqlTargetedFinal.trx' --results-directory $localDir -- xUnit.ParallelizeTestCollections=false xUnit.MaxParallelThreads=1
& D:/UnityProjects/AstralOath/.tools/dotnet/dotnet.exe test Server/Tests/AstralOath.Server.Tests.csproj -c Release --no-build --no-restore --logger 'trx;LogFileName=B03FullServerFinal.trx' --results-directory $localDir -- xUnit.ParallelizeTestCollections=false xUnit.MaxParallelThreads=1
```

Native通过Native/RunNative.ps1串行执行；准确过滤器记录在每个Exit.json。SourcePlaybackFinal使用AstralOath.Client.Tests.BattleSourcePlaybackTests.AddedHeroesCanEnterBattleAndPlayAllSourceGraphs；Edit17使用AstralOath.Client.Tests.BattleInspectionContentTests;AstralOath.Client.Tests.HiddenSkillUiTests;AstralOath.Client.Tests.StatusArtNameTests。全部在Unity2022.3.62f3的-force-d3d11设备下运行，不能与另一会话共用同一测试工程。

## 原版还原与发布边界

用户明确允许本批普通形态录像核对跳过，本轮未用转职或其他皮肤片段冒充原普通形态。原模型、skin、动作指针、图与日语源音频资产可追溯；本轮未逐帧核对十人普通形态、未人工试听。源图播放、NOSOUND或文件键检查均不能证明音频听感。Native日志中已有未映射CFX动作、缺源事件和音频银行/目录提示，按对应回执保留，不能因局部图形用例通过而抹除。

B03新增防御提升按固定原cs103使用6000bp；旧90人中5000bp口径暂保留为明确数据债务，不能宣称全目录防御提升数值已统一还原。成长使用已固定calc.source曲线建模与原角色属性身份，不称原UNIT.calc已破解。

本批未运行Player构建、打强更/热更包、发布资源、切换现用Host、部署生产或分发新客户端。白名单采用、源/Native/metadata对齐和暂存门禁已完成；对应源码提交由本文件Git历史定位，推送与现用发布分别核验。任务交付计数按真实提交推送回执推进；本文件的源码版本以Git历史定位，打包分发另行记录。
