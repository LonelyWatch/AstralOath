# 竞技场普通战与梅露铃签到

## 原版依据

本轮使用用户提供的 2026-11-29 录屏 `Screenrecorder-2026-11-29-11-20-15-386.mp4`。录制分辨率 2608×1200，去除左侧 144 像素后，以 2464×1200 比对。原作客户端发布日期、录制倍速和角色皮肤版本无法由画面确认。

- 00:14 显示 4 行 7 列日历，第 1、2 天有绿色勾，下方写累计 2/28。第 7 天为花，第 14、21 天为两种票，第 28 天为银河书签。录屏未展示全部物品的详情文案。[签到原帧](../../.artifacts/arena-entry-fix/reference/frame-14.jpg) · [物品比对](../../.artifacts/arena-entry-fix/reference/attendance-art.jpg)
- 01:34 是对手列表，01:43 是编队搜索，之后可见队名、上阵下阵、交换阵位和战斗开始按钮。原布局的队伍底板引用 `_box_blue2`，分隔线用两段 `_bar_4`，队伍战力引用 Dinmed。[关卡原帧](../../.artifacts/arena-entry-fix/reference/frame-94.jpg) · [搜索原帧](../../.artifacts/arena-entry-fix/reference/formation-search-103.jpg) · [改名原帧](../../.artifacts/arena-entry-fix/reference/rename.jpg) · [布局节点](../../.artifacts/arena-entry-fix/reference/nodes.txt)

## 原因与改动

R52 的现场记录显示，服务器已接受出战第 1、3、4 位的请求，并返回战场。客户端把人数与最高阵位编号比较，开战前即返回错误。修复沿用服务端的真实阵位，玩家保存的队伍无需重排。关卡挑战使用普通战入口，关卡首通、经验、奖励仍由服务器判定，胜负动效、明细和退出与模拟战共用。迁移 028 移除快速战斗标记，保留既有结算和历史行为记录。[现场复现](../../.artifacts/arena-entry-fix/manual-http.json) · [战斗模块](../../Assets/Game/Modules/BattleScene/README.md) · [关卡服务](../../Server/Host/ArenaTower/README.md)

备战名单沿用英雄卡、搜索与筛选预制。已选关卡的敌方头像可打开公共英雄资料。选中的队伍可改名，输入之后确认保存，取消可重新打开。选择场上角色可以查看资料、下阵或移到其他位置；队伍战力与站位随操作更新。[客户端与预制](../../Assets/Game/Modules/Arena/README.md)

日历 28 格全部嵌套同一个 `MerurinAttendanceDay.prefab`，签到与邮件附件复用同一个物品详情预制。第几天给什么、数量、稀有度、显示信息及图标键由服务端配置。每个服务日可自动领取一次。漏签保留累计进度，领满后下一次签到开启新周期。这些跨日规则是项目设定。迁移 029 新建领取账本，当前玩家与区服的奖励和操作记录在同一事务中提交。[奖励配置](../../Config/Attendance/merurin.json) · [服务端及跨日规则](../../Server/Host/Attendance/README.md) · [日历预制](../../Assets/Game/Modules/Home/Res/Prefab/MerurinAttendanceDay.prefab)

## 验证记录

服务端全量回归覆盖并发、重试、跨日、满 28 天、奖励余额、改名边界和失败时整笔回滚。隔离发布服务再次以实际账号请求验证同日重发仅增加一格，旧快速路径返回 404。改名框首次打开后取消并重开曾丢失按钮绑定，新增回归复现并修复；联测覆盖了取消、重开再确认。[服务端全量测试](../../.artifacts/arena-entry-fix/all-server-r53-final.trx) · [发布服务](../../.artifacts/arena-entry-fix/published-service.json) · [修复前的改名用例](../../.artifacts/arena-entry-fix/rename-reopen-red.xml)

最终 PlayMode 12 项和 EditMode 19 项通过。编队 2464×1200 实拍显示两人战力 3,240，校验每个数字及千位逗号实际绘制。对手卡实测 1147×180 像素，参考约 1150×180。换位操作使用来源光圈的实心、粗边和细边三层；原片对照帧的光心偏白，本轮截图为金黄，两帧的动画相位不同。签到已核对首登、活动复看、日期勾、28 格共用预制和书签详情。[竞技场实图](../../.artifacts/arena-entry-fix/visual/index.html) · [签到对照](../../.artifacts/arena-entry-fix/attendance-comparison.jpg) · [PlayMode](../../.artifacts/arena-entry-fix/play-final.xml) · [EditMode](../../.artifacts/arena-entry-fix/edit-final.xml)

结算系统分别以胜利和败北结束一次稀疏站位战斗。两边顶栏资料和头像、结果详情、徽章动画及退出资源释放均有覆盖。录取 Unity 主混音 48 kHz 双声道，胜利 5.98 秒，失败 5.31 秒。胜利使用原录像音段对照；失败参照导入的原音效，原录像这一段只出现胜利。校验包括非静音和与音效源的信号比对，主观听感未独立评分。[胜败画面](../../.artifacts/arena-entry-fix/battle-result-comparison.jpg) · [胜利试听](../../.artifacts/arena-entry-fix/result-audio/victory-reference-then-tower.mp3) · [失败试听](../../.artifacts/arena-entry-fix/result-audio/defeat-source-then-tower.mp3) · [采样核对](../../.artifacts/arena-entry-fix/result-audio/mix-verification.json)

在单独库恢复原库在线备份并演练迁移。原有 62 张业务表的 2,900 行迁移前后逐表核对一致。第一次热更兼容检查定位到母包裁剪掉的 `StringInfo` 调用；改名长度现在以 Unicode 标量计数，客户端和服务端使用相同的 16 个 ASCII 或 14 个含非 ASCII 字符上限。[恢复演练](../../.artifacts/arena-entry-fix/r52-upgrade-rehearsal.json)

## 本机试玩与进度

R52 的「独立试玩」入口现供应内容 R53，母包保持 Windows 0.1.28。按提示下载、退出并再次从同一入口启动。资源端口 5392、游戏端口 7852 和玩家数据库沿用原地址。切换时已停写、备份、验证可恢复性，再执行 028 和 029；逐表核对原玩家数据通过。独立验收账号使用 7853，和玩家库分开。[原试玩入口](../../.artifacts/windows-r52/独立试玩.cmd) · [切换回执](../../.artifacts/arena-entry-fix/r52-inplace-upgrade.json)

完整开发机试玩包 2,481,369,337 字节，含 110 个签名资源文件。SHA-256 为 `f71b8a60fdc98e19c981e6339f17b036e0494dbffadb5eb965948f6831d8f036`。复用母包基线 `4bc3fc1a8d35492697d357f385c98e6d`。[完整包](../../.artifacts/windows-r53/AstralOath-R53-Windows.zip) · [归档回执](../../.artifacts/windows-r53/archive.json) · [服务端最终隔离回归](../../.artifacts/arena-entry-fix/all-server-r53-final-isolated.trx)
