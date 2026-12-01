# 战斗信息条、S3 背景与待机衔接修复

日期：2026-11-13。主工程 `D:/UnityProjects/AstralOath`；源目录 `D:/sevenepic` 只读。本轮只修客户端表现，不修改服务器权威战斗、伤害、技能数据或随机数。

## 已定位的问题

1. `SetCinematicVisible` 把 `Unit Status` 与技能组一并关闭；而该回调也会由普通 CAM/BGHATCH 触发。现仅控制技能/Burn，生命、等级和状态继续显示；真正全屏 CUTIN 通过幕布及画面排序遮挡，暂停仍在最上层。
2. 拉斯/梅赛德丝 S3 源 STG 确有 BGHATCH 速度线，不是导错背景。原始 PNG 的透明度承载线条强度，Unity Shader 只读 RGB，又使用不匹配的混合因子，导致透明区域变成亮条块。修复三角色共用 Shader 的采样/混合，不更换图片、不调角色特判参数。详见[像素与来源审计](HatchAlphaAudit.md)。
3. 拉斯受击尾姿态与普通 `idle` 一致，却直接切换到另一姿态的 `b_idle`，中心骨骼瞬间变化约 62 源像素。原始 `b_idle_ready` 并不适合所有技能尾帧，例如拉斯 S3 尾部不在其起点，因此不按名字强行插入过渡动作。

## 通用修复与边界

演员回待机使用 0.15 秒混合，属于项目视觉衔接参数，尚未以原版连续帧证明具体时长。旧版 Spine 的原生混合只覆盖目标已有动画键；实测单纯加混合仍有骨骼/附件/绘制序残留。因此适配层还必须保证目标遗漏的状态收敛到独立播放时的 setup 基线，并保留已完成动作的尾轨用于过渡。不能用末尾强制 Seek 或世界位置补偿隐藏问题。未键连续量按混合权重恢复，附件/翻转/绘制序在中点离散切换；中点也是项目策略。已键曲线及事件保留，迟首关键帧只在进入首轮前补 setup，后续循环保留原运行库行为。实例元数据缓存与每次播放包装分离，使用实例 DefaultMix 避免切换关系字典无限累积。

源骨骼和官方运行库不改，适配只在项目桥接层。共享不可变解析缓存保持，动画状态及补充混合数据属于各实例；关闭释放、暂停、Seek、事件和后续动作不参与权威结算。依据 [Spine 官方混合说明](https://esotericsoftware.com/spine-applying-animations)区分逐属性混合与离散附件/绘制序切换；2.1 细节以锁定源码和实际回归为准，不能把新版 API 假设直接套入旧核心。

Core 骨骼适配属于 AOT，本次修复需随新母包发布。Shader/内置 Resources 同样需要对应平台构建；本轮 Windows Mono 诊断包不能代替正式 HybridCLR IL2CPP 母包或 Android 验收。

## 验证记录

- 信息条红测：真实 S3 通过技能点击及目标选择入口触发，1 项失败，原因是 Unit Status inactive。修复后对应交互、全屏时序、九技能双向实播合计 8 项通过。
- 背景红测：6 项 GPU 测试中 5 失败；修复后 6 通过。补充三层合成与透明度饱和后 8 通过。
- 待机红测：10 项中 9 失败。仅加混合后，5 项真实源尾姿态仍有残留；首次桥接定向运行合计 59 项通过。独立审查补出了迟首 key 循环红测（预期位置 0.29，实际 0）；之后把真实源测试改为分 5 帧推进，又复现 6 项附件失配。原因是旧轨尾附件逐帧重施，目标已过的附件 key 却被原核心跳过；修复须按身份恢复当前有效目标附件，不对相同引用重复 setter，以免清除 FFD。上述失败均保留 XML，不能以单次大步长通过代替实际分帧验收。最终结果另列。

所有日志、截图、测试 XML 与诊断 Player 放在 `.artifacts`，不提交二进制测试产物。自动测试与本项目实帧确认不是原游戏逐帧一致性的证明；BGHATCH 原速度单位、缩放和原版衔接秒数仍需外部连续帧对照。


## 最终验收

- 完整 EditMode：**367/367 通过，0 失败、0 跳过**，日志/结果 `.artifacts/presentation-final-edit2.{log,xml}`。其中新增姿态20项、GPU背景8项；工具入口也实际执行，没有把缺工具跳过算通过。
- 完整带图形 PlayMode：**41/41 通过，0 失败、0 跳过**，`.artifacts/presentation-final-play.{log,xml}`。包含可选真实角色捕获、实际技能点击、双向九技能、暂停、夹攻时机及生命周期回归。
- 截图与角色姿态数据：`.artifacts/presentation-final-captures`、`.artifacts/presentation-final-character-captures`。源图播放夹具保留编辑布局中的静态等级标记；真实游戏仍由60级敌人数据生成，不用夹具截图推断实体等级。
- 模块依赖检查：17个程序集，0错误。中文交接文档及变更路径检查通过；用户原有数字贴图 `.meta` 与 FoundationFont 修改未纳入本次提交。

- 最终可见背景截图专项：`.artifacts/presentation-visible-hatch.xml` 1/1通过；在原始fadeIn接近完成时截图，已查看拉斯与梅赛德丝S3，普通信息条保留，速度线恢复明暗层次。未拿淡入零透明时刻当验证画面。
- Windows x64 Mono 诊断包构建成功（`.artifacts/presentation-player-build.log`）；本机 RTX 5080 / D3D11 实播三角色九技能、2场、12次真实命令、3次敌方动作、1次实际夹攻，成功且无探针错误。运行 ID `00431cc37e264e398cf7a03954c3391c`。
- 实测可操作阶段 2288 帧：P95 **17.370ms**、P99 **18.163ms**、最大 **34.784ms**，超过100ms **0帧**；不删除首次操作峰值。运行时到可操作 **5886.1ms**，外部进程启动到ready文件观测 **6748.1ms**（100ms轮询分辨率）。与前一轮性能基线接近，未见此次混合和Shader修复造成百毫秒卡顿回归。
- 原始性能证据 `.artifacts/presentation-player-run/{report,ready,process-start}.json`；程序 `.artifacts/battle-performance-player/AstralOath.BattlePerformance.exe`，手动启动可试玩，传 `-astral-perf-auto` 执行诊断。它是独立Mono诊断程序，正式 IL2CPP 母包及 Android 本轮未执行。没有部署服务器或自动追踪国际服版本。
