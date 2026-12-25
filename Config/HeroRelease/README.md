# 英雄时间线与开放配置

本模块保存英雄首次开放的固定时间线，并为英雄列表、编队、竞技场、召唤、邮件和开发发放提供统一的开放分界。

## 文件与入口

- [Timeline.json](Timeline.json)：英雄 ID、原始星级、UTC 日期、来源、日期精度，以及 `cutoffId` 和竞技场角色替换配置。
- [Missing.md](Missing.md)：时间线与项目已配置英雄的差集，由工具生成。
- [战斗英雄源表](../Tables/battle_heroes.csv)与[运行时目录](../../Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json)：判断角色是否已经接入。
- [ReleaseQueue.py](../../Tools/CharacterAssets/ReleaseQueue.py)：离线校验上述输入，并生成缺失清单及 CSV。

## 配置英雄转职

[Specialty.json](Specialty.json) 的 `cost` 为正整数，表示每个英雄实例首次转职需要的天空石数量，当前为 120。修改后重新构建并发布服务端。已有解锁记录继续免费，未确认的旧价格需要重新获取。

`pairs` 每行用 `hero` 和 `specialty` 连接普通与转职模板。两个 ID 均须开放，每个 ID 只能出现在一组里。新增时检查职业、属性、星座、成长预设及三个公开技能槽的可强化阶数，并运行 `FormCatalogTests` 与实库 `HeroFormTests`。

## 使用开放分界

`cutoffId` 指向有明确开放日期的英雄，包含该英雄及分界同日；设为 `null` 时开放项目已配置的全部英雄。转职、不同属性和同名异形态使用各自 ID。

Host 嵌入 `Timeline.json`，修改开放配置后需要重新发布 Host。准入校验影响新的选择和操作；库存实例、资源和历史战局保留。具体角色的规则、养成和资源接入见[角色配表](../../Docs/Development/BattleCharacterData.md)与[角色导入](../../Docs/Development/CharacterAssetImport.md)。

## 刷新派生列表

在仓库根目录使用 Python 3.10 或更新版本，基于已保存的时间线离线生成：

```powershell
python Tools/CharacterAssets/ReleaseQueue.py --output Config/HeroRelease/Missing.md --csv .artifacts/HeroRelease/Timeline.csv
```

只查看校验结果和缺失清单时，省略两个输出参数。修改战斗源表后先运行 `Tools/Config/Generate.ps1 -VerifyAccessors -SyncClient`，保持源表与运行时目录一致；不要手改生成目录或 `Missing.md`。

## 来源与排序

时间线的版本日期由 `asOfUtc` 标识。每行保留来源和证据精度：`corroborated` 为可追溯公告或实际开放证据，`indexed` 为日期索引线索，`earlyRoster` 为只能确认最迟已列名日期的早期名录。`knownByUtc` 不等于精确开放日。

队列按已记录日期和 ID 稳定排序；日期待考项在接入前核对首发证据。离线工具不会查询国际服。重新跟踪版本和更新这份时间线需单独明确要求。

历史批次、已验证范围和来源差异保存在[交付记录](../../Docs/Delivery)，开发约定见[通用规范](../../Docs/Development/ProjectStandards.md)。
