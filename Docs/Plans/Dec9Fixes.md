# 12 月 9 日修复与验收安排

用户要求本轮全部处理、自行判断问题、不再问询，完成验证和文档整理后关机。已取消与另一聊天的协作。当前六份字体、材质和导入设置保存在 `.artifacts/Dec9Fixes/WipBefore`，不作为本轮默认提交输入。

## 修复范围与验收行为

- 萝菲召唤 S3：按用户截图和原始动画逐帧比较右侧边界，修复实际额外裁剪；接入原日文技能语音并验证循环、暂停和关闭。
- 升级弹板：定位实际 Windows `RankUpPlayback.Step` 空引用，验证多位等级、intro 到 loop 和关闭；竞技场双方 Rank 复用个人资料的艺术字。
- 购买提示：真实购买关闭后图标仍然可见、生命周期独立，播放已有原奖励提示音。
- 图集：审计 Unity 2022.3 的 V2 设置和所有项目 Unity 图集，将散项收集改为文件夹收集，保留 GUID、切片、依赖与打包所有权。骨骼源图集和字体字形页保留各自格式。
- 通用图标：金币、天空石等跨界面道具图归 Common；移动原 meta，更新作者、工具与路径映射，稳定加载地址不变。
- 加载提示：业务立即发起，350 ms 内完成不显示加载文本；慢请求才显示，关闭、取消和新请求不能遗留旧提示。
- GM：角色和物品使用真实方形图，添加后保留滚动和选择；中文可搜到全部企鹅；新增只解锁本人竞技场目标关卡的操作，不伪造通关、不补发奖励。
- 资源校验：记录阶段耗时，优化重复工作或阻塞；签名、路径、哈希和受损修复保持。
- 回放：服务端保留完整战斗，冷端可以取得对应签名资源；上一操作和下一操作都只移动一步并停留，不跳到当前开头或末尾。

## 已取得的实际依据

R67 Windows 日志 `.artifacts/PackageR67/NativeLogin.log` 有持续 `RankUpPlayback.Step → Render → SkeletonPlayer.Tick` 空引用。Editor 分阶段播放三个测试通过，尚不能据此宣布原生问题解决。

第一次 Unity 编译被新测试的 `CanvasRenderer.GetMesh` 参数错误阻挡；修正后，`.artifacts/PreviewApiFix/Dec9PlayRed` 实际八项：升级三项通过，GM 三项和购买无声音真实失败。购买图测试因过了提示寿命失败，不计作图标缺陷证据，已另修夹具复测。

萝菲三种输出比例的真实 S3 图形诊断通过，已导入 30 帧与源 WebP 像素相同。源图本身存在透明右边界；仍需比较实际画面，不能靠随意移位冒充裁剪修复。图片与调查在 `.artifacts/RaviPreviewFix`。

当前 Unity `m_SpritePackerMode=5`，已有 `.spriteatlasv2`，但 Common 作者仍逐个精灵加入 packables；本轮需进一步改文件夹所有权与生成入口，而不是仅改扩展名。

回放记录 44 实际已在 MySQL，含四帧磁带，归档 ID 与 R67 相同。截图的禁用行为是客户端入口问题，后续仍需实证冷端路径；不能把服务端记录误称为仅本地保存。

## 交付状态

本文件记录调查和计划，不代表上述修复已完成或已打包。实际结果、精确版本、文件位置与未验证边界将在本轮交付文档汇总。

## 阶段实测

### 升级场景假设的反证与磁盘处理

调用链确实在 Returning 回调中创建升级弹板，随后才由 `BattleOnlineLaunch.UnloadAsync` 选回主页并卸载战斗。但 `SceneRed1` 原始结果显示隐藏 stage 的 scene handle 是 0，卸载后 stage、camera 和五个 mesh 全部仍存活；两项失败发生在额外的 scene 身份断言，并非升级空引用。移除该无关规范断言而保留全部真实渲染、intro→loop、亮像素与释放要求后，`Dec9SceneObserve` 旧产品 3/3 通过。该假设不能当作已定位根因，原生 R67 的异常阶段仍须诊断。

R68 诊断构建 `hot-v68-e56868376b7e4265a2d35131bbf783c0` 真实 exit0。正常 `PackageUnity` 的峰值包含 outer payload、child payload、child 签名副本及最终副本，约为 `2F+4R`，本次约 21.93 GB；不能只按最终 7.33 GB 估计。签名失败未分发。自动审批拒绝删除失败 pending，原目录不动；更窄的恢复操作仅删除1192个逐 SHA 等于正式 build 的 unsigned 工作复制，保两份 provenance、唯一身份和子签名。另退休已完成旧项目的明确缓存，保80份 AOT、源与所有历史签名归档。收据在 `.artifacts/Dec9Delivery`。

`Dec9EditGreen1` 实际 35/35：目录图集与依赖 8、Rank 字体 2、共享加载提示 8、摘要安全 15、完整实存摘要性能 1、萝菲语音资产合同 1。相同 1043 文件、7.33 GB 完整校验在 Mono 由 42,879.493 ms 降到 4,132.4944 ms；不跳哈希，原生启动收益待测。

