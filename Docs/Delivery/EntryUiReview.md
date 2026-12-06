# 12 月 2 日入口、共用界面与回放复核

## 本轮继续核验的实际结果

以下是 2026-12-02 至 03 的历史验收。主工程曾在 Editor AssetDatabase 模式走通资源检查、标题、签到和主页。Windows 宿主曾成功下载 Hot60，随后因回放提示文件校验跨出内容根并错误拒绝系统目录联接而中断。故障构建已退役。原始回执分别位于 `.artifacts/entry-filter-review/MainEditorFinal/Receipt.json` 与 `.artifacts/battle-record-review/DesktopColdDiagnostic.log`。后续版本的签名包和分发状态以 [项目状态](../ProjectStatus.md) 为准。

本轮仍在实施与验收。当前已分发入口仍为 R59；先前 `44e6372f5edb4a0bb1bddc2707612963` 是已撤回的未分发候选，不是这轮最终交付。关机指令已取消。

用户追加询问前置版本号后，本轮正式候选改为 **App0.2.0 / R60**。项目PlayerSettings、构建默认值、保存/加载与命令、最低版本准入及交付合同统一；旧本机UserSettings不能继续把项目版本压回0.1.0。版本两项真实红加保存动作一项真实红已留存，`AppVersionGreen`4/4包含这三项及回放参数回归；包装合同`R60VersionReview`先78项37过41失败后78/78。旧R59/App0.1.28与本轮已失败的0.1.29尝试保留原身份，不改历史证据。

种子首轮在`ReplayArchiveBuild`的Yoo参数检查阶段因ErrorCode114缺BuildinFileRoot失败，未生成完整母包或签名发行。`ReplayBuildRed`真实1败后，将未使用的内置根放入该归档自有构建缓存，仍保持CopyOption.None，修后真实1/1。`FinalSeed59Error114.log`保留；不完整输出621个bundle已核绝对路径、无链接后回收，26个source原文件及全部bundle SHA在`FailedSeedProof`保留，明确只是证据不是可运行备份。之后0.2.0种子母包已真实完成：build `db79f19e656d4fcba3910ea915e48b8a`、baseline `1256d1224d1e4e0c99cca32928afefe2`、Minimal内置content0；签名内容59包含Foundation/ReplayArchive两实际命名空间，626个签入文件，清单SHA `cd1420ea3045d3256b74e14ba735fe5a59aa71b110f2b9c0c1877610a27bf248`。独立Release Verify通过；它是历史种子，不是最终R60或已分发包。

21时最终图自检继续：帮助滚动条5Edit与8Play通过，灰字/CP原图/胶囊与实际缩小后，`FinalUiRun`10/10无跳过；七筛选图、邮件六奖励与Home获得板已逐张独审，未见新增遮挡、溢出或字芯问题。升级结果普通字体偏左及两位数字步距另经实际新图退回修订，原红和最后合同/图形证据各自留存。原片弱化图标偏橙红、当前原源图偏亮红，以及原获得板下层虚化、当前清晰，仍是已知差异，不将整幅标为完全相符。

主/镜像link.xml的Identity保留声明曾不一致。实际种子stripped-aot/AstralOath.Shared.dll与母包baseline.complete.strippedAssemblies对应，七属性getter/setter、Required DataMember及DataContract均在；母包自身Backup目录的IL2CPP cpp含七setter正文且CodeGen已注册。`SeedIdentity.json`和可重复的`CheckSeedIdentity.ps1`保留精确SHA/行号，排除「漏link导致七setter被裁剪」前提；协调者将Main声明同步镜像，未改写旧母包或重贴其身份。真正Native反序列和历史冷下载仍需执行，不能用静态证据代替。

12月2日17时最终生成复核：`FinalGeneratedEdit` 为36/36；`FinalBannerGpu` 图形20/20，包含公共横板原生/分数缩放、五种既有混合与裁剪、真实Home下层显示夹具、装备预览六项及相邻装备五项、实际7868账号的三技能选中截图。原生尺寸白带17/58保持原值；580源高按5/3缩放的独立原图gamma预乘双线性参考最大误差由真实红74降至2，平均0.3491。它只证明被测线条/过滤，不证明任意背景逐像素一致。`FinalSkillAfter` 已实际打开，三张技能选择均显示胡萝卜和金币，修前 `SkillGoldRed` 因旧搜索键找不到重命名金币而失败，新生成通过36项中的对应合同。

