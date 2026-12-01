# 竞技场普通战与梅露铃签到

## 原版依据

本轮使用用户提供的 2026-11-29 录屏 `Screenrecorder-2026-11-29-11-20-15-386.mp4`。录制分辨率 2608×1200，去除左侧 144 像素后，以 2464×1200 比对。原作客户端发布日期、录制倍速和角色皮肤版本无法由画面确认。

- 00:14 显示 4 行 7 列日历，第 1、2 天有绿色勾，下方写累计 2/28。第 7 天为花，第 14、21 天为两种票，第 28 天为银河书签。录屏未展示全部物品的详情文案。[签到原帧](../../.artifacts/arena-entry-fix/reference/frame-14.jpg) · [物品比对](../../.artifacts/arena-entry-fix/reference/attendance-art.jpg)
- 01:34 是对手列表，01:43 是编队搜索，之后可见队名、上阵下阵、交换阵位和战斗开始按钮。原布局的队伍底板引用 `_box_blue2`，分隔线用两段 `_bar_4`，队伍战力引用 Dinmed。[关卡原帧](../../.artifacts/arena-entry-fix/reference/frame-94.jpg) · [搜索原帧](../../.artifacts/arena-entry-fix/reference/formation-search-103.jpg) · [改名原帧](../../.artifacts/arena-entry-fix/reference/rename.jpg) · [布局节点](../../.artifacts/arena-entry-fix/reference/nodes.txt)

## 原因与改动

R52 的现场记录显示，服务器已接受出战第 1、3、4 位的请求，并返回战场。客户端把人数与最高阵位编号比较，开战前即返回错误。修复沿用服务端的真实阵位，玩家保存的队伍无需重排。关卡挑战使用普通战入口，关卡首通、经验、奖励仍由服务器判定，胜负动效、明细和退出与模拟战共用。迁移 028 移除快速战斗标记，保留既有结算和历史行为记录。[现场复现](../../.artifacts/arena-entry-fix/manual-http.json) · [战斗模块](../../Assets/Game/Modules/BattleScene/README.md) · [关卡服务](../../Server/Host/ArenaTower/README.md)

备战名单沿用英雄卡、搜索与筛选预制。已选关卡的敌方头像可打开公共英雄资料。选中的队伍可改名，输入之后确认保存，取消可重新打开。选择场上角色可以查看资料、下阵或移到其他位置；队伍战力与站位随操作更新。[客户端与预制](../../Assets/Game/Modules/Arena/README.md)

日历 28 格全部嵌套同一个 `MerurinAttendanceDay.prefab`，签到与邮件附件复用同一个物品详情预制。每个服务日可自动领取一次。漏签保留累计进度，领满后下一次签到开启新周期。这些跨日规则是项目设定。迁移 029 新建领取账本，当前玩家与区服的奖励和操作记录在同一事务中提交。后续迁移 030 将原 R54 的 JSON 配置替换为两张服务端数据库表。[现行配表说明](../../Config/Attendance/README.md) · [服务端及跨日规则](../../Server/Host/Attendance/README.md) · [日历预制](../../Assets/Game/Modules/Home/Res/Prefab/MerurinAttendanceDay.prefab)

## 验证记录

服务端全量回归覆盖并发、重试、跨日、满 28 天、奖励余额、改名边界和失败时整笔回滚。隔离发布服务再次以实际账号请求验证同日重发仅增加一格，旧快速路径返回 404。改名框首次打开后取消并重开曾丢失按钮绑定，新增回归复现并修复；联测覆盖了取消、重开再确认。[服务端全量测试](../../.artifacts/arena-entry-fix/all-server-r53-final.trx) · [发布服务](../../.artifacts/arena-entry-fix/published-service.json) · [修复前的改名用例](../../.artifacts/arena-entry-fix/rename-reopen-red.xml)

最终 PlayMode 12 项和 EditMode 19 项通过。编队 2464×1200 实拍显示两人战力 3,240，校验每个数字及千位逗号实际绘制。对手卡实测 1147×180 像素，参考约 1150×180。换位操作使用来源光圈的实心、粗边和细边三层；原片对照帧的光心偏白，本轮截图为金黄，两帧的动画相位不同。签到已核对首登、活动复看、日期勾、28 格共用预制和书签详情。[竞技场实图](../../.artifacts/arena-entry-fix/visual/index.html) · [签到对照](../../.artifacts/arena-entry-fix/attendance-comparison.jpg) · [PlayMode](../../.artifacts/arena-entry-fix/play-final.xml) · [EditMode](../../.artifacts/arena-entry-fix/edit-final.xml)

