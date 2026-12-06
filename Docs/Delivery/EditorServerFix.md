# Unity编辑器服务器连接修复

2026-12-06，源码基线f1ccc2ee；本轮只改Editor地址选择和回归，未重新打包、部署或改原数据库。用户要求取消跨会话协作后，本轮未与另一聊天通信。

## Unity 竞技场塔开战被拒

2026-12-06 核对到主工程 Editor 的实际连接为 `127.0.0.1:7853`，监听进程和启动时间与 R62 服务回执相符。Editor 日志显示 `release=builtin`。此模式从本地工程加载资源，挑战请求缺少签名演出归档 `X-Astral-Presentation`。关卡和队伍查询可以正常打开，挑战接口则会在创建战斗和扣除旗帜前返回 `409 battle_presentation_changed`。编队页将异常显示为「请求未完成，请重试」。截图底部的 `Cards` 提示来自 Sprite Atlas 绑定，属于独立的显示告警。

现行隔离 MySQL 回归通过 1/1，覆盖缺归档身份时返回 409 且旗帜不变，身份匹配时成功创建战斗。R63 本机入口也连接 7853，其签名归档与该 R62 服务的归档身份不同。本机 R63 的冷启动和重开验证覆盖资源下载安装与程序集激活。联机开战依赖配套服务和签名演出归档，Editor 内置资源模式需要独立的开发验证链路。[本机连接与身份证据](../../.artifacts/EditorTowerCheck/Trace.json) · [隔离回归](../../.artifacts/EditorTowerCheck/ServerResults/ServerDatabase.trx)

### 版本配对复验

R63 重新连接实际与其签名内容配对的隔离服务 `7856` 后，正常授权请求进入五角色塔战，模拟战结算生成记录。同时保留来源 R62 的塔战回放 `00000001`，在 R63 服务以原样读回六段磁带。错配反例返回 409，前后旗帜相同。两次测试使用隔离 MySQL 数据库。普通 Editor 由已启动的配对服务配置提供实际挂载的签名资源，默认未配对时仍可做本地界面开发；已有 `7853` 和其数据没有切换。[实际业务请求及旧磁带回执](../../.artifacts/BattleCompat/Runtime/Runf9ce14c5853646f0810dd73eac9efd81/BattleProof.json)

原生 R63 进一步通过启动和模拟战选禁后，在加载战斗场景时触发 `Client and server battle data differ`。上述隔离 HTTP 战斗在旧服务上能结算，客户端还会用当前挂载的战斗配表校验服务端的配表哈希。R62 Host 嵌入的配表为 `c0da4f11…`，R63 Windows 源冻结使用 `539ae6fc…`。R64 客户端和 Host 都从 `05828306` 构建，已核对 Host 内嵌配表与 Windows 冻结输入字节一致。R64 启动器检查完整 Host 文件集合及配套签名内容后进入联机；两个校验均保留。[R63 原生失败位置](../../.artifacts/r63arena-4ff91730f87f4cbfadaa04f9d7c394cb-d3cf29c8255a4853b0d34c5b68777c06.log) · [同源服务回执](../../.artifacts/PackageR64/HostReceipt.json)

### 真实历史战斗复验

在 Unity 通过战斗记录打开 R62 签名归档 `9bf5c8f3…` 的真实塔战 `00000001`。修前先遇到旧 HUD 缺少新版倒计时字体，再遇到同一技能素材被分别嵌入不同资源包后引用身份不同。修后实际播放 5 段事件，末尾游标 41，与原记录的我方胜利一致。旧连击贴图按原坐标渲染，退出后释放历史资源，当前活动版本指针仍为 64。Unity 定向用例 1/1。Windows 与已装母包的升级验证独立执行。[缺字体复现](../../.artifacts/BattleCompat/EditorHistoryAssetRed.xml) · [技能依赖复现](../../.artifacts/BattleCompat/EditorHistoryRosterRed.xml) · [Unity 历史战斗结果](../../.artifacts/HeroPortraitFix/EditorHistory.xml)

R65 Windows 从空缓存下载旧档时触发了 IL2CPP 不支持的磁盘查询。R66 新母包复用启动签名更新使用的平台磁盘接口。实际 Windows 冷缓存通过 5398 下载原 R62 archive `9bf5c8f3…`，与原签名清单和签名的 SHA-256 相符。竞技场 `00000006` 播放全部 25 段，最终完整战斗快照与服务端记录一致，返回后可重开旧战斗。只读中继记录 16 次读取、0 次写入。组合探针之后没能用模拟指针命中当前塔战 `00000012` 的结果按钮，第二段退出 1，网络中没有对第 12 条详情的请求。历史对局结果已单独核对。[R65 冷下载失败](../../.artifacts/R65h/ReplayCheck.json) · [R66 旧对局播放和组合探针结果](../../.artifacts/R66h/ReplayCheck.json) · [网络记录](../../.artifacts/R66h/Network.json)

另在实际 Unity R66 以普通战斗记录入口点击第 `00000012` 条塔战结果，再点击详情弹板内的回放。当前签名资源按生产路径加载五名角色，播放全部五段磁带，末尾游标 54，原记录为我方胜利，完整快照相同。该定向验证 1/1。Windows 组合探针的第二段结果保留在原日志中。[Unity 当前塔战回放](../../.artifacts/BattleCompat/CurrentTower66/Results.xml)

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
