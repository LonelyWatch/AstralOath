# AstralOath

Unity 客户端、.NET 服务端及共享 C# 的单仓库地基。当前交付为基础设施演示：中文界面、C# Binder、HybridCLR 冷启动热更、DOTween 动画、Luban 配置、YooAsset 资源、Protobuf 回显、MySQL 幂等持久化及签名更新。另提供离线角色实验室，浏览首批角色骨骼、动态立绘、日语语音与技能演出。真实战斗规则、BP 与原作表现一致性仍待后续验收。

## 新会话与现行规则

从[文档接手入口](Docs/README.md)开始，先读[当前状态](Docs/ProjectStatus.md)与[通用规范](Docs/Development/ProjectStandards.md)。功能改动必须同步模块说明和[变更日志](Docs/Development/ChangeLog.md)。更新能力的已实现、历史实测和缺口见[地基复核](Docs/Delivery/FoundationReaudit.md)。

## 启动

需要 Windows、Node.js 22+、Unity **2022.3.62f3**。项目工具使用 PowerShell 7，首次初始化可由 Windows 自带的 PowerShell 5.1 引导安装。安装 Unity 的 Windows IL2CPP、Android Build Support、SDK/NDK/OpenJDK；Windows 原生构建还需 Visual Studio C++ 工具链和 Windows SDK。

本次 Android 构建环境：SDK platform 36、Build Tools 34.0.0、NDK 23.1.7779620、Unity 自带 OpenJDK/Gradle 7.5.1；项目固定 target API 36、minimum API 29。升级这些依赖需单独复验。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\SetupToolchain.ps1 -WithMySql -WithMcp
& .\.tools\powershell\pwsh.exe -NoProfile -File .\Tools\Config\Generate.ps1 -VerifyAccessors -SyncClient
```

初始化按 `Tools/dependencies.lock.json` 的固定版本和 SHA256 安装 PowerShell 至 `.tools/powershell`，不修改全局 PATH。Unity 的导表、签名和 HybridCLR 安装入口优先使用该项目副本，因此不依赖 Unity Hub 启动时继承的 PATH。离线 ZIP 或下载代理可先通过 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\SetupPowerShell.ps1 -ArchivePath <ZIP路径>` 或 `-Proxy <代理地址>` 安装，再执行上面的工具链初始化。下文的 `pwsh` 命令也可替换为 `& .\.tools\powershell\pwsh.exe`。

用 Unity 打开仓库，加载 `Assets/Game/Modules/FoundationDemo/Scenes/FoundationDemo.unity` 后播放。场景与 TMP 必需资源已经入库；重建演示可执行编辑器入口 `AstralOath.Editor.FoundationBuilder.CreateDemo`，或 `pwsh -File Tools/InvokeUnity.ps1 -Mode Generate` 在隔离副本生成并用 `Tools/SyncUnityGenerated.ps1` 同步回来。

