# 配置生成工具

神器模板接受 1 至 5 星，低于 3 星时禁止设为可召唤。改动源表后执行 `./Tools/Config/Generate.ps1 -VerifyAccessors -SyncClient`，再以 `-VerifyAccessors -CheckClient` 校对发行配置。

`Generate.ps1 -VerifyAccessors -SyncClient` 负责 Luban 源表与既有运行时客户端快照；`-CheckClient` 用于只读比对客户端输出，不与 `-SyncClient` 同用。

战斗文案在验证／导出读取边界统一为逻辑LF换行，再进行JSON转义；Windows工作区和Git／CI的quoted多行CSV须生成相同字节。`Tests/Content/MessageLf.ps1`使用真实完整文案及正式导出，检查两种输入一致、中文与顺序不变、其它目录字段和源CSV不变，并随Foundation门禁执行。修改文案后仍按正式入口重生成，不手修客户端快照。

普通装备强化走独立的 `GeneratEquiEnhan3CEA.py` 入口，内部调用纯数值生成器 `EquipEnhance.py`。唯一作者源为 `Config/Equipment/EnhanceRules.json`；不再从手改强化 CSV 或 `--import-export` 重建配置。运行项目 Python：

```powershell
& ./.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe -B Tools/Config/GeneratEquiEnhan3CEA.py
& ./.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe -B Tools/Config/GeneratEquiEnhan3CEA.py --check
& ./.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe -B Tools/Config/TestEquipExpand.py
```

该入口重生成三张数值 CSV、来源收据及 `EquipmentEnhancementSource.g.cs`；`--check` 不写文件，检查时接受原生 Git CRLF/LF 等价。配置结构、部位主属性、概率总量与有限范围先验证。普通 35 格共享原表倍率/经验曲线，并保留已核 70/85 曲线及概率；缺少公开分布的格使用源中明确标记的可调推算策略，不把范围均匀抽样当原版算法。

强化页面通过服务端 `/api/inventory/equipment/enhancement-rules` 取当前 profiles/materials/successes，无需额外 Luban 强化快照或 Unity 生成。修改后重新发布 Host；已冻结副本装备不会在结算重新生成。详细语义见 [装备源](../../Config/Equipment/README.md) 与 [强化专题](../../Docs/Development/EquipmentEnhancement.md)。

等级行可用 `fixedGrade=epic` 声明来源固定的传说装备。生成器核对六部位的来源、唯一主属性和对应的公开增量表，只生成传说曲线，并从普通副本可用等级 `IsDungeonLevel` 中排除该档。88 级竞技场套装使用这一配置。
