# 注册邮件 SMTP 接入

## 当前开发阶段的选择

本项目还在开发测试，推荐先用单独的 QQ 邮箱发送注册验证码，配置 `smtp.qq.com:587`、STARTTLS，用户名和发件地址均为完整邮箱，密码使用客户端授权码。这个建议针对当前小规模测试，不承诺个人邮箱的商业发送额度或投递 SLA。[阿里云官方集成说明中的 QQ 邮箱配置](https://help.aliyun.com/zh/cow/user-guide/configure-email-server-for-commonly-used-mailbox)

现有 `RegistrationMail` 使用 .NET `SmtpClient.EnableSsl`，对应的是 STARTTLS，而非连接即加密的 465 模式，因此本实现选 587。[Microsoft 对 STARTTLS 的说明](https://learn.microsoft.com/en-us/dotnet/api/system.net.mail.smtpclient.enablessl?view=net-10.0)

本次亦核对腾讯云 SES 官方指南：2026 年 3 月 2 日起新开通的个人认证用户不再支持 SMTP 发信；企业认证或 API 是另一个接入任务，不能以旧教程指导新个人账号直接使用其 SMTP。[腾讯云现行限制](https://cloud.tencent.com/document/product/1288/65749)

## 用户开通步骤

1. 登录 QQ 邮箱网页，进入设置，找到 POP3/IMAP/SMTP 或客户端服务设置；不同网页版本入口文字可能略有不同。
2. 按页面提示开通 SMTP，并完成邮箱平台要求的身份验证。
3. 生成客户端授权码。它用于服务器发信，不是 QQ 登录密码，不要发到聊天、截图或提交到 Git。
4. 在本机项目 PowerShell 7 运行以下命令，填写发件邮箱，并在隐藏输入提示中填写授权码：

   ```powershell
   & 'D:/UnityProjects/AstralOath/.tools/powershell/pwsh.exe' -NoProfile -File 'D:/UnityProjects/AstralOath/.artifacts/AccountLoginFix/ConfigureSmtp.ps1'
   ```

5. 保存后，显式重启本任务自己的开发 Host 使配置生效：

   ```powershell
   & 'D:/UnityProjects/AstralOath/.tools/powershell/pwsh.exe' -NoProfile -File 'D:/UnityProjects/AstralOath/.artifacts/AccountLoginFix/StartLocal.ps1' -RestartHost
   ```

该入口只重启通过 PID、进程启动时间和可执行文件核对的本机 7728 Host；不清库、不删除测试账号，也不重启 MySQL。授权码通过 Windows DPAPI 的 `PSCredential` XML 保存在本机私有目录，不进入客户端资源；普通启动发现新配置但旧 Host 尚在运行时只提示待重启。脚本属于当前工作区的本机辅助资料，不是正式生产部署入口。

## 服务端配置入口

正式托管时由宿主的私密配置提供以下键，不把授权码写入源码、共享 JSON 或客户端：

- `Entry__Smtp__Host=smtp.qq.com`
- `Entry__Smtp__Port=587`
- `Entry__Smtp__From=完整发件邮箱`
- `Entry__Smtp__Username=同一完整邮箱`
- `Entry__Smtp__UseStartTls=true`
- `Entry__Smtp__Password=邮箱客户端授权码`

代码入口为 `Server/Host/Entry/RegistrationMail.cs`。保持证书验证；发送成功后服务端才启用验证码，发送失败返回受控错误。验证码有效期、频率限制和一次性消费沿用 `EntryStore`，不添加通用验证码或免校验后门。

## 本轮已验证与尚未验证

本机 SMTP 捕获、真实注册、错误验证码、重放、重复账号、密码错误和选服已实测。2026 年 12 月 8 日收到用户提供的邮箱配置后，已保存为 Windows DPAPI 凭据，并仅重启本任务自己的 7728 Host 应用 `smtp.qq.com:587` STARTTLS。通过正式注册发码接口向用户指定邮箱实际发送一次，返回 204，数据库中的挑战在发送后变为可用，证明 SMTP 接受了邮件。[脱敏收据](../../.artifacts/AccountLoginFix/RealSmtpReceipt.json)

用户随后确认收件箱已收到该测试邮件，[确认记录](../../.artifacts/AccountLoginFix/SmtpInboxConfirmation.json)。尚未用外网收到的验证码完成新账号注册，因此只确认实际发信与收件，不将此前的本机捕获注册外推为外网注册全流程已验。授权码、验证码、口令和令牌不进入 Git 或公开日志。
