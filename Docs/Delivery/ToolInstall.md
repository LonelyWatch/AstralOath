# Windows 工具链发布重命名失败

提交 `217494e1d6c18f580f28456c2ab216a373a26f9f` 的远端 [Foundation run 48496463344](https://github.com/LonelyWatch/AstralOath/actions/runs/48496463344) 在固定 PowerShell 7.6.9 的目录发布步骤失败。归档摘要、解压和候选版本检查已经通过；`Directory.Move` 被 Windows 拒绝，SDK 安装及业务检查尚未执行。远端未记录持有句柄的进程，不能将其断言为下载失败、杀毒软件或固定 ACL 错误。

对原脚本施加不共享删除权限的真实 NTFS 文件句柄后，在相同发布语句取得真实失败，底层 HRESULT 为 `0x80070005`。修正只对三类指定 Windows 发布错误做有界重试，保留原子移动、固定版本／摘要校验和路径约束。持续失败保留原异常、上下文和候选目录，不把失败写为成功。[维护边界](../Development/ToolInstall.md)

四项真实回归通过：短暂占用在第二次移动成功；持续占用在六次后失败且候选完整、原始 HRESULT 保留；无占用一次成功；并发目标创建后拒绝发布且保留目标。原始失败、最终日志和精确两文件 SHA 见 `.artifacts/HeroRelease/HeroArtReview20261210/CIInstallFix/Ready.json`。

采用时 Main 已更新为 `311c56df38be920e5437b354f6d0430a0da00d62`。相对上述提交仅 README 与变更日志变化，两份工具脚本只发生 CRLF 换行；逐字规范化核对后采用窄修，未改写外部文档或历史。新的远端 CI 结果需要在推送后另行核实；本记录不把本机回归当作远端成功。

修复提交 `d81801d5d4c49f79efaa4fef97a567eaa2bad3f1` 的远端 [Foundation run 48502456633](https://github.com/LonelyWatch/AstralOath/actions/runs/48502456633) 已完成且全部步骤成功，包含固定工具安装、业务地基和协议可重复生成；实际按head SHA核对。先前失败及其未知句柄持有者的边界保留。