`FinalFilterRun` 实际9项中8通过、1跳过：82项源顺序/原图、Home六态、Alpha/Beta过滤、状态保持/关闭、真实英雄筛选通过；两药源角色专用夹具未提供，不能写成9/9或两药本轮通过。六张 `FinalHomeFilter` 已逐张与原76.6/88.7/99.872/101.928/102.956/104.8秒比对；未实现项保留原位置并禁用。新增帮助滚条仍在核官方Cocos源图，最终Native/打包未执行。

最终打包采用真实两版本：全新0.2.0最小母包种子59，再以同一新baseline构建签名Hot60。测试记录由种子59实际归档生成，最终60加载其历史资源；不复用R59旧母包、不改构建编号冒充旧档。R60包装合同正在扩为显式母包根与内容根，最终版本仍60，实际构建/签名/切服结果后补。

## 原版依据

用户录像 `Screenrecorder-2026-12-02-08-53-34-941.mp4`，文件名日期 2026-12-02，录制画面 App1.0.1023/R23；没有独立发布日期。原文件 SHA256 `9fe9a2ab683507fb99940df3b700d55685f9b2a470b0a683d83768380b2bc562`。原片 2608×1200，左侧144黑边，有效2464×1200；按可见原速采样，没有据采样间隔编造原动画曲线。逐状态参考、原帧及时间戳在 `.artifacts/entry-filter-review/Reference.md`、`Native/Receipt.json`。

- 登录0秒、签到10–18秒、获得提示21.52秒。
- 筛选72.7/76.6秒、能力值88–93秒、套装与技能效果98–121秒。
- 原帮助132.8/136.6/140.8秒；第二项切第一项的人物拉近149.475–149.845秒。原片此处是冒险家拉斯，测试账号是拉斯，不能将不同人物整体叠图差异称布局错误或完全相同。
- 邮件163–187秒、物品说明181.4秒、背包197.5/201.6/209.66/213.7秒。201.6秒已明确录到推荐整理，不能再沿用旧轮未录到的免验说明。

技能强化背景另核原 `unit_skill_renewal.csb`，英雄四周渐变核 `hero_detail_base.csb`。只读源摘录、原图及测量见 `.artifacts/hero-ui-followup/SkillBackdropReview/Assessment.md`。

## 已取得的实际证据

源基线 `e4ec2c08` 加本轮尚未提交的改动；最终源码和交付包尚未固定。以下通过均只限列明环境，不能外推为 Windows 新包通过。

1. 登录真实失败用例1/1 → 修后6/6：开发登录与正式账号都等待带动画的「轻触画面开始」，点后才进入主页。证据 `EntryRed.xml`、`EntryGreen.xml`。自动化入口仍显式区分，不跳过交互分支来冒充验收。
2. 共用预制 EditMode40/40：装备圆按钮、原背景图片与几何、筛选、帮助目录与板、签到音频合同、战斗记录预制与磁带检查。证据 `.artifacts/entry-filter-review/UiGreen.xml/.log`。
3. 图形 PlayMode 首轮14项10过4败，修正后14/14：镜头往返/打断/非缩放时间、筛选持有状态与真实英雄上限、帮助翻页迟到图片/关闭取消、签到单次日语/领取声与父令牌取消、实际GPU透明混合及两种裁切。证据 `UiPlayGreen.xml/.log`（失败保留）与 `UiPlayFinal.xml/.log`。
4. 隔离账号只读4/4：实际第二项默认高亮、第一项等级经验共用位置、三个技能选中和当前数据筛选。证据 `.artifacts/hero-ui-followup/BackdropFinal.xml/.log`、同名图目录。该批图早于最终彩色遮罩preset，不冒充最终色彩截图；顶栏横线是该夹具未绑定登录钱包，不能用其验收完整顶栏。
5. 回放后端扩展到独立 MySQL 副库761/761，无跳过；不是主库切换证明。数据库38迁移新增两表，保存权威起始状态、完整事件磁带、配置、版本和模拟战服务端等待时间。新开战要求客户端实际签名资源身份，旧房间在部署换版后不推进也不改贴新身份；历史查询无需当前版本头。见 `FullAdmission.trx`、[服务端模块](../../Server/Host/BattleRecords/README.md)、[实施方案](../Plans/ReplayRecords.md)。
6. 本机切换保护夹具从55项扩展为59/59，归档文件服务18/18，旧55项仍保留。旧R59 DLL在38副库迁移noop及正常SELECT、全部76表含日志摘要前后一致；证据 `.artifacts/hero-ui-followup/R60SchemaReview`、`ArchiveFeedReview`。尚未在主库执行038，不能把夹具当主库或新包已分发。

