# 游戏内邮件目录

`Catalog.json` 是运营及 GM 邮件目录的编辑源。Host 以 `AstralOath.MailCatalog` 嵌入源 JSON，加载时检查 schema、rulesVersion、普通及 GM 两种行为、唯一 ID、引用、数量、纯文本长度、嵌套循环、深度与实际可入账资源。客户端从鉴权的 `GET /api/mail/catalog` 读安全目录。修改目录后需要重新发布 Host。

## 新手月光自选

在后台邮件活动中使用 `registeredLogin` 和注册时间条件，附件选 `material:moonlight_hero_choice`，数量填 1。活动由管理员发布，数据库迁移只登记物品。一个账号在本区服同一活动下最多收到一封，实际领取后增加背包里的自选书。发件前需应用 [086 迁移](../../Server/Host/Foundation/Migrations/086MoonlightChoice.sql) 并更新 Host 和 Admin 的内嵌邮件目录。图标为 `sp_heromselect_3`，邮件目录的 `stars` 指定物品显示星级。详见[六人名单及兑换](../../Server/Host/Inventory/README.md#5月光英雄自选书)。

## 每日任务奖励

[DailyQuest.json](DailyQuest.json) 作为 `AstralOath.DailyQuest` 随 Host 发布，为邮件活动 `dailyQuest` 的默认内容。管理页自定义该活动内容后以数据库为准。每天首次成功进入区服后，服务端把整套奖励合并到一封 `dailyQuest` 标准邮件，领取前不增加余额。配置决定标题、正文、有效天数、附件顺序、数量、名称和图标。当前有效期为投递后 30 天，在邮箱满时保留首次登录当天冻结的内容。修改配置只影响之后新记录的服务日。

| 名称 | 标识 | 数量 | 领取去向 |
| --- | --- | ---: | --- |
| 友情点数 | `friendship` | 200 | 背包及商店共用余额 |
| 金币 | `gold` | 300000 | 背包 |
| 天空石 | `skystones` | 100 | 召唤钱包 |
| 誓约书签 | `bookmarks` | 10 | 召唤钱包 |
| 银光传承石 | `silverTransmitStones` | 10 | 背包及商店共用余额 |
| 金光传承石 | `goldTransmitStones` | 1 | 召唤钱包 |

每日首次登录合并投递以上六项，均按普通物品入账。新邮件不发声誉或战斗金币增益。已冻结的邮件及历史增益不受影响。详见[服务端邮件规则](../../Server/Host/Mail/README.md#每日任务奖励)。

`letterTypes` 独立于 `templates.purpose`：`standard` 可批领，`gm` 必须逐封收信。维护、活动、开发测试和通知是用途，不从发件人名称推断行为。标题最多120字符，正文最多8000字符，最多20个附件，有效期1–90天，单项数量1–1000000，独立英雄/神器/装备单附件最多10件，展开总奖励不超过1000万、独立实例不超过100件。这些是项目安全规则，不冒称原作上限。

可入账种类为真实召唤钱包currency、通用材料material、同材料账本的energy、英雄hero、神器artifact、配置内训练装备equipment及确定性bundle。发送预览校验实际存在的英雄、神器和装备，并把名称、头像、展开奖励、星级及装备属性冻结。礼包不是随机或选一；`attachments` 保留外层，`rewards` 为展开的实际发奖规格。多个同材料先合并，再写同一内部operation下的唯一流水。配置下架不使已发邮件重新查目录或重抽属性。

免费誓约单抽用附件 `{"kind":"currency","key":"freeCovenant","quantity":3}` 发放。此例在领取时增加 3 次，图标沿用誓约书签，邮件名称标注领取当日有效。未领取时不计入额度，领取后的下一次区服日重置即失效。规则与扣减见[召唤服务](../../Server/Host/Summon/README.md#免费单抽与限定名单)。

`gm_gift` 的 `presentation=gmGift` 支持原片同封两阶段：领取权威成功后先封面，再展示2/5/5奖励；切换阶段不再次请求或再次入账。`cover=gm_gift` 是稳定表现标识，实际美术映射归Mail模块；特殊封面原目录ID尚待确认，不能据此声称已还原具体图像。

行动力是既有 `inventory_artifact_material` 内受控键 `energy`。邮件、GM 和正常摘要共用同一账本。邮件奖励可以超过自然回复上限，仍使用账号体力表的保险上限。起始体力、回复和等级上限由[账号等级配置](../PlayerRank/README.md#运行配置)统一管理。

变更后运行服务端Mail测试（隔离MySQL配置与命令见 [服务端](../../Server/README.md)）。目录非法、循环、乘法溢出、null附件、缺失发件人和已冻结奖励在下架后仍可领取均有回归。资源图标仅为稳定表现标识，目录通过不等于客户端图像、动画或声音通过。
