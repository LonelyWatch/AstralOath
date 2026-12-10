# 固定工具链安装

`Tools/SetupPowerShell.ps1` 按 `Tools/dependencies.lock.json` 校验归档摘要和候选版本，再将候选目录原子发布为本项目的 `.tools/powershell`。不通过修改版本或校验值处理临时安装失败。

Windows 发布重命名遇到 `ERROR_ACCESS_DENIED`、`ERROR_SHARING_VIOLATION` 或 `ERROR_LOCK_VIOLATION` 时，最多尝试六次，间隔依次为 100、200、300、400、500 毫秒；每次仍核对候选和目标路径，目标已经存在则停止，不能合并或覆盖另一份安装。其他错误立即失败。

持续失败会保留候选目录，并在异常中记录路径、尝试次数和原始 HRESULT。先核对实际错误与占用，再决定后续处理；保留目录不是安装成功。缓存位置、固定依赖及环境变量继续由现有项目环境入口管理。

回归使用正式安装脚本和真实 NTFS 句柄，覆盖短暂占用、持续占用、无占用和目标目录竞争。当前 Windows 日志没有证明远端哪一个进程占用候选目录，不把特定软件或 ACL 当作已确认根因。
