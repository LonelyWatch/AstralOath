# AstralOath

开发中的回合制角色养成项目，包含英雄背包与养成、召唤、竞技场选禁、服务端权威战斗和回放。Unity 客户端与 .NET 服务端共用纯 C# 战斗规则；客户端使用 HybridCLR 和 YooAsset 加载业务代码与资源。

## 环境

- Windows、Git 与 Git LFS、Node.js 22+。
- Unity **2022.3.62f3**，版本以 [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt) 为准。
- .NET SDK **10.0.403** 和 PowerShell 7 由项目初始化脚本安装到 `.tools`。
- 运行服务端需要 MySQL 8.4，以及独立的开发数据库和具有迁移、读写权限的账户。

构建 Windows Player 还需要 Unity Windows IL2CPP 模块、Visual Studio C++ 工具链及 Windows SDK；Android 构建环境见[构建手册](Docs/Development/HotUpdate.md)。固定工具版本及校验值在 [dependencies.lock.json](Tools/dependencies.lock.json)。

## 启动

以下命令均在仓库根目录执行。

### 1. 获取资源并初始化工具

```powershell
git lfs install
git lfs pull
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\SetupToolchain.ps1
& .\.tools\powershell\pwsh.exe -NoProfile -File .\Tools\Config\Generate.ps1 -VerifyAccessors -SyncClient
```

如需下载项目锁定的 MySQL 二进制，初始化时添加 `-WithMySql`；该选项不创建数据库或启动 MySQL 服务。MCP 和角色重新导入环境按需配置，不影响使用已入库资源。

初始化不会切换当前终端。执行以下命令进入项目的 PowerShell 7 终端，再继续后续步骤：

```powershell
& .\.tools\powershell\pwsh.exe -NoProfile
```

### 2. 启动开发服务端

先创建独立的 UTF-8 开发库，再在 PowerShell 7 中提供连接串。连接串格式例如 `Server=127.0.0.1;Port=3306;Database=astraloath_dev;User ID=astraloath_dev;Password=本地密码`。

```powershell
$env:DOTNET_ROOT = Join-Path $PWD '.tools/dotnet'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__MySql = Read-Host '输入开发数据库连接串' -MaskInput
& .\.tools\dotnet\dotnet.exe restore .\Server\Tests\AstralOath.Server.Tests.csproj --locked-mode
& .\.tools\dotnet\dotnet.exe run --project .\Server\Host --no-restore -- migrate
& .\.tools\dotnet\dotnet.exe run --project .\Server\Host --no-restore
```

迁移成功后服务默认监听 `http://127.0.0.1:7728`。访问 `/health/live` 检查进程，访问 `/health/ready` 检查数据库连接。监听、HTTPS、SMTP 和运行账户配置见[服务端手册](Docs/Development/Server.md)与[接口说明](Server/README.md)。真实连接串和私钥保存在本地私密配置中。

### 3. 在 Unity 中运行游戏

保留服务端终端，在另一个 PowerShell 终端执行：

```powershell
Remove-Item Env:ASTRAL_EDITOR_CONTENT -ErrorAction SilentlyContinue
$env:ASTRAL_FOUNDATION_URL = 'http://127.0.0.1:7728'
& .\.tools\powershell\pwsh.exe -NoProfile -File .\Tools\Open-Unity.ps1
```

Unity 中选择 **Tools → 游戏主页 → 打开启动场景**，打开 `Assets/Game/Modules/Home/Scenes/GameHome.unity` 后播放。点击标题页登录，使用账号完成认证和选服，资源检查通过后轻触进入主页。Editor 和开发构建不再默认使用游客。注册发码配置见 [SMTP 接入](Docs/Development/SmtpSetup.md)。

环境变量需要在启动 Unity 前设置；编辑器已经打开时，先保存并正常退出，再从上述终端打开。`FoundationDemo.unity` 用于基础设施演示。在线对战与历史回放还需要客户端和 Host 使用匹配的表现归档，见[启动与内容配置](Assets/Game/Bootstrap/README.md)。

## 角色实验室

CharacterLab 是独立的离线角色预览入口，可查看已导入的骨骼、立绘、语音和技能演出，无需游戏服务端。按[构建手册](Docs/Development/HotUpdate.md)准备 HybridCLR 与 Windows 构建环境后，生成专用测试包：

```powershell
& .\.tools\powershell\pwsh.exe -NoProfile -File .\Tools\InvokeUnity.ps1 -Mode CharacterLabWindows
```

输出位于 `.artifacts/characterlab-builds`。场景、资源和操作说明见[角色实验室手册](Docs/Development/CharacterLab.md)。

## 检查与构建

```powershell
# 源码、协议、配表及服务端检查；未配置测试数据库时，数据库用例会跳过。
& .\.tools\powershell\pwsh.exe -NoProfile -File .\Tools\CheckFoundation.ps1

# 完整数据库与 Unity 检查：连接串必须指向可写的独立测试库。
$env:ASTRALOATH_MYSQL_TEST = Read-Host '输入专用测试库连接串' -MaskInput
& .\.tools\powershell\pwsh.exe -NoProfile -File .\Tools\CheckFoundation.ps1 -RequireMySql -UnityTests
```

修改 `Config/Tables` 后重新运行 `Generate.ps1 -VerifyAccessors -SyncClient`；提交前使用 `-VerifyAccessors -CheckClient` 检查快照。Unity 检查在 `.artifacts/UnityProject` 副本运行，日志写入 `.artifacts/unity`。

Windows、Android、最小强更包及签名热更包的命令见[热更与强更构建](Docs/Development/HotUpdate.md)。

## 文档导航

- [项目文档](Docs/README.md)：架构、功能模块、运行与运维入口。
- [配置与生成](Config/README.md)、[服务端接口](Server/README.md)、[UI View/Binder](Docs/Development/UiBinder.md)。
- [开发约定](AGENTS.md)与[通用规范](Docs/Development/ProjectStandards.md)。
- [当前状态](Docs/ProjectStatus.md)与[版本交付记录](Docs/Delivery)：功能边界和各版本证据。
