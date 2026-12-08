# ADR：Windows 资源摘要使用系统 SHA-256

同一 R67 已安装清单含 1043 文件、7,330,569,576 字节。生产 `ContentUpdater.GetRelease(67)` 在 Unity 2022.3 Mono 的托管 SHA256 路径约 42.88 秒；.NET 10 同机同数据约 4–7 秒。Windows 换用系统 BCrypt 流式 SHA-256 后，Mono 同一完整检查约 4.13 秒。这里只比较相同范围的摘要验收，不把它与完整启动时间混算。

Windows 的 `ContentHash` 每次独立创建、释放 provider 与 hash 句柄，按原 64 KiB 块观察取消，原生失败直接抛出。算法、清单与 RSA 签名格式不变；非 Windows 继续原 IncrementalHash 实现。不新增本机成功缓存，不按时间戳或大小跳过内容校验，不跳过路径、树、全部条目、摘要或受损修复。

系统 `bcrypt.dll` 无需随包分发。该代码属于稳定 Shared / AOT 输入，须新母包才能在 IL2CPP 应用，普通业务热更不能交付这一实现。平台原生运行验收与 Editor / SDK 验证分别列出。标准向量、短读、取消、重复句柄、同长度同 mtime 篡改及原更新器组合回归共同维护。

来源：[Microsoft BCryptCreateHash](https://learn.microsoft.com/en-us/windows/win32/api/bcrypt/nf-bcrypt-bcryptcreatehash)、[BCryptHashData](https://learn.microsoft.com/en-us/windows/win32/api/bcrypt/nf-bcrypt-bcrypthashdata)。原始测量及摘要源哈希在 `.artifacts/Dec9Replay/HashBench`，本轮总验收另见交付记录。
