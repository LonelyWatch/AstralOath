# Windows 0.3.0／资源72交付

日期：2026-12-12。用户授权打包并在完成后关机。本次为Windows x64／IL2CPP最小强更母包，覆盖此前R70缺少的登录、PC窗口和新增骨骼AOT接口；没有额外生成Hot73，没有部署生产或构建Android。

## 入口与版本

本机双击`.artifacts/PackageDec12/Launcher/StartR72.cmd`，自动启动新配套服务和正常账号界面。Unity本机默认服务入口也已切到资源72。旧两份本机配置先备份，未修改系统防火墙或Windows安全设置。

可分发客户端ZIP为`.artifacts/windows-r72/AstralOathR72.zip`，71,098,584字节，SHA256为`b1a8635d90d2520d255a958ee919a4e0317eb63aaaef15e86ff04820215edebb`。ZIP内`StartClient.cmd`只启动客户端，需要已配置的配套服务；其他电脑不能直接连接本机127.0.0.1。ZIP不含服务端、数据库、签名私钥或账号密码，现有Notice／LICENSE原字节附带。

客户端构建源为`46829e7d26774c9817301023ff7854823236c7b2`，应用0.3.0／资源72；母包为`c18025ecb0d3497dabee97db3d285dc2`，回放归档为`bf0b30c63d5e4ecab2f90d8bf83e8db3`。签名资源位于`.artifacts/releases/player-v72-bf0b30c63d5e4ecab2f90d8bf83e8db3`，2,259文件、7,771,055,080字节。母包只含启动必需内容，业务资源从已验签feed下载。

## 来源与实际构建

排除主工作区16份既有字体／导入改动；43,979项Unity来源与557项工具冻结到自有`UnityPackB06`。最终Windows构建退出0，真实Player内嵌母包／端点／公钥、80份stripped程序集、10份补meta及12份hot与归档逐SHA对应。

128项原生导入／设置派生变化及3项父目录meta已按准确before／after SHA、作者及字段审查，最终未知0；保留无许可拒绝记录，再做完整通过审计。其间包含纹理压缩、Vorbis、TMP派生比例及URP设置，不能据此声称像素或声音等价。原源、GUID及Main工作区未被派生输出整写。

首次真实构建因`FormationCtrl`重复收集失败。最初删除显式条目又丢失`common/formation-controls`稳定地址，第二轮被前置校验拒绝。最终保留唯一显式Main owner、原地址和规范bundle，自动组只补同包精灵；迁移后的空旧图集保留资产／GUID但不发空包。新增完整地址、同步幂等及实际构建图回归先失败，最终连同已有检查4/4通过。两轮失败目录、日志与XML均保留。

准确产品修改位置为`DungeonCollect.Synchronize`、`UiAtlasPackRule.CreateGroup`、收集器`CommonFormation`单条图集配置和`UiAtlasBundleTests.FormationControlsKeepTheirRegisteredAddressAndSingleAtlasBundle`，应用版本位于`ProjectSettings/ProjectSettings.asset`。模块README和HotUpdate文档同步。

## 验证结果与限制

- 正式Full72构建、独立PackageUnity签名、Release完整载荷验签：实际通过。
- 导出32个客户端文件；ZIP36成员CRC、逐SHA和重新解压逐SHA：实际通过，排除调试符号和构建／签名输入。
- 普通Explorer上下文的自动Native冷安装57.75秒、重开8.55秒：两次退出0，active72／healthy72／pending0，未删缓存；无Exception／Error／Failed匹配。隐藏烟测有窗口比例控制警告，不当作普通可见窗口比例验收。
- 真实账号API12项：通过健康、登录、默认区服、旧App拒绝、鉴权、库存、7类49关、编队和两波原怪物身份；不启动战斗或发GM奖励。跳过Development首读可能发材料的growth接口，正常查询可能执行既有惰性初始化。
- 本机新API／feed配对、关闭后经`EnsureServices.ps1`无参数默认入口恢复、Editor进程身份刷新：实际通过；本轮未实际演练MySQL跨开机恢复。
- 普通无烟测参数的可见客户端被Windows防火墙权限提示阻挡，未操作该提示或安全设置，只终止准确匹配的自有Player并保留环境阻塞／非零退出记录。因此正常登录页截图、认证UI、下载同意／退出重启弹板、连续副本游玩、人工音效试听和Android设备均未验，不用自动烟测或HTTP替代。

副本源码的完整原片／图片对照另见[重做记录](DungeonRedo.md)及[图录](DungeonRedo.html)，它们不是本次Native通关截图，也未声称原版逐像素一致。

## 玩家数据与本机服务

服务端发布源为`3a2a845a23c03ce4c74e22ff064b54fef6d4489a`，规则29、160角色、56份迁移。后续客户端修复仅涉及Editor／收集配置／测试／文档，1,134项发布来源与最终客户端提交下的源字节一致，独立证明保留两个真实提交，不伪造同提交发布。

原33591账号库保留50份迁移与81表；一致性快照和DPAPI备份后，33594独立克隆恢复等价并应用六份迁移，得到56份迁移／88表。原库旧行、迁移历史、账号及受保护SMTP配置保留；克隆二次迁移整体摘要不变。后续新游戏数据归33594，不能把其Data目录当构建缓存删除。本机API7728、签名feed5399只绑定loopback，数据库／SMTP凭据仅从既有CurrentUser保护配置进入子进程内存。

服务恢复第一次控制脚本在成功Stop后误读父进程旧LASTEXITCODE而提前停止，记录保留；随后用独立pwsh边界实际恢复通过，没有将其当产品服务失败或跳过验证。

## 证据与关机

本次完整收据统一在`.artifacts/PackageDec12`：BuildReceipt、AuditPreparation、RootApproval、Sign／Verify日志、SignedReceipt、Server／Services、Api／Rune70e8dacf9b64cdc、Native／Run6f5d4bee89d840aa、Native／Run9a3b9e4f5b8d4578／EnvironmentBlock，以及Launcher／Activation和Recovery。导出／ZIP独立记录在`.artifacts/windows-r72/Delivery.json`，不事后覆盖其历史“尚未Native验收”阶段状态；最后状态由本次Completion收据汇总。

关机前已关闭自有客户端和API／feed；活库33594通过SQL `SHUTDOWN`退出，监控／监听进程消失，新增日志确认`Shutdown complete`，Data保留。随后33591停库被拒绝：既有root账号没有全局或显式SHUTDOWN权限，而且`--console`当前日志实际为stderr，旧MySql.log不能作为本次退出证据。没有扩大数据库权限、改密码或强杀；原33591只读备份源及其DPAPI备份保留，由最终普通Windows关机处理，不能称两个数据库均已SQL正常退出。

用户要求完成后关机，最终使用无`/f`的普通Windows关机；命令请求与返回码另记Completion／Shutdown收据，不能把命令接受当作已观察到断电。
