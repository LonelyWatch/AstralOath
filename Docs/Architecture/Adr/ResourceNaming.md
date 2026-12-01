# ADR 018：资源名字与原身份分离

状态：实施中；2026-12-02，按用户确认的文件、资源、场景及预制节点命名范围执行。

项目自有显示名称采用 PascalCase、无空格、至多20字符。C# 类型、协议及配置字段不改；同名 C# 文件和业务预制、引擎/工具强制入口、第三方及原版内部身份逐项保留。更名移动原 .meta，不能重建 GUID。

## 决定

`Config/NameMap.json` 是持久的原项目路径、最终物理路径和原资源身份登记。`Common/Resources/SourceKeys.json` 供运行时把 Unity 资源名称还原为原图、音库、粒子和稳定地址使用的 source key；`LabelFor` 仅供 Resources 加载取得物理 basename。不得将规范显示名送作服务端贴纸 ID 或改写 Spine page/bone、Shader 声明。

`Core/Resources/NodeLabels.json` 保存全局一致的原节点名称、规范名及精确保留名单。`NodeLabel.Format/Path` 位于新建/更名与 Find 边界，`Original` 只处理有静态映射的语义读值；动态 GUID 行以两端 Format 后比较，不能反解哈希。BindingMap key 保持稳定。页头使用 `Header` 加完整页类型后缀，九种页类型都有声明。

Editor 的 `AssetNamePaths` 及六个薄边界映射自有项目路径；原 Art/source 字符串保留，在实际读写、导入、保存、场景或收集入口转换。文件模式先按原文件名匹配，再返回实际路径；稳定 YooAsset 地址从原路径生成。外部 `D:/sevenepic`、第三方与缓存不参与映射。Python/PowerShell/Node 工具采用同一登记，不能因更改输出路径而误改原版来源。

## 后果与验收

不能仅用文件系统 rename 或正则替换所有字符串。必须覆盖保存节点、嵌套覆盖、生成器、运行时创建、查找、名字比较、资源身份、物理 IO、收集及工具调用。迁移之后重扫不能用空差异覆盖原身份表；新资源和新名称须合并登记，避免重建恢复旧名字或失去反查。

本轮先取得独立失败回执，再验证映射、API 边界、GUID/引用及真实加载。4808节点已在58文件应用；资源文件和目录的物理迁移、重新生成、包及 Player 验收仍在进行。准确进度、失败与证据见 [实施记录](../../Plans/UiNameRepair.md)，不能据此 ADR 声称已全部完成。
