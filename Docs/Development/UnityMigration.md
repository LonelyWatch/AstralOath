# Unity 编辑器迁移

## 2026-12-25 复查

旧版本入口仍是指向 D 盘安装的目录联接。原备份路径已不存在，本次没有删除安装目录或备份，未核实实际释放的磁盘空间。

## 2026-12-09 迁移记录

Unity 2022.3.62f3 的实际安装已复制到 `D:/AstralOathData/Tools/Unity/2022.3.62f3`，主项目已由该位置的 Editor 启动。原 `C:/Program Files/Unity/Hub/Editor/2022.3.62f3` 现在是指向该 D 盘目录的 NTFS junction；项目原有启动、测试和构建入口继续可用，无需将本机新路径写入工具源码。

迁移当天原安装暂存于 `C:/Program Files/Unity/Hub/Editor/UnityMoveBackup`。自动审批拒绝删除该目录，备份保留至当次检查结束。备份逻辑大小为 16,394,861,759 字节（约 15.27 GiB）。

## 已验证

- 完整复制 129,687 个文件；逐文件 SHA-256、文件集合、长度及修改时间全部一致，源和目标在校验期间稳定。最终校验实际完成耗时 367 秒；首个校验脚本有语法错误且未执行，修正后才运行完整校验。
- D 盘 Editor 实际执行 `-version`，退出 0，返回 `2022.3.62f3`。
- 在任务独立的空项目实际启动 Editor 并执行检查，退出 0；Windows 与 Android 构建目标均受支持。SDK 的 adb、NDK 入口与 OpenJDK 均存在。
- 旧路径联接已从原生 Windows 管理共享视图复核，确实指向 D 盘；通过旧路径执行 `-version` 同样退出 0。
- 使用 `Tools/Open-Unity.ps1 -Unity <新 Editor 可执行文件>` 打开主项目；进程 55456 的实际可执行文件在 D 盘，项目参数指向主工作区，启动日志记录版本及程序集重载。
- 删除被拒后又只读复核备份与新安装的全部文件集合、长度和时间，仍对应此前完整 SHA 清单。备份保留，不把清理写作成功。

## Hub 与后续入口

Unity Hub 的默认新 Editor 安装目录已设为 `D:/AstralOathData/Tools/Unity`。Hub 已登记同版本的旧入口，CLI 添加新路径实际返回 `EDITORS_ADD_ALREADY_IN_LIST`；最终保留该登记，经兼容联接访问 D 盘安装。没有手改 Hub 数据库、下载新 Editor 或升级工具版本。

正常打开项目仍使用 `Tools/Open-Unity.ps1`，现有默认入口经联接落到 D 盘。也可通过 `-Unity` 明确指定 D 盘可执行文件。项目源码、Assets、Packages、ProjectSettings、数据库与运行服务不属于此次迁移内容。

本次属于文件系统与安装位置调整，无原版游戏画面、音效或特效差异验收；未重新打包，未将启动及构建目标识别等同于完整游戏或实际平台构建通过。

## 本机证据

完整回执在主工作区 `.artifacts/UnityMigration/`：`Preflight.json`、`Copy.log`、`CopyExit.json`、`VerifiedFiles.json`、`Verification.json`、`Probe/Receipt.json`、`ProbeExit.json`、`Version.json`、`AliasVersion.json`、`Switch.json`、`BeforeRetire.json`、`MainLaunch.txt` 与 `Completion.json`。主项目日志为 `.artifacts/unity/Editor.log`。这些本机清单与日志不进入 Git。
