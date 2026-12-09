# 第八批英雄源码与还原验收

本批从基线 `8362709f` 恢复固定来源，不刷新国际服时间线或替换既有依赖。固定 pack-15-r4262 本批十人形成 150 英雄、457 技能（新增 30 个公开槽、4 个真实隐藏槽）、1533 效果、2246 强化、900 觉醒、95 成长模板及 7 个转职 profile。战斗源消息 1380、战斗原文 1337；运行目录消息 1530 含 150 个角色名，CharacterLab 为 150 人、10 个共享 bank。

## 来源与最终输入

十人为 c2048、c4034、c1092、c1093、c2015、c2054、c1094、c4042、c2002、c2010。最终数据与显示名以 [Freeze2](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/LabelFix/Freeze2.json) 为准；旧 Freeze1/Generate10 和每次失败日志保留。[精确候选白名单](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/FinalPlan/Manifest.json)与[元数据闭包](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/FinalPlan/MetaClosure.json)区分源文件、Native生成物、目录meta及工作区保护。

`c2048.s4` 没有固定包独立 `sk_c2048_4_de`，独立项目 key 明确引用真实 S1 文字及参数拥有者，不伪造原文。Sol S2 五阶伤害增量 500/500/500/500/1000 Bp 是用户接受的公开补证，隐藏 S4 继承该阶数，隐藏 S5/S6 各有两回合门。终结者杰拉图向两个目标尝试同一组预选减益，目标处理后移除成功转移的原实例。Lab 额外动作稳定 key 现显示真实隐藏攻击名“烈火投放”，正式公开被动名不改。

## 代码、配置与数据库

正式 Generate10 与 Lab 显示名窄修后的 Generate11、C#访问器均实际退出 0；关键 SDK 108/108 与独立 MySQL 全量 Server 2902/2902、零跳过通过。Native 真实导入及生成守卫得到 home/draft/lab/roster 各 150、转职 7、bank 10、状态字形 56，Scene/Unit、旧角色与收集器元数据保持。

- [Generate10](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/Data/Fix2/Generate10Exit.json)验证正式数据、二进制读回、访问器、引用及成长锚点；[Generate11](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/LabelFix/Generate11Exit.json)为仅 Lab 文案的正常生成。
- [关键108项](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/ActualCatalog2/Catalog.trx)包含正式150目录的公开行为和 Sol 继承/独立冷却链；[独立MySQL全量2902项](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/Database/Run20261209T111432971Z92573b31/FullServer.trx)为全套服务端范围，两个数字不相加成额外测试总量。最终 EditorFinal 90/90 与 EditAssetsA 19/19 分范围保留，两项 legacy 空ID名称测试按现命名合同修正。
- [数据库收据](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/Database/Run20261209T111432971Z92573b31/RunReceipt.json)记录规则27、源码身份、独占库及退出/端口清理。052只追加150条技能费用与60条觉醒，既有051不改；150刻印旧140深值不变，召唤池只增加本批五名月光，其他字段保留。
- 原文导入器13项、Sol载体3正/9反、Sleep-readiness1正/8反及既有边界脚本各有独立回执；它们说明对应合同，不替代渲染或视听验收。

## Native生成、图形与实际自检

Native导入/生成守卫通过150 home/draft/lab/roster、7转职、10 bank、56状态字形，Scene/Unit无增量；新增Unity源、媒体、角色包和目录meta均按精确白名单保GUID，私有harness、缓存、旧README和非本批资源不纳入。

EditAssets 19/19、最终 EditorFinal 90/90 实际通过。历史 FullS3B 为 9 通过、c4034 1 失败，MiddleProbe 3/3、FinalVisualA 自动检查 3/3，但当时 c4034 的实际布局被协调者拒绝。Move32 初次逻辑回归为 6 RED 加 3 负控通过，随后 9 GREEN；该初次映射画面错误，未作为最终方案采用。最终有界 MOVE32 共用起点与 COLOR_BLEND 完成边修正后，LayoutProductFinal 1/1 实际通过。十人完整 S3 以原 FullS3B 九人与最终 c4034 聚合记录，不冒充一份单次十人全绿 TRX。

颜色修正涉及 6 个有 completion 后继的源节点、7 条 completion 边；24 个无自身后继节点的展示 Duration 保持原 0。Luluka#18、c4034#67 的 At 因前置颜色链修正而正确后移，不宣称这 24 个 At 全部不变。展示 occupation 与颜色完成边分离，不把颜色链完成时间转成展示 Duration 延长。

