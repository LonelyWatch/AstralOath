# R60 本地新母包

R60使用app 0.1.29新母包、独立baseline缓存和content 60签名内容。PackTrialR60只接受明确的同批player-v60目录、签名release和干净后端publish；StartTrialR60区分文件校验、在线校验、服务启动和正常客户端启动。SwitchTrialR60只替换当前R52外部转发入口，保留历史母包与玩家主库。本轮不新增SQL迁移，副库演练和逐表摘要必须实际通过后才能称切换完成。

R60Failures使用主工作区.artifacts中的替身核验启动异常回收、PID重用、目标损坏/缺失、冷重启回退、恢复错误聚合、祖先junction边界及冷启动源码锁定。夹具不启动或终止真实服务，不访问网络或数据库，不能替代真实DB、CIM、DPAPI、下载及登录验收。命令为 `.tools/powershell/pwsh.exe -NoProfile -File Tools/LocalPlay/R60Failures.ps1 -Receipt .artifacts/hero-ui-followup/R60PromotedTests.json`。

精确包身份与真实执行结果见 [R60交付记录](../../Docs/Delivery/R60UiFollowup.md)。切换前停止Editor Play并正常关闭游戏，读取当前外部入口SHA；Preflight、Activate/Verify与Archive分别执行。37份原迁移或主库结构不一致时拒绝，不自动套用未知迁移。

私有ACL目录的v2 CutoverState及ServiceState保存双入口备份和进程身份。PID、start ticks、exe、命令行须同时匹配；归属不明时拒绝操作。坏目标文件回退可使用私有证据；失败保留原异常和恢复异常，不宣称恢复成功。新进程仍须通过完整文件、内置公钥签名及真实服务核验，两个baseline缓存不互相覆盖。