按[服务端手册](Docs/Development/Server.md)准备 MySQL 8.4 独立数据库与账户，通过环境变量 `ConnectionStrings__MySql` 提供连接串。开发终端运行：

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:DOTNET_ROOT = "$PWD/.tools/dotnet"
& ./.tools/dotnet/dotnet.exe restore Server/Host --locked-mode
& ./.tools/dotnet/dotnet.exe run --project Server/Host -- migrate
& ./.tools/dotnet/dotnet.exe run --project Server/Host --no-restore
```

迁移成功后再启动服务。默认监听 `127.0.0.1:7728`，演示按钮发送实际 Protobuf 请求。HTTP 仅用于开发 loopback，生产使用有效 HTTPS 证书。数据库口令、更新私钥与证书不要写入仓库。

## 检查与构建

```powershell
# 数据库测试连接串指向专用测试库，不得指向正式库。
pwsh -File Tools/CheckFoundation.ps1 -RequireMySql -UnityTests
```

Windows x64、Android ARM64 ASTC/ETC2 的强更包、热更包和签名命令见[热更与强更构建](Docs/Development/HotUpdate.md)。首次迁移需安装对应平台的新母包。

总入口要求先提供 `ASTRALOATH_MYSQL_TEST`；现场界面回显另设 `ASTRAL_FOUNDATION_LIVE_TEST=1`，并保持开发服务运行。省略 `-RequireMySql` 可做无数据库检查，但数据库测试可能显示跳过。Unity 脚本使用 `.artifacts/UnityProject` 副本，日志在 `.artifacts/unity`，构建默认输出至仓库的 `.artifacts/builds`，避免锁住正在编辑的工程。

修改表后运行 `Generate.ps1 -VerifyAccessors -SyncClient` 更新客户端生成快照并一并提交；检查入口使用 `-CheckClient` 拒绝源表与快照不一致。签名更新必须包含同批业务程序集、配置、本地化及依赖资源。

GitHub Actions 执行源码边界、协议生成、配表及更新器检查；MySQL、Unity 授权、原生构建和设备运行另行验收。流水线不会部署服务或追踪国际服版本。

## 角色实验室

先执行 `git lfs pull` 获取角色资产及 FMOD 原生库，再选择 Unity `Tools/角色实验室/打开场景` 并运行。此场景独立于 FoundationDemo，不需要启动服务端。详细操作、配表、导入和 Windows 构建见[角色实验室手册](Docs/Development/CharacterLab.md)，已通过与未验证项见[执行台账](Docs/Plans/CharacterLab.md)。

## 文档导航

- [历史地基交付验证记录](Docs/Delivery/Foundation.md)：通过、阻塞和未执行项。
- [HybridCLR 迁移验证记录](Docs/Development/HybridclrValidation.md)：本轮构建、旧包更新和冷启动恢复实测及未验收项。
- [地基决策](Docs/Architecture/FoundationDecisions.md)、[HybridCLR 决策](Docs/Architecture/Adr/N007Hybridclr.md)、[客户端](Docs/Architecture/Client.md)、[服务端](Docs/Architecture/Server.md)、[配表与更新](Docs/Architecture/Content.md)。
- [AI 开发与 MCP](Docs/Development/AiWorkflow.md)、[项目规则](AGENTS.md)、[依赖版本与来源](Tools/dependencies.lock.json)。
- [UIBaseView 与预制体 Binder](Docs/Development/UiBinder.md)：统一命名、路径注册、单行绑定与 Hierarchy 快捷增删。
- [原始资源证据边界](Docs/Architecture/ResourceEvidence.md)、[下一阶段战斗验收](Docs/Delivery/BattleAcceptance.md)。

界面语言与语音语言分别配置，默认中文与日语。`D:\sevenepic` 保持只读，仅导入首批三角色及其依赖，不提交完整解包目录。国际服版本追踪仅在用户明确提出时执行。

## 第二批十人接入与最新任务边界

第二批十人采用后的目录为90人，配套RulesVersion 19；独立MySQL984/984、有图形PlayMode25/25及EditMode62/62按各自范围通过。实际来源、保留的表现/音频边界与发布回执见Docs/Delivery/HeroReleaseBatch2.md，本批尚未打包或部署。用户已授权跨会话协调并取消关机，任务结束不关机/重启。


## 2026-12-04 第三批十人接入（Rules20）

第三批十人接入后源码目录为100人，截止佛里蒂丝c1112含本人仍缺107人，按固定时间线继续推进。规则、043成长迁移、三槽UI与内部追加边界已接通，最终真实MySQL23/23及1140/1140、Python101/101和分项Native验收见[第三批记录](Docs/Delivery/HeroReleaseBatch3.md)。普通形态原片本轮获准跳过，未打包部署；用户已取消关机。

## 2026-12-04 第四批十名角色（Rules22）

第四批c3021–c3025、c3031–c3035新增十名后，源码目录110人；截至佛里蒂丝c1112（含）仍待97人，分界后3名继续隐藏。Rules22、046成长迁移、原生模型／技能图／原文及召唤入口完成。真实MySQL1386/1386零跳过、Python113/113，Native分项与未验范围见[第四批记录](Docs/Delivery/HeroReleaseBatch4.md)。未打包部署，用户已取消关机。
## 2026-12-05 第五批十名英雄（源码与验收）

第五批 c3041–c3045、c3051–c3055 已完成主干受限采用，源码目录120人、规则24、047成长迁移。闭包由837项基础路径与4份模块文档补充组成841项。同提交的精确源码树正式Generate已按排序合同复核并保持冻结目录哈希；最终N同步Main23+B05合并规则24后，编译、EditMode 1/1、PlayMode 2/2实际通过。

主干无数据库服务端实际1967总项：1851通过、116数据库项跳过、0失败。主干完整 MySQL：定向19/19、完整1967/1967，零失败、零跳过，含新增冷却四例；专属库、数据与临时凭据已清理（证据：.artifacts/HeroRelease/ToPolitis/B05/Database/FinalMergedStage/FinalReceipt.json）。同提交 Foundation 13 项门禁：13/13通过；源码门禁树e9cd14ab249d6191d4e58644b9732fd540e2a55f，随后仅本批验收文档状态更新（证据：.artifacts/HeroRelease/ToPolitis/B05/StageCI/Run2/FoundationReceipt.json）。 本段记录本提交源码验收，未发布Player；远端工作流由Root提交后另行核对。 [完整证据与边界](Docs/Delivery/HeroReleaseBatch5.md)。