结算系统分别以胜利和败北结束一次稀疏站位战斗。两边顶栏资料和头像、结果详情、徽章动画及退出资源释放均有覆盖。录取 Unity 主混音 48 kHz 双声道，胜利 5.98 秒，失败 5.31 秒。胜利使用原录像音段对照；失败参照导入的原音效，原录像这一段只出现胜利。校验包括非静音和与音效源的信号比对，主观听感未独立评分。[胜败画面](../../.artifacts/arena-entry-fix/battle-result-comparison.jpg) · [胜利试听](../../.artifacts/arena-entry-fix/result-audio/victory-reference-then-tower.mp3) · [失败试听](../../.artifacts/arena-entry-fix/result-audio/defeat-source-then-tower.mp3) · [采样核对](../../.artifacts/arena-entry-fix/result-audio/mix-verification.json)

在单独库恢复原库在线备份并演练迁移。原有 62 张业务表的 2,900 行迁移前后逐表核对一致。第一次热更兼容检查定位到母包裁剪掉的 `StringInfo` 调用；改名长度现在以 Unicode 标量计数，客户端和服务端使用相同的 16 个 ASCII 或 14 个含非 ASCII 字符上限。[恢复演练](../../.artifacts/arena-entry-fix/r52-upgrade-rehearsal.json)

## R53 本机试玩与进度

R52 的「独立试玩」入口先升级至 R53，随后由下述 R54 接替，母包保持 Windows 0.1.28。资源端口 5392、游戏端口 7852 和玩家数据库沿用原地址。切换时已停写、备份、验证可恢复性，再执行 028 和 029；逐表核对原玩家数据通过。独立验收账号使用 7853，和玩家库分开。[原试玩入口](../../.artifacts/windows-r52/%E7%8B%AC%E7%AB%8B%E8%AF%95%E7%8E%A9.cmd) · [R53 切换回执](../../.artifacts/arena-entry-fix/r52-inplace-upgrade.json)

完整开发机试玩包 2,481,369,337 字节，含 110 个签名资源文件。SHA-256 为 `f71b8a60fdc98e19c981e6339f17b036e0494dbffadb5eb965948f6831d8f036`。复用母包基线 `4bc3fc1a8d35492697d357f385c98e6d`。[完整包](../../.artifacts/windows-r53/AstralOath-R53-Windows.zip) · [归档回执](../../.artifacts/windows-r53/archive.json) · [服务端最终隔离回归](../../.artifacts/arena-entry-fix/all-server-r53-final-isolated.trx)

## R54 开场行动

R53 在普通 Windows 桌面的 R52 入口完成了 298.5 MiB 下载并提示重启。重启后从同一母包读到内容 53。安装目录的 110 个文件与签名清单逐项一致。第 1 关稀疏队伍实战通过，第 32 关低等级队伍却在进入后的第一帧已阵亡。服务端保存的队伍在 1、3、4 位，初始怪物行动后返回的终局已是败北，玩家提交指令数为零。客户端只保留了开场神器事件，漏播了怪物的实际攻击。使用旧客户端复现，入场预期事件游标为 2，实际是 7。[普通安装](../../.artifacts/arena-entry-fix/ordinary/installation.json) · [R53 胜利实拍](../../.artifacts/arena-entry-fix/native-final/win-20261129-145958/review.jpg) · [第 32 关修前记录](../../.artifacts/arena-entry-fix/native-final/loss-20261129-150201/receipt.json) · [客户端失败用例](../../.artifacts/arena-entry-fix/opening-red.xml)

修正使用服务器已有的开场阵位和连续事件，复用模拟战的技能、受击、阵亡与结算播放。中途重连从当前状态恢复。用完全相同的第 32 关配置分别验证了一级角色开场全灭，以及较高等级队伍在玩家下令后失败。修前两项服务端测试均失败，修复后两项通过。[服务端修前](../../.artifacts/arena-entry-fix/opening-red.trx) · [修后](../../.artifacts/arena-entry-fix/opening-green.trx) · [实机验收账号的开局败战数据](../../.artifacts/arena-r54/qa-opening-loss.json)

