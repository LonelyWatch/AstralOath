# 资源72本机启动入口修复

日期：2026-12-12。本次只修改本机启动脚本和对应模板，没有重新打包、改签名资源、迁移数据库或安排关机；原入口仍是`.artifacts/PackageDec12/Launcher/StartR72.cmd`。

## 原因与修改

真实旧入口在服务已健康时仍静默校验180MB客户端及7.77GB完整签名资源，首轮26.19秒无任何输出，普通调用22.61秒才返回。另一个问题是直接创建Unity进程时继承了启动终端的输出，诊断命令在脚本已返回后仍一直等待，直到客户端关闭。失败分支的无限pause还丢失原错误退出码。

`Launcher/LaunchClient.ps1`现在在校验前立即输出阶段；保留客户端、Host和工具等执行文件校验。客户端用独立日志启动，不继承终端输出。`StartR72.cmd`同步立即提示，保留失败退出码，错误展示等待有上限；`LaunchCandidate/ClientTemplate.ps1`和`FinalizeLauncher.ps1`同步修正。

`Server/StartServices.ps1`中的`Verify-ReleaseClosure`将普通启动明确记为`SignedMetadataOnDemand`：保留RSA、元数据摘要、所有条目结构／路径边界、ReplayIdentity自身signed-entry SHA及母包身份，资源由Feed按实际请求完整SHA核验。显式`-VerifyOnly`仍执行完整载荷SHA，返回`FullPayload`。Host、工具、凭据、数据库及进程身份守卫未省略，没有使用mtime／大小缓存来代替资源SHA。

`ServiceStarter.ps1`、启动CMD和激活描述符逐层更新准确脚本SHA；原签名清单、ZIP及业务程序集未改变。全部修改前字节及本轮记录位于`.artifacts/StartupFixDec12`。

## 实际验证

- 旧真实首行反馈测试2秒无输出而失败；修后260ms出现阶段信息，原完整VerifyOnly退出0。
- 同一真实旧签名函数在未请求载荷同长度篡改时失败；修后31/31边界检查通过，覆盖真实RSA、显式完整审计拒绝篡改、ReplayIdentity同字段空白改动、摘要、路径、大小写重复、母包和Windows junction。
- 真实普通服务恢复9.34秒通过；普通Explorer上下文调用实际修复入口7.97秒返回，唯一新Native进程留存，worker已退出。不是烟测或占位场景，也未代输账号。
- 修改后的显式完整载荷审计实际32.81秒通过，普通启动加速没有删除该入口。
- Feed真实HTTP回归3/3通过，覆盖缓存后同大小／mtime坏文件的GET／HEAD／Range拒绝、请求范围外篡改和签名字节变化。
- 用户按实体Esc停止桌面检查后不再操作UI，未取得修后登录页截图或完成认证／进游戏检查。工具直接上下文的早先诊断曾出现连接失败，不将其当作普通Explorer上下文的结论，也不冒称本轮完整账号UI通过。

源代码测试入口为`Tools/Tests/LocalStarterTests.ps1 -StarterPath <本轮实际starter> -ReportRoot <新的D盘产物目录>`，仅抽取真实函数与小型签名fixture，不启动服务或读取生产私钥。版本化本机starter的普通检查与显式完整检查须分别记录，不能把普通启动的元数据准入写成整树SHA通过。完整母包构建、签名及此前已验证范围见[资源72交付](Package72.md)。
