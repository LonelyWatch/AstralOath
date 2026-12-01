# AstralOath R59 本机试玩

双击原有的 `独立试玩.cmd` 下载更新。出现「更新完成」后点击「退出游戏」，再从同一入口启动。Windows 母包仍为 0.1.28，重开后加载签名内容 59。游戏服务随 R59 更新，钱包余额、英雄养成与觉醒信息使用新的服务端响应。原库已有 037 项迁移，玩家进度继续保存在原库。

也可将 ZIP 完整解压后双击根目录的 `独立试玩.cmd`。本机默认项目目录为 `D:\UnityProjects\AstralOath`，移至其他位置时设置 `ASTRAL_OATH_WORKSPACE`。游戏与更新服务使用回环端口 7852 和 5392。运行入口时可传入 `-VerifyOnly` 校验文件和服务，或传入 `-ServicesOnly` 仅启动服务。运行日志位于项目的 `.artifacts/windows-r59/local/runtime/`。

本机已完成 R58→R59 安装并按提示退出重启，原有玩家数据保留。画面对照、实际测试、已知三项细节残差及音频实播缺口见 [R59 截图报告](../../docs/delivery/2026-12-01-r59-ui-review.html)。