Layout32Final 和 Layout32FinalRetry 两次 SIGSEGV 的原因仍未定位，失败日志保留；其后独立九包只读加载成功、资产和meta字节稳定，正常产品路径最终通过，三项事实分别记录，不能称已永久修复 Unity 崩溃。最终 adapter 恢复原 e609516c…字节，临时 journal 未纳入产品。

**c4034 最终产品路径复验通过**：有界 MOVE32 共同起点和 COLOR_BLEND 完成边修正已采用；最终 BSP 为 e8d8b7d815c221c90102a0954e7bebc1b314e6f7b1022901b3def02f38299f77，LayoutProductFinal 1/1、EditorFinal 90/90 通过。早期自动通过而画面错误的版本仍按失败历史保留。

[RootVisualReview](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/Native/Validation/RootVisualReview.json)明确记录协调者实际打开的十人 contact，以及以下局部观察：

- c2048：实际查看原参考 F0018、PTS1414.523，黑/小目标过渡在原画面及源附件隐藏窗口存在；没有据此另造“缺失效果”。
- c1093：查看 MiddleProbe 四阶段与 FinalVisualA source3.15 鱼跃/前景穿越；房间、鱼、cutin、斩击和返回存在，但原版绝对速度、姿态时间和逐帧一致未被确认。
- c2015：source2.0 蓝手球/新月和本体实际可见；早先3.2采样过晚，不等于该元素缺失。
- c1094：source5.0 橙金爆柱及环实际可见。
- c4034：FinalVisualA source3.648 是被拒绝的早期布局；最终产品路径 LayoutProductFinal 1/1 通过，采用的有界起点/完成边修正与早期失败分列。

[EditAssets](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/Native/Validation/EditAssetsA/Tests.xml)、[FullS3B](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/Native/Validation/FullS3B/Tests.xml)、[MiddleProbe](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/Native/Validation/MiddleProbeA/Tests.xml)、[FinalVisualA](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/Native/Validation/FinalVisualA/Tests.xml)和 Move32 红绿结果分别保留，不以后一次自动抽样覆盖先前真实失败。

## 声音、兼容与分发边界

声音证据为实际 Native WASAPI 输出、映射 FMOD 事件及原始 voice/programmer sample 创建调用通过。未完成完整人工听感、随机变体或全序列音频验收；画面与音效不称逐像素一致，也不把 source 采样时间当作已确认的原版 1× 时序。未执行 Player 包验收、打包、签名或部署，不关机。

Battle仍是客户端热更业务程序集且服务端同源编译；旧四参属性构造保留，新目录/隐藏槽/满树属性与规则27配对。旧规则归档继续使用其归档代码和数据，不宣称旧26目录可直接混入27。没有触碰原玩家库或正式服务；本批源码、镜像生成、场景检查与真实Player分发分开记录。

本批按精确白名单维护，旧六份用户资源不回滚、不纳入本批；EpicSeven.asset 的外部工作区变化保留当前值，原保护基准的漂移事实保留在 MetaClosure。采用前仍由协调者做实时 CAS，不覆盖其他会话/工作区已有内容。

## 暂停与后续

按用户要求，本批完成后暂停，不启动 B09。余 57 名包含弗里蒂斯本人（c1112，配置名“佛里蒂丝”）及 2 名延期；离线 Missing.md 的分界前缺 56 名不含分界当天的 c1112，生成数和固定 Timeline 保持原样。


独立库 2902/2902 是原冻结 Check 的实跑结果。采用前审计确认当前 Main 的 Server/Shared 373 项与该冻结输入语义相同：237 项逐字相同，136 项仅 CRLF 差异；051/052 迁移逐字相同。全 463 项输入的唯一语义变化是已授权的 Lab 额外动作显示名修正，不宣称当前 463 项逐字等同原 DB 输入。

最终产品源码采用见 [RuntimeAdoption](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/RuntimeAdoption/Receipt.json)，最终场景和编辑器结果见 [LayoutProductFinal](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/Native/Validation/LayoutProductFinal/Tests.xml) 与 [EditorFinal](../../.artifacts/HeroRelease/ToPolitis/B08/Resume/Native/Validation/EditorFinal/Tests.xml)；RootVisualReview 同时保留早期拒绝和最终画面复核，两次判断对应各自版本。
