# Bootstrap

稳定 AOT 层负责已验签内容、资源服务及业务入口的所有权。回放身份从签名清单内 `ReplayIdentity.json` 读取；当前资源可以借用，历史资源经同母包、平台、契约和全部哈希检查后加载独立 `ReplayArchive` Yoo 包。

下载固定使用启动时可信内容源的同源 `/archives/<32hex>/`，不跟随重定向，不切换主版本，也不执行旧 DLL。缓存与更新锁独立。归档包需要独立 CAB 身份，简单重命名 manifest 不提供隔离。归档提供器附加失败时释放已经打开的内容，避免启动失败遗留资源。

正常退出经 `IAppShutdown` 先卸载战斗场景、解除页面绑定，再释放启动层资源；失败卸载保留资源允许重试。Editor 强停有同步停显和 `RuntimeStopped` 回收路径，不等待已经停止的 Unity 帧。

最终原生包仍待验收，不能用隔离回归替代分发证明。文件位置、真实失败及修后记录见[本轮验收](../../../Docs/Delivery/EntryUiReview.md)；构建边界见[热更规范](../../../Docs/Development/HotUpdate.md)。

## 国际服缺失英雄首批十人接入

YooAssetService按当前provider持有资源收尾、取消中的迟到加载和失败场景回滚，加载入口等待同一收尾任务。战斗按Core可选接口使用清理能力。属于AOT，须随新母包分发。见[接入记录](../../../Docs/Delivery/HeroReleaseBatch1.md)。
