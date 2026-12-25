# AstralOath 本机运营后台

这是独立的 .NET 10 程序。它只监听本机回环地址，默认使用 [127.0.0.1:7729](http://127.0.0.1:7729/)。登录后可以查看运营指标、查找玩家、核对背包和交易、投递邮件。适用于运行本机开发服务的 Windows 账号，未设计多人在线授权或公网访问。

## 启动与维护

从仓库根目录使用 PowerShell 7.4 以上版本。需要先具备本项目的本地游戏服务启动描述、开发数据库、应用账号和 .NET 10 工具链。后台沿用 Tools/LocalPlay/EnsureServices.ps1 检查的本机游戏服务，检查服务器进程、程序摘要和数据库端口后构建并启动。后台入口为 [StartAdmin.ps1](../../Tools/StartAdmin.ps1)。

```powershell
& ./.tools/powershell/pwsh.exe -File ./Tools/StartAdmin.ps1
& ./.tools/powershell/pwsh.exe -File ./Tools/StartAdmin.ps1 -Action Status
& ./.tools/powershell/pwsh.exe -File ./Tools/StartAdmin.ps1 -Action Restart
& ./.tools/powershell/pwsh.exe -File ./Tools/StartAdmin.ps1 -Action Restart -RotatePassword
& ./.tools/powershell/pwsh.exe -File ./Tools/StartAdmin.ps1 -Action Stop
```

第一次启动会生成随机密码，保存在本机当前 Windows 用户的 `.artifacts/Admin/Private/Access.txt`。不要提交或转发密码、私有目录和导出文件。需要更换端口时给启动和维护命令传入相同的 `-Port`。默认读取本项目开发库的 `localapp.xml`，工作区另有配置时用 `-CredentialFile` 指定当前用户导出的应用凭据。更新本机游戏服后用 Restart 同步邮件 CLI。后台独立停止，不停止游戏或数据库。运行期间使用当前构建的文件，更新后台也需 Restart。未注册系统开机自启。

## 操作

- 总览显示北京时间当天的新增、活跃、战斗、近七天趋势和近期操作。活跃按审计参与者统计，包含例行结算，不能作为实时在线人数。
- 在搜索框输入昵称或完整编号，点击玩家名称打开档案。列表可翻页、切换每页条数、筛选和导出当前页 CSV。详情各分组展示最近或排序靠前的 20 条。具体范围见[只读查询](Queries.md)。
- 发放物品请从玩家档案进入投递中心，或填写明确的玩家 ID。核对模板、有效期、附件和预览结果再确认。支持按批次查看和重试满箱投递。详见[邮件管理](Mail.md)。
- [邮件活动](http://127.0.0.1:7729/#campaigns) 可以配置一次登录、每日登录、一次定时、每日定时、每周定时。管理页按北京时间显示。一次登录的注册上下界不含边界时刻。每日登录可限制注册起点（含）和服务日数，见[新人欢迎礼包](Mail.md#新人欢迎礼包)。预览会给出当前符合条件的人数，新注册账号仍按登录时的实际条件判定。已发邮件不跟随活动编辑改变。
- [卡池排期](http://127.0.0.1:7729/#banners) 可以编辑普通 UP、神秘召唤、自选组合召唤，或复制为新期。誓约、月光常驻池只读。活动起点包含在内，结束时刻不包含在内。长期开放的神秘池轮换前先为当期指定结束时间，再复制为新期。只调整当期神秘名单时可保持结束时间留空。编辑时检查保底归属，模板所列票价和概率不开放修改。
- 后台操作通过本机服务器命令执行。网页不接收 SQL、服务器路径或数据库账号。独立开发库默认使用当前服务启动文件同级 Private 目录内的 localapp.xml，历史启动入口保留原路径。

## 验证

`node --test Server/AdminTests/PanelTests.mjs` 验证页面的编辑、时间转换和预览确认。`dotnet test Server/AdminTests` 验证会话、接口入参和邮件约束。实际查询回归需设置只指向隔离库的 `ASTRAL_ADMIN_QA_DB`，并准备相应的游戏数据。缺少测试库时该用例会明确跳过。不要将真实玩家凭据填入测试或日志。

## 随服务端发布

用 [Publish.ps1](../Ops/Publish.ps1) 的 `-IncludeAdmin` 开关产出 `Admin` 和 `Game`。在受信任的服务器桌面上使用独立进程，不将管理页面映射到游戏端口或公网。管理进程单独设置以下变量。

- `ASTRAL_ADMIN_DB` 指向同机的专用 MySQL 库，地址必须写 `127.0.0.1`，按实际实例填写端口和账号。确认库名与游戏服一致。
- `ASTRAL_ADMIN_PRIVATE` 是下载目录以外的受限绝对路径，保存独立的 `Access.txt`，口令至少 24 个字符。目录还需允许当前管理账户写入操作记录。
- `ASTRAL_ADMIN_SERVER_DLL` 指向同批 `Game/AstralOath.Server.dll`，`ASTRAL_ADMIN_DOTNET` 指向 .NET 10 的 `dotnet.exe`，均用绝对路径。端口可用 `ASTRAL_ADMIN_PORT` 设置，默认 7729。

从发布目录启动 `AstralOath.Admin.exe`，在服务器本机浏览器登录。先核对卡池与活动列表，再预览写入范围。完整操作顺序见[上线检查](../../Docs/Delivery/ShipPrep.md)。