## 自检发现及修复依据

- 实际截图发现装备底部三个图标赋图后仍是disabled；已显式enable并加入共享按钮断言。此前测试只查sprite不查enabled，不能保留旧通过结论掩盖缺图。
- 原黑色alpha204直接按Linear混合，白色衣服处显示约124，原gamma合成应约51。新增仅用于原渐变的SourceOverlay，白底及裁切实测通过。深色RGB8/14/23经Canvas量化后再次转linear会出错，改用共享原RGB vector preset。任意彩色底的固定混合仍是有界近似，不能称全画面逐像素等同；实测最大/均值保存在镜像工程 `.artifacts/hero-ui-followup/SourceOverlay/*metrics.json`。
- 名字排序第一轮用中文名字断言特定顺序，Unity Mono与Windows ICU排序表不同。保留生产按中文Culture比较；界面接线回归改为Alpha/Beta，避免测试夹具依赖不同平台中文表。中文拼音顺序尚未独立验收，不能把这项替换说成已证明跨平台同序。
- 通用奖励提示真实红3项（缺控件），20套装项真实红1项（缺set.attack）；证据 `NoticeSetsRed.xml/.log`。新的Common奖励板仅接收显示数据，不发奖励、扣款或伪造友情点；原版友情系统未在本轮扩展。

## 新增与修改入口

- `Assets/Game/Bootstrap/EntryFlow.cs`：登录后等开始页。
- `Assets/Game/Common/Res/Materials/SourceOverlay.shader`、`SourceSkillInk.mat`、`SourceHeaderInk.mat`，`Assets/Game/Editor/SourceOverlay.cs`：原渐变透明度与原色。
- `Assets/Game/Editor/ArenaUiBuilder.HeroGrowth.cs`、`HeroRosterLayout.cs`：右板多层原图、四周与底部前景、三个嵌套RoundActionButton，GUID `2e94421ed673b6548935b924019b7b71`。
- `Assets/Game/Modules/Home/Scripts/HeroRosterPortrait.cs`、`HeroInventoryBinder.Growth.cs`：第一/第二项连续镜头。4.5→2.88是按可见构图拟合的项目相机单位，不是原CSB字段。
- `Assets/Game/Common/HotUI/RosterFilterControls.cs`、`ArenaUiBuilder.RosterFilter.cs`：共享多选和可用性。沿用HeroRosterFilter GUID `35a816b11720e7641839f3379fefda41`。
- `Assets/Game/Modules/Home/Scripts/HelpCatalog.cs`、`HelpPanel.cs`、`HelpPanelBinder.cs`、`Configs/HelpCatalog.json`；`StartupNavigation.Help.cs`按页面导航原类别。505原图按页独立加载，缺失旧活动资料如实列明，见[来源](HelpSource.md)。
- `Assets/Game/Modules/Home/Scripts/MerurinAttendanceBinder.cs`、`MerurinAttendanceArt.cs`、`Res/Sounds/Attendance`；`Tools/Attendance`记录8条最小PCM来源与重现。语音选择独立于中文文本。
- `Assets/Game/Common/HotUI/RewardNotice.cs`、`RewardNoticeBinder.cs`、`ScopedUiAudio.cs`及 `ArenaUiBuilder.Pop.cs`：580原高度通用横板、共用头像/物品、取消与音源淡出。
- `Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.Records.cs`、Arena/BattleScene回放类与 `Server/Host/BattleRecords`：读取记录与只读播放，分页默认20最多50，不逐帧发送战斗指令或再发奖励。

## 未完成及下一步

### 新截图发现及实际修复回执

