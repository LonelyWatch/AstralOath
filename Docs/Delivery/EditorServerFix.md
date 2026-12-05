# Unity编辑器服务器连接修复

2026-12-06，源码基线f1ccc2ee；本轮只改Editor地址选择和回归，未重新打包、部署或改原数据库。用户要求取消跨会话协作后，本轮未与另一聊天通信。

## 原因与改动

`Assets/Game/Editor/EditorPlayStartup.cs`的LocalEndpoint原固定7852，PrepareForPlay还会覆盖用户显式地址。当前7852拒连；7853的live、ready、版本接口实际200，最低应用版本0.2.0与当前工程相符。GameHome保存的7728仅是环境地址缺省时的旧场景字段，普通Play由适配器覆盖，本轮不改场景或Player。

默认改为7853，显式ASTRAL_FOUNDATION_URL优先；SessionState记录AssignedEndpoint，只在仍拥有该值时恢复。脚本热重载前已在途的旧Play会话使用原7852赋值归还，不借此自动探测/降级服务器。未改batch模式和原登录流程。

## 实际验证

- 同一Unity镜像先跑新增12项：6失败/6通过，RED XML SHA4de36627f021a59e309a940c3ef3aa863e47851890877509a7e2d604b74f549c。
- 修后12/12、0跳过，GREEN XML SHA5cb9bb89d7df46c80b12f0937fed643e3aa3d064d14027d09b8400bf1803a4d0。实网例调用生产EntryWebClient.ReadGuestPolicyAsync并断言非空，再由生产ProtobufEchoService验证协议、nonce、消息和sequence；没有Mock服务器。
- 自定义HTTP/HTTPS例验证配置保留；没有访问这些自定义域名。其余例覆盖空白默认、旧在途会话、重复准备/恢复、后续owner保护和batch隔离。
- 当前用户主工程由Windows窗口实际点Play，BattleScene自动进入GameHome；点击登录、轻触画面后成功进入签到/主页，再打开竞技场，显示关卡、金币与旗帜数据；底部实际出现ASTRAL_CODE_BOOT_OK release=builtin recovered=False。最后停止Play，回到原BattleScene及原布局。没有启动战斗、发聊天或重启现有服务。

## 证据与边界

[RED回执](../../.artifacts/EditorServerFix/Red/Receipt.json)、[GREEN回执](../../.artifacts/EditorServerFix/Green/Receipt.json)、[只读追踪](../../.artifacts/EditorServerFix/ClientTrace.json)、[代码复审](../../.artifacts/EditorServerFix/Review.json)、[最终收据](../../.artifacts/EditorServerFix/Completion.json)。普通主工程画面已在本会话直接查看，未将窗口捕获另存为截图文件。此任务没有新增/改变视觉设计，连接用真实HTTP/协议返回及流程记录验收。

主工程验证为Editor开发访客/内置资源路径，不是邮箱密码注册登录、签名CDN冷下载、Native或音效验收。旧R62发布身份不变。更广的全项目未提交改动未纳入本次提交。
