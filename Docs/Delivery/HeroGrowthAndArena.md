# 英雄养成、背包与竞技场检验报告

[打开 R56 逐项截图对比报告](N20261130HGroAArB3F6.html)。46 项中，29 项有可见差异（含项目主动改动），8 项缺少同状态证据，9 项在所检查的区域相符。页面可按结论筛选、切换原片与实拍、滑动叠图，并打开原图。

复核发现，技能费用表的分隔线压住「+5」一行，灵药选人立绘在列表前硬切，道具详情图标与文字贴边，升星中央显示的是库存／需求数。报告保留了这些 R56 已分发画面。原有拼图中的成长材料和长按技能存在错帧，复核时分别改用 00:23 和 00:50 的原帧。下文的功能测试结果与画面对照分别判定。

本轮参考为 11 月 30 日提供的 4 分 03 秒录屏，以及两张顶栏截图。录屏中的角色为莉莉贝；项目对照图使用实际拥有的测试英雄。时间采用视频原始时间轴。未从这份文件确认发布日或额外播放倍速。[录屏](<C:/Users/Admin/Downloads/Screenrecorder-2026-11-30-00-17-59-705.mp4>) · [顶栏原片](../../.artifacts/hero-growth-review/topbar/topbar-reference.jpg)

## 背包和英雄

主页、背包、神器背包、英雄资料、英雄升级、觉醒、技能强化、普通竞技场、世界竞技场九处按原片分别核对了顶栏。背包显示金币和天空石，神器页额外显示知识粉末；竞技场显示旗帜、征服点、金币及天空石。技能页按本项目消耗显示魔罗戈拉和金币。普通背包禁用邮件与通知，养成操作期间收起或禁用相应入口。实拍中发现过一次容量字段显示颜色标签，另一次主页材质遗漏描边开关。修后在同一亮背景能分辨昵称的白色字芯与四周黑边，容量显示为灰色分母。[九个页面横向对照](../../.artifacts/hero-growth-review/after/header-compare.jpg) · [原片、修前和修后昵称放大图](../../.artifacts/hero-growth-review/after/header-home-name-zoom.png)

