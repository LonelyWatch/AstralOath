# 游戏内邮件目录

[GoldMakeup.json](GoldMakeup.json) 用于金币副本补偿。三个占位符依次显示应补总额、本封数量和领完后待发余额。金额来自已核验的回执，仅由服务端分批发放。普通运营邮件的数量上限保持不变。

`Catalog.json` 维护邮件模板、发件人、礼包和基础资源。运营管理页还会从[目标服](../../Server/Host/Mail/README.md#运营目录)加载在册物品、英雄、神器及固定装备。Host 以 `AstralOath.MailCatalog` 嵌入源 JSON，加载时检查 schema、rulesVersion、普通及 GM 两种行为、唯一 ID、引用、数量、纯文本长度、嵌套循环、深度与实际可入账资源。客户端从鉴权的 `GET /api/mail/catalog` 读安全目录。修改目录后需要重新发布 Host。

## 物品说明与图标核对

邮件、通用领奖和商店礼包按物品编号读取 [RewardItemText](../../Assets/Game/Common/HotUI/RewardItemText.cs)。本轮逐项比对了其中 49 条说明和商店 43 条独立道具说明。组合礼包仍按实际内容列出数量，赛季装备仍按本项目配置展示属性。

文案取自项目已有的简中导出 `text.zhs.json`。可在本地 `.artifacts/HeroRelease/ToPolitis/B03/RootData/Exports/` 查看文本，在 `.artifacts/mail-ui-followup/tooltip-reference/` 查看 `item_token.source.json` 和 `item_material.source.json`。先按原编号取 `desc`、`desc_category` 和 `icon`，再查简中文本。召唤券、知识罐和外壳直接核对下表中的文本键。原始文件不随项目发布。[国服商店资料](https://www.taptap.cn/moment/421918390450390405)用于交叉核对物品用途。

| 项目编号 | 原表编号或文本键 |
| --- | --- |
| `flags`、`conquest`、`friendship`、`energy` | `to_pvpkey`、`to_pvpgold`、`to_friendpoint`、`to_stamina` |
| `gold`、`skystones`、`leif`、`stigma`、`powder` | `to_gold`、`to_crystal`、`to_light`、`to_stigma`、`to_powder` |
| `silverTransmitStones`、`goldTransmitStones` | `to_hero1`、`to_hero2` |
| `bookmarks`、`epicBookmarks`、`galaxyBookmarks`、`mysticMedals` | `to_ticketrare`、`to_ticketrare_wish`、`to_ticketmoon`、`to_ticketspecial` |
| `lesserCharm`、`greaterCharm`、`epicCharm`、`potentialShard` | `ma_est2f`、`ma_est4f`、`ma_est6f`、`ma_devotion1` |
| 企鹅、精灵之花、魔罗戈拉、两种灵药、装备与饰品强化石 | 原编号相同，包括 `ma_m8011` 至 `ma_m8031` 三档、`ma_elemental_1` 至 `ma_elemental_3`、`ma_moragora1`、`ma_gradejump_1`、`ma_awakenjump_1`、`ma_est2e/4e/6e`、`ma_est2j/4j/6j` |
| `heroTicket45` 与 `sp_herobox_3`、`heroTicket5` | `sp_hero45_de`、`sp_hero5_de` |
| `sp_artibox_3`、`artifactTicket5`、`bottle`、`ma_que006` | `sp_eqf45_de`、`sp_eqf5_de`、`ef500_desc`、`ma_azimanak6_de` |

49 条中有 41 条说明与简中导出逐字一致，计入使用同一说明的不同物品编号。`nicknameTicket` 只取 `ma_coupon_name_de` 首句，省略了旧版昵称券取消后从邮箱重新接收的操作。其余 7 条依据本项目规则撰写。旧邮件中的 `reputation`、`dailyGoldBoost` 保留历史说明，`voucher` 和 `freeCovenant` 说明本地抵扣与有效期，`rookie_hero_choice`、`rookie_artifact_choice`、`moonlight_hero_choice` 按本地自选范围显示，月光箱明确限定第一期羁绊六人。

[089 迁移](../../Server/Host/Foundation/Migrations/089ItemDescriptions.sql)核对 28 条背包、11 条梅露铃签到和两条萌新签到默认配置，只更新仍与原默认值相同的字段。运营另配的说明、领取流水和历史附件保持原样。新发邮件使用 `to_goldtransmit` 对应金光传承石 `token_hero2`，`to_epic` 对应史诗书签 `token_ticket_rare_2`。若要单独刷新两张图片和来源清单，可配置 `ASTRAL_SOURCE_ROOT` 后执行 `python Tools/Mail/ImportMailAssets.py --tokens-only`，保留原图标 GUID。

## 新手月光自选

在后台邮件活动中使用 `registeredLogin` 和注册时间条件，附件选 `material:moonlight_hero_choice`，数量填 1。活动由管理员发布，数据库迁移只登记物品。一个账号在本区服同一活动下最多收到一封，实际领取后增加背包里的「5★月光英雄自选箱」。发件前需应用至 [087 迁移](../../Server/Host/Foundation/Migrations/087MoonlightBox.sql) 并更新配套 Host 和 Admin。图标为 `sp_heromselect_3`，邮件目录的 `stars` 指定物品显示星级。详见[六人名单及兑换](../../Server/Host/Inventory/README.md#5月光英雄自选箱)。

已有注册活动需在管理页打开原活动，按需更新标题或正文，预览确认附件已显示新名称，再以原编号和当前版本保存。保留原触发方式、时间条件和启用状态。新投递采用更新后的名称，已有投递和排队附件保留原快照，可照常领取。重新创建活动会产生新的活动编号和投递记录。

## 新人欢迎礼包

[095WelcomeMail.sql](../../Server/Host/Foundation/Migrations/095WelcomeMail.sql) 首次写入普通每日登录活动「新人欢迎礼包」。北京时间 2026 年 12 月 26 日零点起注册的玩家，在含注册日在内的前 3 个服务日里，每个登录日可收到一封有效期 7 天的普通邮件。每封含誓约书签 150 个（`currency:bookmarks`）和绿色史诗书签 50 个（`currency:epicBookmarks`），可一键领取。日界为北京时间凌晨 3 点，离线错过不补。

调整后续发放内容时，在[后台邮件活动](../../Server/Admin/Mail.md#新人欢迎礼包)编辑既有活动。重复迁移保留管理页已保存的版本。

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

可入账种类为货币（召唤钱包、旗帜和征服点数）currency、通用材料material、体力energy、英雄hero、神器artifact、训练及竞技场固定装备equipment和确定性bundle。发送预览校验实际存在的英雄、神器和装备，并把名称、头像、展开奖励、星级及装备属性冻结。礼包不是随机或选一；`attachments` 保留外层，`rewards` 为展开的实际发奖规格。多个同材料先合并，再写同一内部operation下的唯一流水。配置下架不使已发邮件重新查目录或重抽属性。

免费誓约单抽用附件 `{"kind":"currency","key":"freeCovenant","quantity":3}` 发放。此例在领取时增加 3 次，图标沿用誓约书签，邮件名称标注领取当日有效。未领取时不计入额度，领取后的下一次区服日重置即失效。规则与扣减见[召唤服务](../../Server/Host/Summon/README.md#免费单抽与限定名单)。

`gm_gift` 的 `presentation=gmGift` 支持原片同封两阶段：领取权威成功后先封面，再展示2/5/5奖励；切换阶段不再次请求或再次入账。`cover=gm_gift` 是稳定表现标识，实际美术映射归Mail模块；特殊封面原目录ID尚待确认，不能据此声称已还原具体图像。

行动力是既有 `inventory_artifact_material` 内受控键 `energy`。邮件、GM 和正常摘要共用同一账本。邮件奖励可以超过自然回复上限，仍使用账号体力表的保险上限。起始体力、回复和等级上限由[账号等级配置](../PlayerRank/README.md#运行配置)统一管理。

变更后运行服务端Mail测试（隔离MySQL配置与命令见 [服务端](../../Server/README.md)）。目录非法、循环、乘法溢出、null附件、缺失发件人和已冻结奖励在下架后仍可领取均有回归。资源图标仅为稳定表现标识，目录通过不等于客户端图像、动画或声音通过。