- 帮助板曾只建 Binder 而未显示真实 View，实际照片为空；`HelpVisibilityRed` 保留失败。已补 `OpenScoped`，关闭用 `BindBack` 等待淡退结束，避免隐藏后按钮令牌取消导致回调丢失。
- 原图重命名后 `FindAssets("token_gold")` 查不到 `TokenGold`，导致签到图池全空和背包金币图标缺失。改为规范文件标签搜索、同时验证原身份；五种货币显式绑定。`MailCurrencyRed` 14项6过8败，修后 `MailCurrencyGreen` 17/17（含资源所有权）；实际背包再次读取的物品ID和材料数量保持。
- 签到首次打开在 `view.Show` 前播放声音，真实注册视图是 inactive，helper测试曾掩盖该问题。`AttendanceOpenRed` 预期问候1次、实际0次；移动到显示后，实际 Open 回归已通过。当前音频生命周期测试静音，`CalendarReceipt.json` 明示 `listeningVerified=false`，不等于听感通过。
- 邮件关闭提示实际照片过暗，原因是原顶点透明度以外又乘一次 SDF FaceAlpha。`MailCloseRed` 两条真实失败保留，不能只凭此前布局/字段测试通过称图像相符。
- 战斗记录真实列表/结果/控件截图在 `ClientReview/After`。结果背景白色锯齿来自原116图错误 cap40；原CSB为cap54。8项几何回归先3过5败，修后8/8；原标题/按钮压框、回放底栏裁字亦已修。最终原生场景仍待验，不把独立控件黑底照片称完整战斗回放。
- 回放分页按钮曾被 GameButton 的 finally 恢复为可点击，导致最后一页下一页重新启用；新增可选状态回调供分页 Binder 使用，实际 `PageGreen.xml` 1/1通过。默认其他按钮行为不变。
- `UiCaptureRound2` 全部50项40过7败3跳过。4败为本轮新截图夹具未走规范资源路径，另3败为被宽泛筛选误纳入的旧装备夹具（未等通用淡入、反射构造参数落后）；已分别修夹具，待重跑。不删除失败日志、不放宽像素阈值，也不把该批写成全绿。
- 用户再次指出获得横板差距后，重新核其原PNG和三个入口。原片的心形/场景纹理由下层主界面透出；此前独立纯色截图底层缺 Home，属于证据夹具缺口。同时横板在 Linear 环境重复明亮、旧成长结果额外黑底等问题仍需统一修复并逐图比较，不能仅换报告文案。

### 资源、版本与退出顺序

独立归档包、同源可信下载和 `active-release` 保持已有25/25针对性验证；准确证据 `ArchiveProofVerified` 测的是实际主指针文件并使用跨端口重定向陷阱。正常退出先等场景卸载，再清页面作用域，最后关归档；卸载失败保留句柄供重试。已有真实失败再绿的退出顺序回归，但尚待新母包真实 Bundle 加载/退出验证。原播放器运行旧规则造成的新记录身份混淆已通过准入限制处理；不能仅保存一个服务端当前版本字符串就宣称完美回放。

### 已撤回候选的空间清理

最终双包构建前D盘只余约24.70GiB，低于规划预算。已逐项核对入口SHA和运行进程、验证绝对路径不越出工作区，并封存源码快照、AOT、清单、签名、索引、尺寸及小文件SHA后，精确移除未分发44e/5e81完成树、44e签名payload及两份旧母包专属fb缓存，释放约13.43GiB；当前R59/R52、数据库、Library/Bee及共用缓存未动，5e81完整签名内容仍保留。实际回执在 `.artifacts/hero-ui-followup/RetiredProof/20261202T063442Z/Receipt.json`，清理后可用40937332736字节。封存证据不等于保留可运行回退包；此前指向被退役候选的文件位置仅作历史身份说明。

### 截图夹具与当前实际页面

`UiCaptureRound3` 37项36过1败；剩余旧装备夹具又漏等第二次真实淡入，已补等待，待复跑。此前独立 `filter-default/sets` 图使用默认模拟战变体，不是Home中带实例覆盖的共用筛选，不能据它验收主页。重新接实际Home Binder拍摄，同时发现真实禁用样式把透明点击面染成灰块，以及套装原图cap不符；这两项按实际源与红测继续修复，原图不删除。新增GPU测试曾因新meta有33位无效GUID被Unity忽略，该轮不能算GPU执行；已纠正从未有效导入的新元数据，正在补实际像素回执。

最终深色背景、连续镜头、Help/Filter/Reward板和邮件/背包新图仍需逐张自检并更新可打开HTML；邮件新增发现的三项差异、推荐整理待修。签到原事件渲染曾静音，已从原bank具名样本验证并提取四cue与四日语声；波形相关不能代替人工听验，原音、修前与修后连续视听仍须分别记录。

回放跨资源版本不能用当前素材代替。现有Foundation包内部Bundle身份不能靠重命名manifest隔离；实施独立签名ReplayArchive资源包、同母包/哈希/协议检查及释放后重开测试。旧R59没有新磁带，不编造历史回放。当前全部新内容尚未最终打包或分发，仍需真正签名构建、数据库恢复演练、原生冷启动/退出重开、两种战斗完整回放、截图HTML与版本一致性检查。
