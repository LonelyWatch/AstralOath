# 副本备战资源地址修复

日期：2026-12-12。用户在 Windows 资源72进入副本准备队伍时出现 `YooAsset monster/art: The location is invalid`，旧菜单先关闭而新页加载失败，最终仅剩底色和GM入口。

## 原因和源码修复

实际R72 Foundation清单有2131个地址、2085个bundle，但没有 `monster/art`。原怪物索引资产及GUID存在；作者没有登记collector，构建必需地址表也漏掉它。原AssetDatabase界面夹具不能证明发行资源可加载。

`DungeonCollect.Synchronize`在HomeArena按路径/GUID确保唯一索引owner，重复或错误归属拒绝，复用既有非PNG显式UserData地址规则及PackSeparately；没有重建怪物或修改GUID。`ArenaUiBuilder.Assets`补必需地址，现有正式构建Validate因此能拦缺包。`DungeonUiAuthor.Generate`保存资产后同步收集配置。正式Unity生成的collector仅增加8行，其他配置字节保留。

## 实际验证和分发

- 原代码真实EditMode回归失败：唯一collector预期1、实际0。此前一次测试编译错误另存，不计作业务失败。
- 修后真实YooAsset Collect/BuildMap检查5/5通过，覆盖地址唯一、同步幂等、索引12个怪物依赖，以及既有公共编队图集与普通预制依赖。
- 证据：`.artifacts/DungeonReadyFixDec12/Red2`、`Green`、`Review/MonsterAudit.json`、`CollectorAdopt.json`。
- 原生输入6097项与资源72母包完全相同，正式CheckCompatibility退出0。采用母包原运行时源码46829e7和本次174f0d12c生成的唯一collector数据；本次新Editor作者／测试源码不冒充母包输入。冻结2343份代码构建前后SHA零漂移，来源组合明确记录于`SourceComposition.json`。
- 正式HotWindows资源73构建退出0，原母包仍为App0.3.0／`c18025ecb0d3497dabee97db3d285dc2`，新归档为`154d2b9d8dde4ee2a503e38be96dfe41`。实际Foundation清单地址2131→2132；新增`monster/art`唯一，原meta GUID不变。
- 最终构建审计Passed，12个怪物的模型、立绘、骨架和纹理均可解析；16个实际依赖bundle共280196133字节，尺寸／MD5／CRC全过，162条报告传递依赖均在运行时闭包。不是Native渲染12个怪物通过。
- 正式PackageUnity签名及独立Release Verify退出0：2260文件、7776192892字节。实际Foundation新增或变化bundle合计9671250字节，旧缓存可复用；客户端显示的实际下载量还包含元数据。没有重打Windows母包或Android包，也没有改写旧R72签名分发或客户端ZIP。
- 旧脚本严格核身份后仅停止原已登记API／Feed；新版本脚本真实重启Host，设置新PresentationArchiveId，并接入5399资源服务。API7728、当前QA克隆库33594配对正常；MySQL没有停止、迁移或重建，玩家数据不动。不能只改服务记录stamp，旧Host的归档身份是构造时固定的。
- 原`PackageDec12/Launcher/StartR72.cmd`保留入口位置，实际改为经过逐层SHA固定的新`LaunchClient73.ps1`／`ServiceStarter73.ps1`。母包Delivery72／32个客户端文件仍独立验证；当前SignedReceipt73与新归档单独验证，不把旧客户端伪报为新母包。Editor默认描述符同步资源73，仍使用原母包baseline。完整新启动校验链VerifyOnly退出0，没有替用户启动或关闭客户端。
- 新资源已接入本机。操作为退出当前窗口、用原一键启动重开；下载后若提示退出重开，须再次重开才加载新业务。当前运行中的旧进程不会就地换程序集。用户实际备战画面及更新后截图尚待确认，未标记Native入口／玩法／视听通过。
- 独立风险保留：全局WindowCoordinator沿既有先释放旧页的契约，任意新页资源失败仍可能留下空页。当前不把此单一漏包扩大为全局导航重构；详见 `FailureReview/FailurePath.md`。

本次是资源寻址故障，不改布局、字体或演出；原版像素／音效比对不适用。Native验收必须使用实际签名资源，Editor通过不替代实际客户端复验。

## 文件与证据入口

源码位置：`Editor/DungeonCollect.cs:16`唯一收集项、`Editor/ArenaUiBuilder.cs:91`必需地址、`Editor/DungeonUiAuthor.cs:50`保存后同步、`Tests/EditMode/UiAtlasBundleTests.cs:16`真实构建图回归；`Modules/FoundationDemo/AssBunCollecSett16F1.asset:486`为正式生成的8行。同步三个模块README、ChangeLog、ProjectStatus及HotUpdate当前发行状态。没有纳入用户Unity导入产生的字体、材质、meta及既有未完文档改动。

本机全部记录位于`.artifacts/DungeonReadyFixDec12`：`Review/FinalBuildAudit.json`、`HotCompat`、`HotBuild`、`Sign.log`、`Verify.log`、`SignedReceipt.json`、`Activation.json`、`EntryVerify.json`与日志。构建审计SHA为`78ccc7c5764a5c841317c0777981797831db2bed2a34c71bff662b5d3021c6a7`，实际Feed清单SHA为`13d9081f20c2569986d72d12630c0162004da320cd7826a752071677f52816f5`。当前签名release为`.artifacts/releases/hot-v73-154d2b9d8dde4ee2a503e38be96dfe41`。

生成及签名占用均留有真实空间检查；仅退役本会话可重建且与完整签名release逐SHA相同的重复staging约11.14GB。完整母包、AOT、R72/R73正式release、原始构建和来源／签名收据均保留，详见`StageRetire.json`与`PayloadRetired.json`。没有清用户Unity缓存、玩家库或只读来源。

原始完整故障图已保留为`.artifacts/DungeonReadyFixDec12/UserBlackScreen.png`；没有用Editor夹具截图冒充修后的实际客户端。