`Dec9PlayFinal1` 实际 30/31 通过，唯一失败是新截图工具将 Unity Rect 交给 JSON 递归序列化的夹具错误。该工具修正后 `Dec9TowerVisual` 独跑通过，产生三个比例、Rank 2／70／150 共九幅图。升级 Editor 演出与真实 R67 资源清理重开均通过，但原 Windows 升级空引用仍需原母包诊断，不算已修。

萝菲真正裁剪发生在召唤海报动画的方形离屏视口，不是技能 CUTIN：实际右侧超出相机 0.1213。保原人物中心、1701 设计高度与视场，只拓展离屏视口宽高比到 1.3 后，三比例完整 idle 周期不再发生内部硬切，伊赛丽亚保持原取景。语音通过原 FMOD S3 日文库回调，实际键 `voc_c1019_sk3_1_1`，暂停不重起、关闭释放；不是人工听音回执。

真实钱包关闭后旧 Sprite 已释放的购买图标问题已 RED→GREEN；提示拥有独立素材租约，同帧开／关图标的像素差可见，奖励声音按原资源取得一次、关闭释放一次。GM 企鹅搜索、滚动保留与真实方图已通过，但方形整卡网格仍在继续完善，不能把小方图整行当最终要求完成。

两个独立 HTTP 客户端读取记录 44 的完整云端数据相同；实际挂 R67 媒体逐步复现完整快照、结果及终局回退已通过。默认 Unity profile 另复现确定故障：准备好的签名端与默认 API 同为 7728，却被旧排除条件屏蔽，导致静默进入无历史资源 provider 的模拟模式。两种默认／显式同地址入口测试真实失败，正修该连接选择；不能仅靠开放回放按钮宣称 Editor 跨端已通。

独立 MySQL 33593 的 GM 两项由真实失败变为通过，确认跳关仅解锁本人挑战目标，不伪造首通或发奖励；临时库及凭据已清理。实际玩家 33591 未改。原始 TRX 与哈希记录在 `.artifacts/GmUsability/Database`。

为准备原生验证，仅退役 p66／p67 中与保留签名归档逐 SHA 相同的重复 bundles，16 份未分发小报告已另存并验哈希；原母包、AOT、客户端、源码和全部签名历史回放资源保留。回收约 14.17 GB，收据 `.artifacts/Dec9Fixes/BuildRetired/Receipt.json`。

## 12 月 9 日原生构建与升级资源生命周期补查

最终源码 0f90c282 的公开 Foundation 运行 48183932336 实际 Success（14m38s）。新最小母包 Unity 实际 exit0，App0.2.2、内部资源69、baseline ed2b040191a8426f9b3bce1d7aa74716，完整80 AOT与实际报告58图集已核。外围 PowerShell 包装未设置 LASTEXITCODE 而误退出1；保留真实原生日志及包装失败，按真实 completion/exit0补回执，不重写失败事实。后续脚本改为独立子 PowerShell，以真实退出码记录。七项导入／材质／URP／设置差异已逐字节和固定版本源码复核并由协调者明确批准，非笼统称为空白格式。

RankCombined1 的四项实际图形测试为3通过／1夹具失败：同一 R67 provider 自然播放实际43、真实 SocialPanel/RankUpBinder、Returning 后卸载及生产清理、继续渲染3.5s、Continue一次均通过，亮像素8651，无错误且舞台释放。显式全局资源清理及 EditorSimulate 清理时，生成 Mesh/Material 虽原 HideFlags 为0仍存活，因此不支持随意补 DontSave、SceneMove 或 null guard。仅离线无 global 例在 intro 最初透明帧取图为0而失败，所有对象仍存活且无 NRE；夹具将改为等待原时钟自然显现，再单例重测。

此处还区分真实路径：普通 Player CleanupAsync 只调用 package.UnloadUnusedAssetsAsync；服务层全局 Resources.UnloadUnusedAssets 限 EditorSimulate。SDK 历史包 DestroyAsync 另会发起全局清理且不等待其 AsyncOperation。新的原生43→Rank→历史关闭及44回放仍需实际执行，前述 Editor 负例不能证明原 Windows 根因已解决。原日志1826次 NRE 与唯一Play栈、实例状态／骨骼版别2.1→3.8及解码缓存审计均保留，未编造根因。

## 原生复现：战斗卸载销毁升级舞台（修复验证中）

资源70的真实Windows复现现已取得：原记录43 Returning期间舞台、相机和4个网格存活，战斗卸载后全部销毁，随后 `RankUpPlayback.Step` 在 `step.emblem.tick` 持续空引用。Editor的HideAndDontSave隐藏场景行为此前掩盖了错误归属，不能继续将其只记为‘未复现’。修复将独立升级舞台显式归入输出UI所在场景，保世界坐标、投影及资源scope；场景归属断言恢复为必要回归。当前尚未完成修后Editor／原生验证，资源70不是本问题的完成版。

原始证据：`D:/AstralOathData/C166921bd/RankAfterBattle.json` 及 `.artifacts/Dec9Delivery/SmokeRun166921bdd0ce4ed5a414d852a1092941/Cloud.log`。此前3轮开发验收输出目录／路径长度及隔离状态恢复单独保留，不与本次真实产品失败混淆。用户已取消关机。
