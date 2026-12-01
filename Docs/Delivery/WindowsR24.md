# Windows 本机试玩包 0.1.23 / R24

**已有 R23 客户端可沿用。** 启动后下载 8 个变更文件，共 69,301,960 字节（66.09 MiB），按更新提示退出并重新打开。新装请完整解压压缩包，运行「启动试玩.cmd」。服务就绪后每次运行根目录的 `AstralOath-Play.exe` 都会打开一个独立窗口。

## 构建与分发

- 从 `d0beaec77e436653a757672a7689bcde34137ab2` 复核 23,280 份 Git/LFS 输入。热更复用 0.1.23 Windows x64 母包 `25cda4dbafde4770b98611b1323689a1`。HybridCLR 的程序集及 AOT 边界检查通过，使用已分发母包内置公钥验证内容签名。协议 1，清单结构 3。
- 签名清单包括 98 个文件，共 2,233,469,466 字节，清单 SHA-256 为 `2f64cd4579bd75f86709e8269b533e63409b6643e8024df8212ef1345e83947e`。YooAsset 构建报告确认实际场景依赖包含战斗 HUD、两份描边材质、伊赛丽亚 S3 使用的技能图、剑阵和切入，以及在线结算配置引用的胜负声音。
- 独立包位于 `.artifacts/ui-r24/AstralOath-Windows-x64-0.1.23-R24-7728.zip`，共 1,170 个文件，2,098,950,178 字节。ZIP SHA-256 为 `4cbd0ab098faebf74978c8a48b8d705bd188fa5af0b8552fb33c9534c6b94c7e`。将压缩包实际解到 `.artifacts/ui-r24/qa/R24 中文解压 7728`，逐文件比较发布目录、解压流及落盘哈希，再用母包公钥对解压内容验签通过。

## 本机运行

本机游戏服继续监听 7728，规则版本 17。5295 内容源由 R23 切到 R24，切换前后比较了游戏服、MySQL 和管理进程的身份，既有服务持续运行。旧 R23 目录的本机启动脚本也已验证能识别新的签名源。测试未操作用户已打开的游戏窗口。

首个真实 Windows IL2CPP 进程报告 `ASTRAL_CONTENT_ACTIVE version=24 recovered=False` 并收到游戏服回显 12。另从包根目录的多开 EXE 启动两个无窗口进程，分别激活 R24 并各自收到回显 13、14。构建回执在 `.artifacts/r24-preban/build/receipt.json`，分发、激活和双开记录在 `.artifacts/ui-r24/qa/`。

从含中文及空格的解压路径运行 `Tools/Test-WindowsArenaBattle.ps1 -Preload`。图形客户端使用 D3D11，验证了选人预览、预载、八人入场、服务端计时、房主视角及首个有效命令，正常退出。日志为 `.artifacts/r24-native-preload-001eb4e452bb40e0ad8d9307c6c23f64.log`。

画面、声音与原片差异见[伊赛丽亚逐帧记录](IseriaS3R24.md)、[预禁白闪](PrebanFlashR24.md)、[战斗文字](BattleTextR24.md)和[胜负结算](ResultR24.md)。普通装备的后续工作见[装备系统实施方案](../Plans/EquipmentSystem.md)。
