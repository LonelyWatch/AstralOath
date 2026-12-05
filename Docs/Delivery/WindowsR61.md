# Windows 内容61打包记录

本轮由用户“打个包”触发，角色扩展保持B06后暂停。源基线dff5b329144f383d983633eea3fa364bcf1c579b（130人/规则25）及本轮回放目录边界修复；新最小母包app0.2.0、内容61，构建目录、baseline/buildId和签名结果待实际产物回填。旧R59/0.1.28的AOT合同不足，本次不能只打兼容热更。

## 构建来源

全新隔离工程.artifacts/UnityPackB06从提交对象和本地LFS取34689文件/3651958371字节，逐原始blob与payload哈希核验；不镜像Main的未提交改动。首次导入637个meta与1个设置asset有派生变化，C#未漂移、GUID均保持；以实际UnitySourceRoot作签名来源。只复用已停止的自有Native导入缓存，不复制ScriptAssemblies/Bee，HybridCLR使用原锁9.0.3/runtime9.0.1离线源，项目本地安装。

## 必要启动修复

当前用户的OS LocalLow公司/产品父目录存在两层合法junction，Content store自身是普通目录。dff原ReplayArchiveCheck从metadata扫至盘符根，误把根外系统映射当非法业务链接。自有3文件签名夹具在物理路径hint/verified/copy和junction下GetRelease验签均成功；经合法父junction的hint/verified/copy真实3RED。持久新测试在夹具路径格式纠正后为16项5失败/11通过，修后新旧45/45零跳过，Content console exit0。首轮PowerShell反射参数与mklink夹具错误单独保留，不计产品RED。

仅六产品文件：ContentUpdater、ReplayArchiveCheck、ReplayArchiveFetch、ReplayArchiveCopy、StartupContent、ReplayArchives；携带原始存储根，复用既有ContentPathGuard。排除不必要ContentStorage改写；签名、哈希、最外store检查、内部链接拒绝、边界逃逸拒绝、目录重试与取消保持。六份Main现文与受验候选规范换行后相同，工作区原字节保留，索引只纳本轮纯差量；新增Server/Tests/ReplayBoundsTests.cs。独立审查未见确认P1/P2。

## 已执行与待执行

独立Unity编译及HybridCLR Check实际exit0，目标StandaloneWindows64；完整无DB2502项为2372通过、130数据库条件跳过、0失败。角色数据沿B06已通过的2486项真实MySQL结果，本轮不改战斗、配表或数据库逻辑，不把跳过算通过。

正式Windows最小构建、Foundation/ReplayArchive双包签名、逐载荷核验、Player首次下载/退出/重开与可打开包仍待执行。拟用独立5393签名源、7853 API，不通过固定schema37→38的旧R60切服链改主库。若独立QA需数据，将仅备份原库并恢复到新clone，实际执行另记；旧入口和原库尚未变更。

构建采用当前保存的Scene/Prefab，不运行全量布局生成器。普通形态原录像、人工日语试听及之前Source播放提示的边界保持，不因打包宣称补齐。所有原始源、脚本、失败和成功证据在.artifacts/PackageB06，私钥与数据库凭据不进入客户端或Git。