- **物品与道具。** 原片先选物品，再从符合条件的英雄中选择目标。背包使用角色实例、实际物品数量及服务端返回的用途。飞翔的灵药升至六星，保留等级和已有觉醒；觉醒的灵药用于尚未完全觉醒的六星英雄。测试账号分别使用两种灵药，检查了扣除的材料和目标英雄的星级、觉醒数。测试道具只发放给隔离账号。[成长材料原片 00:23](../../.artifacts/hero-growth-review/report-input/bag-src-23.jpg) · [原片觉醒药选人](../../.artifacts/hero-growth-review/reference/bag-70.jpg)
- **用药选人。** 飞翔药按当前星级筛选 5、4、3、2 星；觉醒药只显示属性与职业。两个窗口共用英雄名册的筛选预制，长按技能显示通用技能详情，松手收回。实测筛除所有候选人、恢复候选人、切换排序及确认使用。[飞翔药筛选](../../.artifacts/hero-growth-review/after/bag-filter-ascend-compare.jpg) · [觉醒药筛选](../../.artifacts/hero-growth-review/after/bag-filter-awaken-compare.jpg) · [长按技能同状态对照](N20261130HGroAArB3F6.html#bag-ascend-skill)
- **英雄养成。** 英雄页左栏第一个选项提供养成入口，中部刻印按钮打开该英雄的开放刻印和自身刻印信息。企鹅预览按选中数量计算经验、等级和金币。满级后的晋升使用花；状态变动由服务端确认。技能按所选英雄和具体技能逐级扣费。[原片选企鹅](../../.artifacts/hero-growth-review/reference/penguin-selection-frames.jpg) · [原片强化成功](../../.artifacts/hero-growth-review/reference/level-success-frames.jpg)
- **数据。** 配置包含三种企鹅、三种花、两种灵药、魔罗戈拉、六种原生星级的逐级经验、星级上限、四档晋升、1,046 个技能强化步骤和 420 个觉醒步骤。四、五星英雄沿用各技能原有的魔罗戈拉和金币数量。三星原作使用雌蕊圣叶，本项目按每 500 点折 1 个魔罗戈拉向上取整，只收金币与魔罗戈拉。席可二技能在现有战斗配置中没有可强化的效果，本轮未给它设置收费项目。[来源与具体数值](../../Tools/HeroGrowth/README.md)
- **战斗生效。** 英雄升级、星级和觉醒进入实际战斗属性计算；技能加点随英雄实例保存，竞技场开战时冻结。将 70 名英雄的三觉前后原文与规则逐项对照，补回拉斯等十名角色先前未区分觉醒的技能，另修正露娜大招未觉醒时击杀也应额外回魂。数据库用例检查两账号隔离、并发与重复提交、材料和金币不足时回滚、改表后立即生效，以及真实对局中的攻血和加点。[原文与配置逐项清单](../../.artifacts/hero-growth-review/awakening-source-coverage.json) · [服务端测试](../../Server/Tests/HeroGrowthTests.cs)

### 画面和声音

原片 01:56.176、02:28.880、03:05.616 三次进入育成界面的声音与 FMOD 的 `ui/unit_upgrade/enter` 匹配。02:03.067 的选材按钮匹配原有通用点击声。两次企鹅升级（02:14.437、02:24.634）和一次用花升星（02:42.767）匹配同一个 `ui/hero_grow_02_levelup`。在原录音和源音中取多个短窗，三次成功声的最佳相关系数分别为 0.86、0.87 和 0.88，对齐误差在 1 毫秒以内。两份源音重新导出后的 PCM 与检入文件一致。[并列音频](../../.artifacts/hero-growth-review/audio/matched-events.mp3) · [源音清单及哈希](../../Tools/HeroGrowth/GrowthAudio.json)

飞翔的灵药在 01:02 点击取消，觉醒的灵药在 01:12 返回且库存未减少。用户补充确认两种灵药使用后的演出与花升星相同，因此两药共用原片 02:42–02:47 的金色花托、声音与成功弹板。两种灵药的选人、库存扣减和英雄变化已在实服隔离库检查。[飞翔灵药对照](../../.artifacts/hero-growth-review/after/bag-potion-ascend-compare.jpg) · [觉醒灵药对照](../../.artifacts/hero-growth-review/after/bag-potion-awaken-compare.jpg) · [花升星原录连续帧](../../.artifacts/hero-growth-review/reference/bloom-success-sequence.jpg)

测试中梅赛德丝使用飞翔灵药后由四星升至六星，安洁莉卡使用觉醒灵药后从零觉升至六觉，各消耗一瓶。关闭成功弹板后，仍有库存的药品保持选中。用花单独实测了满级三星拉斯升四星，等级上限由 30 变为 40，扣除 12 朵下级花和 20,000 金币。该图形用例第一次以过期会话提交，服务端拒绝；恢复有效会话后重试，确认首次不播放成功音，重试只升一级、成功音只播放一次。[飞翔药全过程](../../.artifacts/hero-growth-review/after/bag-ascend-result-compare.jpg) · [觉醒药全过程](../../.artifacts/hero-growth-review/after/bag-awaken-result-compare.jpg) · [英雄养成逐页对照](../../.artifacts/hero-growth-review/after/hero-growth-comparison.jpg) · [三条实操回执](../../.artifacts/hero-growth-review/after/three-growth-flows-final.xml)

升星时的五角花托直接使用 `uieff_char_promotion_star`。人物背后的亮环取自 `hero_enchant_circle` 循环动画里的五层扫光，确认成功时同步到亮环时刻。修前这一刻只看得见蓝色待机法阵；修后可见完整的亮环和外圈扫光。对齐原片 02:43.25，上半圈的峰值在项目中仍略偏青，原片更偏白。两种灵药沿用同一条时间轴。[原片、修前、修后同相位对比](../../.artifacts/hero-growth-review/after/bloom-ring/promotion-ring-comparison.jpg) · [各类成功效果](../../.artifacts/hero-growth-review/after/growth-success-effects.jpg)

03:05–03:20 依次切过三个技能并展开费用表，录屏里没有提交强化。原版 `ui_skill_enchant_eff.cfx` 包含技能闪光和两组分别于 0、170 毫秒启动的粒子。用户指定本版技能加点成功沿用原版通用确认音。录屏不能用于核定原作是否另有专属的成功音。[技能操作逐帧](../../.artifacts/hero-growth-review/reference/skill-confirm-evidence.jpg)

## 百关防守

取普通竞技场前百名原帖中的 100 份四人防守和实装资料库中 42 名英雄的 88,757 条面板样本，另用一支近期 5,143 分防守做独立核对。前百原帖的名单来自 2020 年，未公开每位选手的逐件装备。配置分别记录阵容来源、面板实测英雄和同职责替代关系；逐件装备、难度和战术是项目关卡设计。[原始资料及采集边界](../Development/ArenaDefenseSources.md)

第 1–12 关使用双人配合，13–30 关三人，31–100 关四人。百支队伍的英雄组合各不相同，覆盖 61 名角色。前 20 关空装，随后逐步增加部位、稀有度、强化和词条，到后段形成完整的开场、控制、保护及输出配合。第 1 关是拉斯夹攻与埃德勒单保，第 3 关用卡尔图哈承伤反击。初始拉斯、梅赛德丝和安洁莉卡在一级空装未觉醒时，对前五关每关各跑 24 个种子，共 120 场全部胜利。逐关实例化检查覆盖全部 100 关；各玩家阵容对后续所有关卡的实战胜率尚无统计。[配置入口](../../Config/ArenaTower/README.md) · [逐关战术](../../Config/ArenaTower/Formations.csv)

另用三个固定攻方在同一正式战斗引擎中跑完 1,890 场，均在行动上限内结算。用第 30 关配置的攻队，挑战 21–30 关赢 50/60、31–40 关赢 10/60、41–50 关赢 0/60。用第 80 关配置的攻队，71–80 关赢 52/60、81–90 关赢 23/60、91–100 关赢 6/60。各区段体现出练度门槛，也保留阵容相克造成的单关波动。这组结果检验固定基准队的难度趋势。[逐关攻防结果](../../.artifacts/hero-growth-review/arena-balance.csv)

关卡首通、通关阵容和玩家库存得以保留。部署新规则时，旧版未结束的对局无法继续，需要发起一次新挑战。已结算的首通记录仍可查询。

## 战斗结果弹板

原片战后统计打开和关闭约 0.2 秒。此前统计窗调用显隐，切换首帧直接达到目标透明度。战斗与普通页面现在共用 `WindowFade`，进出各 0.20 秒，Spine 胜负徽章和面板平滑交接。实测胜、负、平、重复关闭和三个统计页签。[原片开窗](../../.artifacts/battle-result-fade/reference/statistics-opening.jpg) · [原片关窗](../../.artifacts/battle-result-fade/reference/statistics-closing.jpg) · [Unity 连续帧](../../.artifacts/battle-result-fade/qa/statistics-fade.gif) · [修前失败](../../.artifacts/battle-result-fade/qa/before/PlayMode.xml) · [修后通过](../../.artifacts/battle-result-fade/qa/final/PlayMode.xml)

## 服务与数据验收

MySQL 服务端全量测试 715 项通过，零失败、零跳过。将四星上限临时改成 37 级时，升星前的接口预览和实际升到四星后的上限同为 37。隔离恢复 R55 数据库后运行 031–034 迁移，原有 65 张表的行数和内容摘要均通过核对。新增八张表，脚本再次运行时保留配置。验证过程在独立数据库完成。[完整测试回执](../../.artifacts/hero-growth-review/server-with-preview-caps.trx) · [改表用例修前失败](../../.artifacts/hero-growth-review/preview-cap-red.trx) · [最终服务接口回执](../../.artifacts/arena-r56/growth-final-http.json) · [升级还原演练](../../.artifacts/arena-r56/growth-upgrade-rehearsal.json)

在发布用 Host 的隔离实例，通过游戏 HTTP 接口进入第 1 关、断线重连、下达五次手动指令并取得胜利。返回的 59 个战斗事件与五名参战英雄的贡献对应，击杀统计合计为两名守方。另对失败结算与开场阶段已分胜负的对局取得回执。[第 1 关胜利与重连](../../.artifacts/arena-r56/isolated-http.json) · [手动战败](../../.artifacts/arena-r56/qa-loss.json) · [开场结算](../../.artifacts/arena-r56/qa-opening-loss.json)

## 维护入口

- 养成、消耗及发放的事务入口在 [InventoryStore.Growth.cs](../../Server/Host/Inventory/InventoryStore.Growth.cs) 和 [InventoryStore.GrowthActions.cs](../../Server/Host/Inventory/InventoryStore.GrowthActions.cs)。初始价格与升级经验写入 [032 服务端配置迁移](../../Server/Host/Foundation/Migrations/032_hero_growth_seed.sql)，上限在 [034 服务端配置迁移](../../Server/Host/Foundation/Migrations/034_hero_growth_limits.sql)。
- 背包与养成分别从 [GrowthBag Binder](../../Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.GrowthBag.cs) 与 [Growth Binder](../../Assets/Game/Modules/Home/Scripts/HeroInventoryBinder.Growth.cs) 进入。公用顶栏见 [AccountHeader.prefab](../../Assets/Game/Modules/Home/Res/Prefab/AccountHeader.prefab) 和 [AccountHeader.cs](../../Assets/Game/Modules/Home/Scripts/AccountHeader.cs)。
- 战斗统计使用 [BattleResultBinder.cs](../../Assets/Game/Modules/BattleScene/Scripts/BattleResultBinder.cs) 和 [WindowFade.cs](../../Assets/Game/Common/HotUI/WindowFade.cs)。关卡的成员、职责、出手安排和装备档位从 [formations.csv](../../Config/ArenaTower/Formations.csv) 编辑。

## Windows 本机包

R56 复用 R52 Windows x64 母包 0.1.28。构建前已核对源与 Unity 镜像，最终构建 ID 为 `154071b15ded4be8957e92ec4d154962`，源码提交 `88e5bf2f2334`。开发机试玩 ZIP 共 165 项、2,488,658,160 字节，含 110 个签名清单文件，SHA-256 为 `922fa5fe7937a6ead5d7577001d3e787f3a7b9b2ca4ece21aa6ffe65747036f3`。[本机试玩入口](../../.artifacts/windows-r52/%E7%8B%AC%E7%AB%8B%E8%AF%95%E7%8E%A9.cmd) · [R56 完整 ZIP](../../.artifacts/windows-r56/AstralOath-R56-Windows.zip) · [归档回执](../../.artifacts/windows-r56/archive.json)

本机原有入口使用原端口 7852、5392，R52–R55 启动器均已指向 R56。对比 R55 与 R56 的签名清单，20 个文件的路径或哈希变化，合计 340,576,061 字节。切换期间先停止写入、备份，恢复演练和实库迁移至 034 时核对了全部 65 张原有表的内容摘要。[实库升级记录](../../.artifacts/arena-r56/r56-inplace-upgrade.json) · [切换停写与备份记录](../../.artifacts/arena-r56/r56-fenced-backup.json)

原母包的自动下载入口实际从 R55 安装了 R56。桌面指针为 `56/55`，110 个已安装文件的长度及 SHA-256 均与签名清单一致。播放器冷启动记录为 `ASTRAL_CODE_BOOT_OK release=56 recovered=False`。[母包运行日志](../../.artifacts/r56-verification/native-original/install-auto.log) · [逐文件安装核验回执](../../.artifacts/r56-verification/native-installed-content.json)

同一 Windows 播放器以 1920×1080 连接隔离服，截取英雄背包、装备背包和六帧强化界面。穿戴后生命由 263 变为 343，卸下后恢复至 263，强化到 +15 后正常退出。两张背包实拍均能看到金币、天空石和置灰的通知与邮件按钮。主页的系统窗口采集两次未返回画面，昵称描边采用前文的 Unity 实际运行截图验收。[英雄背包实拍](../../.artifacts/equipment-player/1307517772034b1b8a7cb951ae03661f/captures/bag-hero-tabs.png) · [装备背包实拍](../../.artifacts/equipment-player/1307517772034b1b8a7cb951ae03661f/captures/bag-equipment-tabs.png) · [Windows 播放器实测回执](../../.artifacts/equipment-player/1307517772034b1b8a7cb951ae03661f/verified.json)
