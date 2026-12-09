# Editor 检查更新耗时修复

## 2026-12-09 现场与根因

用户确认问题发生在 Unity 点击 Play。当前本机配对为资源70，签名清单 SHA-256 为 `1ca6731e7d3116131d4eee4e5273cf1d639e03daa620aeceac06c96f9f2ee0a8`，共1043文件、7,462,521,434字节；母包为 `ed2b040191a8426f9b3bce1d7aa74716`，表现归档为 `7e6e5b2ed2df43c481bc9824ef719bb6`。

现场 Editor 缓存没有已安装的 `releases/70/manifest.json`，只有725个暂存文件、3,074,379,616字节。暂存目录创建于本机22:31:26，最后下载文件写于22:33:36。此时安装锁已空闲。本轮最初的只读 GetRelease 基准也因未安装70而失败，不能把它当作暖启动测量。

实际慢点有两处：

- `StartupContent.OpenAsync` 的 Editor 配对分支没有向 `OpenEditorReleaseAsync` 及 `InstallAsync` 传递已有下载确认和字节进度；首次下载完整资源时仍停留在检查页面。
- `ArchiveFeed.Store.index` 每请求一个文件，都会重新逐项检查1043个清单路径。真实小请求约95ms，其中单次索引约10,472次lstat；串行下载所有文件，仅此固定成本估算约100秒，另有真实传输和完整性检查。该100秒是数量乘单请求的估算，不是完整启动实测。

版本接口实测约1ms，原清单／签名响应各约107ms。Editor 不走 Player 的启动租约或 AOT 元数据加载分支。Yoo 的默认 unpack 检查未发现大量本地 bundle，不能将本次延迟归咎于重复 CRC 整套内容。

## 修改与边界

`StartupContent.cs` 仅补 Editor 确认／进度的参数转发、主线程确认和拒绝后直接返回；复用原确认弹板及下载界面，没有新建页面。`EditorContentTests.cs` 增加拒绝、真实进度与取消、等待确认时取消三项测试，原meta保持。

`ArchiveFeed.py` 只缓存最近一个实际签名字节对应的结构索引，每请求重新读取实际manifest／sig并RSA验签；根身份或实际字节变更时重做完整预检。请求目标仍逐次查父链与文件身份、完整SHA并从同一已验证句柄发送。清单与源数据未改，不以文件mtime／大小跳过校验。未请求文件后来缺失时允许读取metadata，但请求它仍拒绝，此为明确的预检边界调整。

本轮已用生产 ContentUpdater 从原5399源续完剩余4,388,141,818字节，并验证母包与表现身份后提交 Editor 缓存；耗时90.31秒，此次使用优化前的现用服务，不能作为新服务冷启动速度。没有清空缓存、重新下载完整7.46GB或修改签名发行。

已按原进程PID、启动时间、可执行文件和listener核对，只重启本机5399资源服务，51252变为68600；API7728和数据库33591进程不变。原激活脚本仅将feed helper固定SHA改为已测候选，并同步该启动脚本自身固定SHA；原数据库配置、DPAPI凭据、迁移和发布身份未改，正式恢复入口验证通过。没有新增长期端口。

## 实际验证

- 冷下载回调回归：旧生产源码实际3失败、2安全旧例通过；修后5通过、0失败，既有完整发行挂载条件例1项跳过。独立csc成功编译生产源码，所测DLL与绿色候选SHA一致。
- 资源服务35/35通过，包括同大小同mtime的元数据／载荷变更、目录换代、时变链接、索引只读和256MiB流式发送；旧版性能计数断言实际失败，修后通过。
- 独立复审未发现确定信任绕过；复审另跑34项小测试，未重复256MiB项和压力测试。
- 相同R70、临时随机端口的5次metadata GET平均94.57ms降为2.09ms；返回状态、384字节长度与SHA完全相同，首次约84ms整树预检保持。现用5399重启后的实测另存 `LiveFeedAfter.json`。
- 当前资源70完整校验：.NET两次4.377／4.223秒；Unity Mono原样Explicit测试1/1通过、0跳过，实际4.487秒，1043文件及7,462,521,434字节均验证。此值仅代表完整已安装文件校验，不是整个登录／检查页面总耗时。

完整真实Yoo挂载专项未执行：自动审批拒绝额外启动私有Unity检查，返回 `blocked by policy`；最初额外5409隔离feed启动也被拒绝，没有拆命令或绕过。实际缓存续传和服务切换使用原有5399及原恢复入口完成。上述拒绝与环境设置失败不计为测试通过。

本轮没有打包或切换游戏资源版本。没有人工登录后逐屏截图、音效或游戏演出验收；此次为更新控制流和I/O性能修复，无新增视觉样式，回调测试不冒充整套界面视听验收。

## 可打开证据

主工作区 `.artifacts/UpdateLatency/` 保存 `FeedProbe.json`、`FeedCompare.json`、`FeedFixCompletion.json`、`Editor/Completion.json`、`Editor/Red3/Results.xml`、`Editor/Green4/Results.xml`、`RealCache.json`、`RealCacheExit.json`、`MonoWarm/Receipt.json`、`MonoWarm/Results.xml`、`MonoWarm/Verification.json`、`LocalHelperApproval.json`、`FeedRestart.json` 与 `LiveFeedAfter.json`。源码及验证均基于本轮工作区，实际提交身份在最终 `Completion.json` 记录；不将日志、缓存或本机配置加入Git。
