# 副本备战资源地址修复

日期：2026-12-12。用户在 Windows 资源72进入副本准备队伍时出现 `YooAsset monster/art: The location is invalid`，旧菜单先关闭而新页加载失败，最终仅剩底色和GM入口。

## 原因和源码修复

实际R72 Foundation清单有2131个地址、2085个bundle，但没有 `monster/art`。原怪物索引资产及GUID存在；作者没有登记collector，构建必需地址表也漏掉它。原AssetDatabase界面夹具不能证明发行资源可加载。

`DungeonCollect.Synchronize`在HomeArena按路径/GUID确保唯一索引owner，重复或错误归属拒绝，复用既有非PNG显式UserData地址规则及PackSeparately；没有重建怪物或修改GUID。`ArenaUiBuilder.Assets`补必需地址，现有正式构建Validate因此能拦缺包。`DungeonUiAuthor.Generate`保存资产后同步收集配置。正式Unity生成的collector仅增加8行，其他配置字节保留。

## 已执行与待验证

- 原代码真实EditMode回归失败：唯一collector预期1、实际0。此前一次测试编译错误另存，不计作业务失败。
- 修后真实YooAsset Collect/BuildMap检查5/5通过，覆盖地址唯一、同步幂等、索引12个怪物依赖，以及既有公共编队图集与普通预制依赖。
- 证据：`.artifacts/DungeonReadyFixDec12/Red2`、`Green`、`Review/MonsterAudit.json`、`CollectorAdopt.json`。
- 当前正在准备与资源72母包兼容的签名资源更新，尚未称已分发或Native入口通过。
- 独立风险保留：全局WindowCoordinator沿既有先释放旧页的契约，任意新页资源失败仍可能留下空页。当前不把此单一漏包扩大为全局导航重构；详见 `FailureReview/FailurePath.md`。

本次是资源寻址故障，不改布局、字体或演出；原版像素／音效比对不适用。Native验收必须使用实际签名资源，Editor通过不替代实际客户端复验。
