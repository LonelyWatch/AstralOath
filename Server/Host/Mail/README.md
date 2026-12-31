# 游戏邮件服务

## 金币副本补发

使用[服务器目录内的工具](../../Ops/README.md)预览和登记。只汇总首次翻倍前，金币副本已经入账的单场胜利和扫荡回执。金额含原有金币加成，扫荡按整笔回执相加。放弃、失败、无回执和跨版本已翻倍结算的对局均排除。脚本不重算掉落，也不依赖客户端时间。

每名玩家按原档案登记一次。金额以十进制整数保存，命令行以字符串返回。领取时按发件编号在同一事务内扣减待领余额，每封不超过 50,000,000 金币。同时最多占一个格子，满箱或信件过期不扣额度。钱包上限仍为 1,000,000,000，余额不足以容纳整封时，消耗金币后再领取。未登记部分可重新预览后续发。已登记未领取的部分由邮箱接续，无需手工补发。

## 系统批次

[竞技场每周结算](../ArenaTower/README.md#每周结算)通过 `QueueSystem` 在结算事务内冻结标准邮件、附件和收件人，记录 `mail.batch.queue` 审计。提交后由 `MailWorker` 常规投递。满箱会暂存投递失败的批次目标，领取邮件或邮件过期腾出空位时，系统只把本区服、本玩家、`systemQueue` 范围内满箱失败的目标重新排队。有效期从实际投递成功时开始。运营邮件的手动重试规则保持不变。

## 新人欢迎礼包

[095WelcomeMail.sql](../Foundation/Migrations/095WelcomeMail.sql) 为 `mail_campaign` 增加可选的注册下界和服务日数，登记默认启用的「新人欢迎礼包」。北京时间 2026 年 12 月 26 日零点起注册的玩家在注册后的前 3 个服务日登录时每天可收一封，含注册当天。沿用北京时间凌晨 3 点日界，每封含誓约书签 150、史诗书签 50，有效期 7 天。玩家连续在线时按日界发放，离线错过不补，满箱保留已获得的邮件快照。详见[运营配置](../../Admin/Mail.md#新人欢迎礼包)。

升级时先停用旧版 Host，再执行 095 并启动配套版本。旧版无法识别注册窗口，不能接入已启用这类活动的新库。

## 每日任务奖励

迁移 `081MailCampaigns.sql` 注册 `dailyQuest` 在线日常活动，默认按 `Config/Mail/DailyQuest.json` 生成。正式账号成功选服时，在登录事务内记录服务日并寄出一封 [每日任务奖励](../../../Config/Mail/README.md#每日任务奖励)。服务日沿用签到及召唤的 UTC 19 时日界，即北京时间每日凌晨 3 点。保持在线或恢复有效会话时，读取邮箱摘要、收件箱、事件流心跳及成功领件均可触发当天投递。离线错过的服务日不补领。开发游客、后台过期清理和 GM 预览不会生成每日奖励。运营与 GM 邮件目录不提供这个系统模板或增益附件。

玩家及邮箱锁保护 `mail_campaign_delivery` 的活动、区服、玩家、周期唯一记录，同时保留旧 `daily_quest_mail` 服务日流水，升级不会重寄或覆盖已排队的内容。首次记录时写入 `daily.quest.login` 审计。满箱保留冻结奖励，允许正常登录。腾出空位后按服务日从早到晚自动补寄，实际投递时开始计算邮件有效期，记录改存投递编号。重复登录、服务重启、已领取或已过期均不重寄。投递、通知、领取和审计继续使用常规邮件事务。可以单独领取或全部领取。

默认新邮件发放友情点数 200、金币 300000、天空石 100、誓约书签 10、银光传承石 10 和金光传承石 1。领取时 [Inventory](../Inventory/README.md) 及召唤钱包更新这六项余额，不增加声誉，也不启动或延长战斗金币增益。旧邮件按投递或排队时冻结的内容领取。邮箱摘要的 `dailyGoldBoostUntil` 保留历史增益的 UTC 截止时间，未生效或已过期时为 `null`。详见[副本结算](../Dungeons/README.md)和[每日奖励测试](../../Tests/DailyQuestTests.cs)。

萌新签到通过 `MailStore.DeliverRookieRewards` 接收服务端从已登记的背包物品和钱包中解析的附件。同次补发按物品合并，使用 `rookieAttendance` 标准邮件，支持全部领取。收件箱图标取第一件附件，单日显示主奖励，补发时自选箱优先，同类按首次出现的签到日排序，连续奖励排在最后。邮件正文逐行列出合并后的物品名与数量。领取结算继续使用邮件系统按种类和物品键合并的奖励。投递复用邮箱容量检查、过期处理、版本通知及审计，在签到事务内冻结附件。客户端不能提交这些附件，GM 草稿目录的白名单保持不变。[签到服务](../Attendance/README.md)

账号余额快照为顶栏提供金币、天空石、征服点和按服务器时钟恢复的挑战旗帜及上限。获得邮件或切换页面后，客户端用最新快照更新同一套顶栏。

邮件和梅露铃签到共用背包与召唤钱包的奖励入账方法。邮件继续使用原投递编号生成流水来源，签到按区服日领取并记录独立来源。[签到事务](../Attendance/README.md)

## 运营目录

类型、发件人、模板、礼包与基础物品在 `Config/Mail/Catalog.json` 配置。玩家只访问安全目录和自己的区服邮箱，开发 GM 自发仅在 Development 且回环监听的 Host 注册。正文、标题为纯文本。模板用途与 `standard` / `gm` 行为类型分别配置。

本机后台调用 Host 的 `mail catalog`，由 [MailRegistry](MailRegistry.cs) 合并基础物品、当前服背包登记表、强化材料、开放英雄、可持有神器、固定训练与竞技场装备、挑战旗帜和征服点数。附件以种类和物品键联合匹配。实例名称、星级、装备属性等由服务端解析。预览、活动保存均会重新校验，历史投递按冻结内容领取。管理后台不再编译独立物品表。

隔离测试先运行 [MailRegistryTests](../../Tests/MailRegistryTests.cs)。将 `ASTRAL_MAIL_QA_DB` 指向同一个已迁移的测试库，并将 `ASTRAL_ADMIN_DOTNET` 和 `ASTRAL_ADMIN_SERVER_DLL` 指向测试用绝对路径后，运行 [管理端邮件测试](../../AdminTests/MailTests.cs) 验证实际命令与 HTTP 目录。

收件容量100；历史展示最近90天内最新100条。读取正文不减少收件数，服务器 UTC 到期或权威领取成功才移入历史。奖励通过既有账号锁、同一个 MySQL 事务发放；客户端动画不发奖。详情及回归由 [服务端说明](../../README.md)、[设计](../../../Docs/Plans/GameMail.md) 和 [本轮实施计划](../../../Docs/Plans/MailImplementation.md) 持续维护。

## 定制装备附件

管理端 `mail catalog` 中的 `equipment/custom` 是配置入口。按 `equipmentRules` 提供的部位、套装、等级、品质、主属性和图片键选择。预览和保存时服务端独立复核。玩家自发、开发 GM 接口和礼包子项不接受此配置。普通固定附件不传 `equipment`。

可在操作端邮件的 `attachments` 中加入以下单个附件。

```json
{
  "kind": "equipment", "key": "custom", "quantity": 1,
  "equipment": {
    "slot": "weapon", "setId": "speed", "itemLevel": 85,
    "grade": "epic", "enhanceLevel": 15, "mainKind": "attack",
    "name": "晨星之刃", "description": "晨星初现。", "icon": "icon_eq_weapon_complete003",
    "substats": [
      {"kind": "speed", "value": 9, "enhancementCount": 2},
      {"kind": "attackPct", "value": 1200, "enhancementCount": 1},
      {"kind": "critChanceBp", "value": 800, "enhancementCount": 1},
      {"kind": "critDamageBp", "value": 1200, "enhancementCount": 1}
    ]
  }
}
```

- 主属性数值由强化曲线确定。可选副本装备等级为 30、44、58、70、75、78、85，强化范围为 +0 至 +15。90 级仅允许 +15，并按 85 级合法词条加重铸增量验证。竞技场 88 级专有装备继续从固定模板选择。
- 副属性按初始和新增顺序填写。百分比使用基点，1200 表示 12%。`enhancementCount` 只计强化命中次数，新增副属性本身不计一次。服务端核对主副属性互斥、品质解锁阶段、次数以及每条数值能否由合法单次取值组成。
- 名称和说明选填，分别最多 40 和 240 个字符，仅纯文本。图片只接受当前部位已在 [GearCards](../../../Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/GearCards.gearart) 登记的精灵键。留空时分别沿用原展示。每行 1 至 10 件，整封信仍遵守 20 个附件及 100 件实例的上限。
- 同一配置按冻结内容生成稳定键，每次领取独立生成装备实例。应用 [102MailEquipment](../Foundation/Migrations/102MailEquipment.sql) 后，名称、说明和图片随实例在领取事务内保存，强化和重铸不覆盖。该迁移只增加附表，无需重建旧装备。出售或清理实例时附表记录级联删除。
- [MailEquipmentTests](../../Tests/MailEquipmentTests.cs) 验证可达数值、越界输入、领取幂等和重铸后展示。完整流程使用隔离测试库。

## 邮件活动管理

本机管理服务沿用已登录会话和写操作防伪校验。读取列表用 `GET /api/mail/campaigns`，读取详情用 `GET /api/mail/campaigns/{id}`。同前缀下 `POST /preview` 只校验并统计，`POST /save` 创建或更新，`POST /toggle` 用 `{id,version,enabled}` 启停。Host 的 `mail campaign list|detail|preview|save|toggle` 命令执行同样操作，从标准输入接收至多 64 KiB 的 UTF-8 JSON。列表输入为 `{}`，详情只需 `id`。

预览和保存使用相同的 `id, version, name, trigger, startUtc, endUtc, registeredBeforeUtc, enabled, draft`。新建使用 32 位无连字符的小写 UUID 和版本 0。编辑时传上一次读取的版本。名称最多 60 字，`draft` 使用既有邮件模板和奖励校验。时间使用带时区的 ISO 8601 字符串，可空字段传 `null`。所有模式的 `endUtc` 均为不包含在内的截止点，留空表示长期有效。

- `registeredLogin` 在进入区服时触发。账号注册时间严格晚于 `startUtc` 且严格早于 `registeredBeforeUtc`，可仅填其中一项，每人一次。预览统计当前符合注册条件的正式账号，新账号按实际注册时间判断。
- `periodicLogin` 以 `startUtc` 为每日周期起点，玩家在当期登录或在线时发放。内置 `dailyQuest` 沿用北京时间凌晨 3 点日界。友情点数和银光传承石也可用于普通运营邮件及其他活动。
  仅此模式可指定 `registrationDays`（正整数，注册所在服务日算第 1 天）。设置天数时可同时设置 `registrationFromUtc`，只允许注册时间大于或等于该时刻的账号。两项均留空时沿用普通周期规则。列表、预览和投递共用同一注册窗口，已有投递或待投递后两项条件均锁定。
- `once`、`daily`、`weekly` 从 `startUtc` 起定时安排当期符合条件的正式账号，无需玩家在线。以上四种非注册模式的 `registeredBeforeUtc` 均应留空。

详情返回展开后的 `frozen`、符合条件人数 `eligibleCount`、已投递及待投递件数 `deliveredCount` 和 `pendingCount`、下次定时时刻 `nextRunUtc`、锁定状态 `triggerLocked`。内置每日活动或已经执行过的排期锁定触发类型、起始时间和注册上界，仍可编辑截止时间和后续邮件。启停和编辑均不会抹除历史记录，也不会改写已排队的附件。保存和启停写入操作审计。见[活动管理回归](../../Tests/MailCampaignAdminTests.cs)和[投递回归](../../Tests/MailDeliveryTests.cs)。

## 本机运营命令

新投递的英雄奖励用[国际服开放分界](../../../Config/HeroRelease/README.md)验证直接奖励、礼包和模板。已投递邮件仍按冻结的奖励规格领取。

`Mail.ps1` 调用同一已发布 Host 的 `mail` 命令，在 listener / TLS 初始化前退出，不新增运营 HTTP 接口。必须用 `-ServerDll` 明确选择目标环境；连接串从目标 Host 目录的标准配置或环境变量 `ConnectionStrings__MySql` 读取，不放进命令行。工具自动使用本机 Windows SID 作为审计操作者，其他操作系统使用本机用户名的受限长度 SHA-256 标识。操作系统账号和配置文件 ACL 是运营入口边界。

```powershell
# 在主工程根目录运行；替换为目标环境已发布的 Host 和本机文件路径。
pwsh -File Server/Ops/Mail.ps1 preview -ServerDll D:/AstralOathData/runtime/mail/server/AstralOath.Server.dll `
  -Realm undying-memory -To 00112233445566778899aabbccddeeff,11112233445566778899aabbccddeeff -Template D:/AstralOathData/project-files/maintenance.json

pwsh -File Server/Ops/Mail.ps1 preview -ServerDll D:/AstralOathData/runtime/mail/server/AstralOath.Server.dll `
  -Realm undying-memory -AllowFile D:/AstralOathData/project-files/allow.txt -DenyFile D:/AstralOathData/project-files/deny.txt `
  -Template D:/AstralOathData/project-files/maintenance.json

pwsh -File Server/Ops/Mail.ps1 preview -ServerDll D:/AstralOathData/runtime/mail/server/AstralOath.Server.dll `
  -Realm undying-memory -AllInRealm -DenyFile D:/AstralOathData/project-files/deny.txt -Template D:/AstralOathData/project-files/maintenance.json

pwsh -File Server/Ops/Mail.ps1 confirm -ServerDll D:/AstralOathData/runtime/mail/server/AstralOath.Server.dll -PreviewId 22222222222222222222222222222222
pwsh -File Server/Ops/Mail.ps1 status -ServerDll D:/AstralOathData/runtime/mail/server/AstralOath.Server.dll -BatchId 33333333333333333333333333333333
pwsh -File Server/Ops/Mail.ps1 retry -ServerDll D:/AstralOathData/runtime/mail/server/AstralOath.Server.dll -BatchId 33333333333333333333333333333333
```

无动作运行进入中文交互，可选择目标环境、区服、模板文件或逐项填写类型/标题/正文/附件、收件范围、黑名单，再查看冻结结果并输入“发送”确认。交互临时模板只写到主工程 `.artifacts/mail-ops/` 并在退出时删除。脚本模式 preview 只生成预览；confirm 才发送，`-Json` 返回机器可读结果。

模板可只选既有模板，例如 `{"templateId":"maintenance"}`；也可覆盖受支持字段：

```json
{
  "templateId": "maintenance",
  "title": "维护补偿",
  "body": "维护已结束，请查收奖励。",
  "expiresInDays": 7,
  "attachments": [{"kind":"currency","key":"bookmarks","quantity":5}]
}
```

范围恰选 `-To`、非空 `-AllowFile`、`-AllInRealm` 之一。黑名单只能做集合减法；只有黑名单、重复范围、空文件、无效玩家 ID、不可读输入会拒绝。名单为严格 UTF-8（可有 BOM），每行一个32位无横杠 GUID，最多100000行/4MiB；模板最多256KiB。未知或跨区对象由存储层检查，非法对象不会产生可确认预览。名单重复保留至服务端统计，再按区服与玩家去重。

预览冻结内容与最终目标，输出实际人数、重复/排除数、单人及全批奖励、预览确认截止与到期规则。全区是预览时已进入该区的注册玩家，开发游客不会自动进入整区名册。零人结果可以预览但不可确认。编辑名单、修改模板或预览后新增账号不会改变已有预览；需重新 preview。

confirm 同一预览始终返回同一批次。投递状态分目标、已投递、待投递、失败与已领取；`mailbox_full` 不算投递成功。retry 仅重试原批失败对象，不扩名单、不重复已投递对象、不延长全批到期时间。确认/重试中断后用原预览号确认或原批次号查状态；Host worker 接续未完成目标。CLI 设两分钟取消期限，PowerShell默认同为120秒，可调 `-TimeoutSeconds`；超时并不证明未提交，禁止据此新建一批补发。

直接 CLI 等价用法：

```powershell
# 切到目标发布目录，沿该目录配置运行。请勿在参数中传连接串或令牌。
dotnet AstralOath.Server.dll mail preview --realm undying-memory --allow-file D:/AstralOathData/project-files/allow.txt --template D:/AstralOathData/project-files/maintenance.json
dotnet AstralOath.Server.dll mail confirm --preview-id 22222222222222222222222222222222
dotnet AstralOath.Server.dll mail status --batch-id 33333333333333333333333333333333
dotnet AstralOath.Server.dll mail retry --batch-id 33333333333333333333333333333333
```

成功输出一行 camelCase JSON；失败 stderr 只输出稳定错误码，退出码2为受控输入/业务拒绝、1为服务故障、130为取消/超时。审计仅保存稳定操作语义、操作者、批次/投递关联，不保存标题、正文、原名单或凭据。预览内容只在运营终端显示。

## 验证状态

本轮新增前没有游戏内邮件运营命令。`MailOpsTests` 的15项用例先实际失败（`.artifacts/mail-system-review/server/ops-red.trx`），随后15/15实际通过且无跳过（`ops-green.trx`），覆盖黑名单不能独立、范围互斥、无效/稳定 ID、白名单与显式整区、不可读/空/非法 UTF-8 名单。PowerShell AST解析及五种范围/动作拒绝实际通过（`ops-wrapper.json`）。另以真实 Host DLL 在 Production 环境调用三种非法命令，均在 TLS/监听前返回退出码2和受控错误，stdout为空（`ops-cli.json`），没有访问数据库；模板伪造收件字段也被拒绝。

中文子进程输出曾因控制台编码产生乱码，已显式以UTF-8写入/读取并用上述包装器回归验证。证据位于主工程 `.artifacts/mail-system-review/server/`；`ops-cli.json`记录实测Host哈希。完整数据库投递、Host恢复和客户端视听不由这些解析测试证明，整轮最终服务端回归与构建版本由协调者报告。

首轮后端独立MySQL完整Server641项全部通过，无跳过，Mail42项包含99并发容量与原批重试、90天/100历史、白减黑与全区冻结、领奖原子/实例图鉴/流水、目录下架与幂等、行动力越自然/绝对上限及令牌轮换流结束；日志及TRX为 `.artifacts/mail-system-review/server/server-full-final.*`。有效失败与修复证据另存 `mail-red.trx`、`transactions-red.trx`、`boundary-red.trx`、`capacity-red.trx`、`catalog-null-red.trx`。

本机隔离`.6`候选的Production CLI完成真实白名单去重减黑、预览后修改输入文件仍按冻结内容、重复confirm仍同批、status/retry不延期，回执在 `cli-live.json`。刻意卡住第二收件人，1投递/1待投时中断CLI并重启仅本任务`.6`Host，新Host接续到2投递/0待投，原批恰2条delivery，事实在 `host-restart.json`；恢复脚本在等待启动PowerShell返回处曾阻塞，数据由独立SQL和Host状态实测复核，未将整段脚本退出记为通过。既有`.4`服务未动。

后端不包含原版画面或音轨修改，视听不适用；客户端UI、动画、音效、原生与签名包仍需分别按对应模块验证。上述早期Host证据带925A14C6…发布hash，只代表该轮候选；后文记录当前发布与验收，不把旧候选冒充已分发新包。

独立复审后当前源码最终完整645项通过、0跳过（Mail46项，`server-review-final.trx`），三项实际失败→修复→通过证据为`review-red.trx`/`review-green.trx`：全局自增ID提交乱序漏通知、大写GUID已读不持久、GM同邮箱版本资源缺独立revision。通知改为各Host对活跃owner最多100人公平轮转读取已提交mailbox.version，Hub只合并更高版本，不依赖outbox ID排序、不删除全局outbox、不重放历史；205owner实际100/100/5三批全覆盖。mailbox与outbox仍在同一业务事务提交。

摘要新增`energy.revision`与`balances:{revision,gold,crystals}`，均从同owner锁下的真实持久材料/钱包流水条数取得同一个单调资源版本。crystals为skystones，未实现的PVP旗帜不造值。两账本必须保持不裁剪/不改写；旧余额首次快照为基线，未来归档先保存单调版本再迁移，不能删流水后继续Count。旧成功回执balances可空、revision默认0，客户端仅合并更新的资源版本并重读summary。

最新独立Release候选已实际发布及启动，hash`ECC7FF4BADBEF6F6B85D28E637F5E044755420E489727C1CCA56DF97C97F614A`、`.6`PID41392，`qa-review-fixtures.json`含真实GM/资源/已读/领奖/218ms事件复验。Start脚本使用限制句柄继承的隐藏原生进程；`start-return-green.json`记录Python捕获调用1.703秒真实退出0。旧925A…CLI/重启资料仍作为历史，不冒充新候选或客户端分发验收。既有`.4`服务PID41440保持不动。
