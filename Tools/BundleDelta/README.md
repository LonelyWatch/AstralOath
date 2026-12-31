# BundleDelta

为两个已构建的 UnityFS 文件生成二进制补丁，不解析引擎对象，也不改变资源地址、文件名或签名。依赖 .NET 10，不依赖 Unity。

## 命令

从仓库根目录运行。示例中的输入、输出位置由调用方指定。

```powershell
dotnet build Tools/BundleDelta/BundleDelta.csproj -c Release
dotnet Tools/BundleDelta/bin/Release/net10.0/BundleDelta.dll Pairs.json Output
```

输入为 JSON 数组，每项仅包含字符串 `source` 和 `target`，分别为旧包、新包的绝对路径，文件名均为 32 位小写十六进制加 `.bundle`。同一目标可传多个候选旧包。旧包上限 320 MiB，新包和补丁上限各 128 MiB，文件均不能为空。配对清单上限 32 MiB。超出范围的包由调用方跳过并保留完整下载。输出目录应不存在或为空。

每个目标只输出节省超过 5% 且不少于 1,024 字节的最小候选，名称为 `Delta_<旧包名主干>_<新包名主干>.bytes`。没有高收益候选时不生成文件。成功时标准输出为单行 JSON，包含候选数、目标数、保留和复核数、字节数以及耗时。失败时返回非零退出码，调用方必须放弃整个批次。

## 还原与验证

- ABD1 文件头依次为 ASCII 魔数、原长度、目标长度、命令数。所有整数按小端有符号 32 位写入。每条命令以长度开头，正数后跟源偏移，负数后跟相应长度的字面量。长度不得为零，最多 131,072 条，末尾不允许附加字节。
- 生成器逐对读取，以固定间隔建立旧包索引并在新包上双向延伸匹配。命中较多时按长度保留大段，匹配索引最多占 32 MiB，同一旧源拆分时连续复用旧包缓冲和索引。共享解码器使用 64 KiB 缓冲，按命令定位旧文件，无需整包读入内存。每个保留文件均使用共享的 `BundleDelta.Apply` 流式还原并逐字节比对目标。
- 调用方先验证签名和文件摘要，再将补丁还原至独立临时流，按清单校验新文件长度和摘要后方可激活。失败时丢弃不完整的临时文件并改用完整目标。对同名同内容文件优先走原有缓存复用。
- 回归测试为 `dotnet test Server/Tests/AstralOath.Server.Tests.csproj --filter FullyQualifiedName~BundleDeltaTests` 与 `python Tools/BundleDelta/TestDelta.py <dotnet可执行路径> <生成器DLL路径>`。
