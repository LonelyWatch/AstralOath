# AstralOath

**Unity 客户端 · 服务端权威战斗 · 可复现的战斗回放**

[启动项目](#启动) · [检查与构建](#检查与构建) · [文档导航](#文档导航) · [参与协作](Contributing.md) · [免责声明与素材](Notice.md)

开发中的回合制角色养成项目，包含英雄背包与养成、召唤、竞技场选禁、服务端权威战斗和回放。Unity 客户端与 .NET 服务端共用纯 C# 战斗规则；客户端使用 HybridCLR 和 YooAsset 加载业务代码与资源。

## 项目概览

- **客户端与服务端分工**：界面负责交互与表现，账号、资源变更和战斗结算由项目服务端校验。
- **战斗与回放同源**：共享规则保持纯 C#，战斗记录包含复现所需的数据与版本身份，历史表现资源按归档加载。
- **独立资源流程**：角色实验室用于离线预览；正式客户端通过签名内容加载业务程序集与资源。
- **按证据记录现状**：功能是否完成、实机验证和分发版本以[当前状态](Docs/ProjectStatus.md)与对应交付记录为准，源码能力不等同于已发布包能力。

本项目是个人学习游戏开发的非官方实验，感谢《第七史诗》原作创作者的劳动。项目使用的相关素材尚未获得权利人授权，我们不以学习、免费或非商业为由主张免责。如权利人要求停止使用或清除素材，我们会全力配合，及时停止展示与分发，并清理我们能够控制的仓库和资源包。完整说明见[项目声明与素材处理承诺](Notice.md)。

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

日常客户端修复使用[双端增量热更](Tools/Hotfix/README.md)。其他发行需求在 Unity 点击 **Tools → 打包工具**，选择平台和热更／强更，首次填好签名及下载地址后即可直接打包，参数会记住。命令行入口、Android 签名与服务端独立发布见[打包手册](Docs/Development/HotUpdate.md)。

```powershell
# 源码、协议、配表及服务端检查；未配置测试数据库时，数据库用例会跳过。
& .\.tools\powershell\pwsh.exe -NoProfile -File .\Tools\CheckFoundation.ps1

# 完整数据库与 Unity 检查：连接串必须指向可写的独立测试库。
$env:ASTRALOATH_MYSQL_TEST = Read-Host '输入专用测试库连接串' -MaskInput
& .\.tools\powershell\pwsh.exe -NoProfile -File .\Tools\CheckFoundation.ps1 -RequireMySql -UnityTests
```

修改 `Config/Tables` 后重新运行 `Generate.ps1 -VerifyAccessors -SyncClient`；提交前使用 `-VerifyAccessors -CheckClient` 检查快照。Unity 检查在 `.artifacts/UnityProject` 副本运行，日志写入 `.artifacts/unity`。

`node Tools/CheckPaths.mjs` 检查项目自有文件名与配置／来源清单中的 ASCII 路径合同；常规 `Tools/Validate.mjs` 和提交前 `--staged` 已包含该检查。重新导入外部原资源时，使用明确参数或 `ASTRAL_SOURCE_ROOT` 指定只读来源根，来源 ID 的登记见 [SourceOrigins.json](Config/SourceOrigins.json)，不在配表写个人电脑目录。

Windows、Android、最小强更包及签名热更包的命令见[热更与强更构建](Docs/Development/HotUpdate.md)。

## 文档导航

- [项目文档](Docs/README.md)：架构、功能模块、运行与运维入口。
- [配置与生成](Config/README.md)、[服务端接口](Server/README.md)、[UI View/Binder](Docs/Development/UiBinder.md)。
- [开发约定](AGENTS.md)与[通用规范](Docs/Development/ProjectStandards.md)。
- [当前状态](Docs/ProjectStatus.md)与[版本交付记录](Docs/Delivery)：功能边界和各版本证据。

## 反馈与协作

问题反馈和功能建议通过 [Issues](https://github.com/LonelyWatch/AstralOath/issues) 提交，开发贡献通过 [Pull requests](https://github.com/LonelyWatch/AstralOath/pulls) 评审。较大改动先说明目标与范围，避免重复工作；提交问题时附版本、复现步骤及脱敏证据。

代码、界面还原、测试、文档和原创替代素材均可参与。协作申请、问题模板、提交检查和使用许可申请见[参与协作](Contributing.md)。不要在公开反馈中附密码、授权码、令牌、完整玩家数据或未获授权的原始资源包。

## 许可与免责声明

项目自有代码沿用仓库现有的 [GNU GPL v3 许可证](LICENSE)，具体权利及分发义务以许可证正文为准。第三方组件保留各自许可；游戏画面、角色、美术、语音、字体与商标的权利另行说明，不因代码许可而一并授权。

本项目仍在学习与开发阶段，测试前请保留独立数据备份。我们尊重原作及第三方权利人的意见，愿意配合停止使用、替换或清除相关内容；这份声明不能替代授权，也不能免除应承担的责任。素材处理承诺、权利反馈与授权申请方式见 [Notice.md](Notice.md)。