R54 版本的服务端 698 项、Unity PlayMode 14 项、EditMode 19 项通过。PlayMode 同时验证了事件队列、零输入团灭、正常胜负、稀疏阵位、签到和编队交互。R54 实录的胜利和失败 WAV 文件与上文已检查的两份 R53 主混音逐字节一致。[服务端](../../.artifacts/arena-entry-fix/all-server-r54-full.trx) · [PlayMode](../../.artifacts/arena-r54/play.xml) · [EditMode](../../.artifacts/arena-r54/edit.xml) · [胜利音频](../../.artifacts/arena-r54/audio/TowerAllyVictory.wav) · [失败音频](../../.artifacts/arena-r54/audio/TowerEnemyVictory.wav)

原启动入口已切换至内容 54。切换时再次备份并恢复验证了 63 张业务表内的 2,900 行数据，其中包括 309 名玩家。本次不新增数据库迁移。原开发机试玩 ZIP 为 2,481,376,149 字节，SHA-256 为 `775066e8b50600f12ef34a154d098f98507e154cc129d2d499347f78b1834250`。[R54 试玩包](../../.artifacts/windows-r54/AstralOath-R54-Windows.zip) · [原入口切换回执](../../.artifacts/arena-r54/r54-inplace-upgrade.json) · [恢复演练](../../.artifacts/arena-r54/rollback-cache-rehearsal.json)

原 R52 入口实际显示 R53 至 R54 的 3.5 MB 增量确认框。自动化操作期间窗口失去焦点，未验证这次前台确认和重启弹窗。转由同一母包内置开发启动模式完成真实下载，在相同 Windows 用户缓存激活 R54，并用母包内置公钥和签名清单逐项验证了全部 110 个文件。随后三个新进程分别从这套缓存加载 R54。[安装与完整性核验](../../.artifacts/arena-r54/ordinary/installation.json) · [增量询问实图](../../.artifacts/arena-r54/ordinary/capture-40976-081504.png)

### Windows 客户端实战

- 第 1 关，2464×1200。服务器受理两条玩家指令，出现胜利徽章，查看战斗明细后返回第 2 关。[实拍](../../.artifacts/arena-r54/native/win-20261129-164621/review.jpg)
- 第 32 关，1920×1080。较高等级的三人队伍活过守方先手，服务器受理七条玩家指令后落败。查看第 28 回合统计并返回，进度保持 31/100。[实拍](../../.artifacts/arena-r54/native/loss-20261129-164709/review.jpg)
- 第 32 关，2464×1200。一级队伍按 1、3、4 号阵登场，守方施放开场技能。我方遭到多段命中后退场，随后出现败北徽章。服务器记录零条玩家指令，结算显示我方三人生命为零。返回后进度保持 31/100。[技能、阵亡、结算连续实帧](../../.artifacts/arena-r54/native/opening-loss-20261129-164525/review.jpg)

三个账号各增加一条战斗记录，每场战旗均从 5 减为 4。每名账号登录及同日从「活动」重开日历，两次均仅第 1 天盖章。[数据库实测前](../../.artifacts/arena-entry-fix/native-final/qa-r54-before.json) · [实测后](../../.artifacts/arena-entry-fix/native-final/qa-r54-after.json) · [原录像、实际安装版本及签到画面对照](../../.artifacts/arena-r54/report.html)

另用第 4 个独立账号在第 1 关已经进场、尚未结算时正常关闭 Windows 游戏窗口。R53 在战斗中退出曾出现 TMP 子网格先丢失材质再禁用的异常，R54 由战斗场景先停用对象，再释放资源。实测进程正常退出，退出码 0，日志中 TMP 异常和未处理异常均为 0。[退场回执](../../.artifacts/arena-r54/native/quit-20261129-165249/receipt.json)

首次响应中的 `openingSnapshot` 由 [BattlePreviewRoom.Read](../../Server/Host/Battle/BattlePreviewEndpoints.cs) 生成，客户端 [BattleOnlineSession.Open / Tick](../../Assets/Game/Modules/BattleScene/Scripts/BattleOnlineSession.cs) 将开场行动送入原有播放队列。[原生流程验收](../../Assets/Game/Modules/FoundationDemo/Scripts/StartupNavigation.TowerBattleVerification.cs)、[Unity 战斗演出测试](../../Assets/Game/Tests/PlayMode/ArenaCommandPlaybackTests.cs) 和[服务端回归](../../Server/Tests/ArenaTowerTests.cs)均可按上述场景复现。
