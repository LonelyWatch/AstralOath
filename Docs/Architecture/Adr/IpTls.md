# ADR · 公网 IP 短证书与不中断连接的更新

2026-12-25 已采纳。首发 Windows 和 Android 通过同一公网 IPv4 连接游戏与资源下载。游戏 API、已建立的战斗连接和下载共用 Kestrel，不能用重启宿主或重绑端口的方式定期换证。

[签发任务](../../../Server/Host/Foundation/IpRenewal.cs)只在显式设置私有目录并接受条款后运行。固定版本的 lego 子进程使用 Let's Encrypt shortlived 和 HTTP-01，临时验证端口独立于游戏监听器。账户与私钥保留在目标机。任务在后台运行，成功后通过[证书校验和原子发布](../../../Server/Host/Foundation/CertificateFile.cs)更新文件，任何正常运行期间的签发失败只影响下一次重试。

[握手上下文](../../../Server/Host/Foundation/LiveCertificate.cs)按文件内容变更。读盘和构建证书链在握手锁外执行。用 [Kestrel 的 OnAuthenticate](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.server.kestrel.https.httpsconnectionadapteroptions.onauthenticate?view=aspnetcore-10.0) 为每个新连接选择已验证的完整证书链。旧连接持有原版本到连接完成，期间不会触碰游戏状态。服务端离线验证不下载缺失的中间证书，也不做在线吊销查询。双端仍执行各自平台的正常 TLS 校验。

这项选择要求公网 TCP 80 可达，服务身份能写入受限目录。停机期间没有后台检查，证书过期后新握手可能失败。部署、故障处理和外部换证模式见[操作说明](../../Delivery/IpTls.md)。
