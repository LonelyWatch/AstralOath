# 协议生成

协议源文件是 `Tools/Protocol/Foundation.proto`。在 Windows x64 使用固定的 Grpc.Tools 2.76.0，执行 `pwsh -NoProfile -File Tools/Protocol/Generate.ps1`；可通过 `-Dotnet` 指定已安装的项目 SDK。

磁盘文件遵循 PascalCase 命名，协议的稳定逻辑文件名仍为 `foundation.proto`。生成器通过命名适配读取源文件，把原字节复制到 `.artifacts/protocol/Input/foundation.proto` 后交给 protoc。这个临时输入名属于协议身份，不是新增的项目源文件；目录和写入仍经过通用路径安全检查。不要直接修改生成的 `Shared/ComAstraloathShared/Runtime/Protocol/Foundation.cs`，也不要让物理重命名改变 `FileDescriptorProto.name`。

执行 `pwsh -NoProfile -File Tools/Protocol/ProtocolSmoke.ps1` 验证真实 protoc 的逻辑 descriptor 名称、完整 C# 输出字节、重复生成和源文件不变。回归使用当前协议源和同一固定编译器独立生成逻辑文件名基准，不连接数据库。Foundation 工作流另行检查协议生成结果与提交的快照无差异。
