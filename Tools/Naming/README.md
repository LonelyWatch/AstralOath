# 节点名称语义改写工具

`NodeRewrite` 只处理经过 Roslyn 类型确认的 Unity 节点名称边界。默认生成可审查的改写计划；不加 `--apply` 不修改源文件。它与同目录的资源盘点、路径迁移工具分工不同，不迁移预制、文件、文件夹或资源身份。

先在 D 盘主工作区初始化工具环境，再构建和验证：

```powershell
. Tools/ProjectEnvironment.ps1
.tools/dotnet/dotnet.exe build Tools/Naming/NodeRewrite.csproj --nologo -v quiet
.tools/dotnet/dotnet.exe .artifacts/naming-audit/NodeRewriteBin/NodeRewrite.dll --self-test
```

项目使用本地 SDK 的 Roslyn `bincore` 程序集，不拉取网络包。输出和中间产物均在 `.artifacts/naming-audit/`。`Fixtures` 中只有 `Verify.cs` 编入工具，`Nodes.cs` 与 `Stubs.cs` 是用于测试的输入文本。

生成计划：

```powershell
.tools/dotnet/dotnet.exe .artifacts/naming-audit/NodeRewriteBin/NodeRewrite.dll --workspace D:/UnityProjects/AstralOath --references .artifacts/UnityProject/Library/ScriptAssemblies --report .artifacts/naming-audit/NodeRewriteReview.json
```

人工阅读每个改写及全部警告后，协调者可在相同命令末尾添加 `--apply`。工具会根据当时文件**重新计算计划**，不会直接加载旧 JSON 套偏移。此流程的批准点是新计划与人工审查结果相符；它不是通用批准机制，也不会代替代码审查、Unity 编译或运行时验收。

## 改写范围

- `new UnityEngine.GameObject` 的首个字符串参数、GameObject/Component 的 `name` 简单赋值，使用 `NodeLabel.Format`。
- `Transform.Find` / `GameObject.Find` 的路径参数使用 `NodeLabel.Path`，不改 `Shader.Find`。
- 节点 `name ==/!= string` 的另一端和 NUnit `Assert.That(node.name, Is.EqualTo(expected))` 的 expected 使用 `Format`。两端都是节点名称时不改；`null` 和 `nameof` 不改。
- 节点名称的 `StartsWith` / `Contains` / `EndsWith` 参数是非规范字面量时，先以 `NodeLabel.Original` 读取旧语义名。变量前缀、`Substring`、普通读取和枚举解析留警告。
- 仅在 Tests 中，将 Sprite/Texture/TextAsset/AudioClip 的源身份读取转换为 `SourceAssetKey.Of`。资源名称写入不会被替换成读取 helper；生产资源身份由人工适配。
- helper 使用完整 `global::` 命名空间，不新增 `using`，不重复包装已适配表达式。

不改 BindingMap key、序列化属性名、普通 C# DTO 的 name 字段、协议 ID、Spine page、shader/property 名或 C# 类型名。未知类型、无法解析的接收者和不确定的路径调用留警告，不猜测。

## 安全边界

只枚举 `Assets/Game/**/*.cs`，排除 `ThirdParty`、`Generated`、`.artifacts`、`.tools`、`.git`、`obj`、`bin`、生成代码头和 `.g.cs` / `.generated.cs`。`NodeLabel.cs` / `SourceAssetKey.cs` / `AssetNamePaths.cs` 会参与类型解析，但不作为改写目标，避免递归包装。

计划包含文件前后 SHA-256、UTF-16 改写偏移、行列、原文、目标文本和规则。应用前先校验全部文件哈希，每次写入前再校验；拒绝越出工作区、符号链接文件和指向外部的目录联接。单文件通过临时文件替换，保留 UTF-8 BOM 及原换行。它没有跨文件事务：若中途失败，报告的 `AppliedFiles` 记录已经写入的文件，协调者必须检查。

读取本地 `ScriptAssemblies`、运行时框架引用与 Unity 自动生成 csproj 的 `HintPath`，但不修改 csproj。缺少 Unity 核心节点类型时直接失败。解析包含 Editor、Tests、Development 的声明，条件符号固定为 `UNITY_EDITOR`、`UNITY_2022_3_OR_NEWER`、`UNITY_2021_3_OR_NEWER`、`UNITY_INCLUDE_TESTS`、`DEVELOPMENT_BUILD`；其他平台条件下的非活动代码不属于本次分析覆盖。

Roslyn 单次分析不等同于 Unity 的全部程序集/平台构建。工具不追踪局部字符串、字典键和任意跨方法数据流；条件访问 `?.name` 也保守报告，其中可能是无需修改的 DTO 文案。`NodeLabel.Original` 仅能反查已登记完整名，不能逆解任意动态 fallback。运行时协议 ID 应显式存储或完整登记映射。

## 验证与人工审查

`--self-test` 检查节点/资源/普通 DTO 同名、两侧比较、BindingMap key 与 Shader 保持、改写结果可编译、幂等、BOM/CRLF、哈希并发保护和工作区边界。它只对 `.artifacts/naming-audit/Fixture*` 的隔离输入执行应用，不对产品工程应用。

本轮逐项人工审查见 `.artifacts/naming-audit/ManualNameReview.json` 与 `.md`。报告区分生产依赖、仅诊断读取、资源标签生成器和未审 Tests，不可把警告总数当作真实产品缺陷数。集中应用后仍需真实页面、筛选器、贴纸收发、页头、邮件与音库加载验证。

本目录的 `README.md` 使用项目约定文件名，作为命名规则的文档入口豁免。

实际签名链复验：PowerShell调用方可启用Set-StrictMode Latest，SourceNames、PreservedPaths、NodePreserved均为可选数组；读取须经PSObject.Properties，不要求给现行NameMap补空字段。StrictModeTests.py在真实helper上覆盖缺省字段、主表缓存输出、非规范输出拒绝、精确例外、Entry/junction与D7只读。首轮8项3过5失败，修后8/8；真正PackageUnity/Release和新包验签另行执行，不能由这些路径用例外推。

## 路径检查

`node Tools/CheckPaths.mjs` 只读检查 tracked 自有路径名、Config 路径字段及已审来源清单；它区分物理路径、来源 ID、稳定资源地址和中文界面文案，不重写数据。`--files-from <JsonList> --root <ProjectRoot>` 可检查明确快照，`--json` 输出诊断。`Tools/Validate.mjs --staged` 通过 API 读取真实索引内容；完整 Foundation 同时运行 `Tests/Tools/PathRulesTests.mjs`。

外部只读源使用 `Config/SourceOrigins.json` 的 ASCII 来源标识和可逆编码，实际根通过参数或 `ASTRAL_SOURCE_ROOT` 提供。固定个人目录不得写入配置；系统安装默认及既定的短缓存策略需显式覆盖。路径检查的结构化字段合同不等于全 C# 字符串分析，来源内部身份和合成反例按语义审查。
