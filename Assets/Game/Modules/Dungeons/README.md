# Dungeons

客户端副本目录、备战和只读结算展示。模块只依赖 Core、Common 和 UI，不静态引用 Home、Arena 或 BattleScene。角色、图片、公共搜索筛选、账号栏和战斗统计由组合层通过 `DungeonUiServices` 注入。

`DungeonMenu`、`DungeonReady`、`DungeonReward` 是普通 `UIBaseView`，业务分别由同名 Binder 管理。预制只通过 `BindingMap` 连接业务。使用 `UIViewRegistry` 注册这三个类型，资源地址为 `dungeons/menu`、`dungeons/ready`、`dungeons/reward`；图像索引为 `dungeons/art`，`Configs/Labels.json` 的 `rows[{key,text}]` 由组合层以 `dungeons/text` 读取并合入语言服务。

目录将七个服务端 type 分为五组。装备和强化石各有两个子类；难度、账号等级门槛、战斗及装备可用状态完全采用服务端快照。备战保存四个位置及空位，同一英雄模板不能重复；保存进行中禁止切换队伍和开始战斗，失败保留上次服务端接受的阵容。队伍数量和名称来自服务端，不在界面固定为五个。

`DungeonPageDto.revision` 对应服务器的无符号数字版本。目录 `OpenAsync(scope, selected)` 可在重新读取准入状态后恢复返回前的类别与难度。角色 `elementId` 明确选择通用等级徽章的属性底图，模型头顶复用 `HeroLevelBadge` 与职业图；四位置只改变显示布局，服务器的槽位顺序不变。`DungeonItemDto.itemLevel/setIcon` 由组合层从真实装备收据填写，普通材料保持数量格样式，不从模板字符串推算等级或套装。

`ReadHeroes`、`ReadEnemies`、`ShowModel`、`ShowMvp` 与 `MountRosterTools` 的资源和订阅归传入的 `BindingScope` 所有。网络委托接受取消令牌；页面请求最长十五秒，通用加载提示延迟350毫秒。关闭页面取消请求并释放模型、列表、事件和图像引用。`Start` 只转交当前阵容；客户端不结算战斗、不发放奖励、不调用领取接口。

结算仅显示组合层提供的 `DungeonRewardDto`，未知英雄经验不显示虚构数值。`InspectItem` 组合现有物品提示，`ShowStatistics` 组合战场的己方统计。`DungeonReward` 中隐藏的 `terminal` 子 `BindingMap` 供战场复制到结束动作层，键为 `leave/repeat/next`、对应 `Label` 及 `repeatCost/nextCost`；这些动作由战场协调者绑定，结算确认前不显示。

唯一资源作者是 `DungeonUiAuthor.Generate`，菜单 `Tools/副本/生成副本界面`。外部来源根遵循 `Config/SourceOrigins.json` 中的环境变量；只读取 `SourceManifest.json` 声明的七张PNG并校验SHA，不读取整包。精选材料品质及图标身份也记录于该清单，金币没有推断材料品质。作者只写本模块三预制、图像索引、独占Cards目录、V2图集及独占的战力描边材质；不改公共字体，不重建旧控件、场景或资源收集器。公共账号栏、返回按钮、英雄名册卡、头像、等级徽章、物品卡及按钮保留嵌套预制GUID。

五个目录类别是项目自己的映射，选用原竖卡图像作为插图，不代表原作存在同名类别。整幅背景复用现有星空，原祭坛大树场景未还原。敌方使用当前支持的真实 Slime 表现；怪物数值和技能由服务端配置，不声称还原原首领机制。图集只收本模块Cards文件夹，星空背景、角色卡图和怪物头像维持既有资源归属。
