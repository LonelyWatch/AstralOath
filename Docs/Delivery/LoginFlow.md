# 登录顺序与安全记忆验收

## 交付范围

2026-12-10 需求，12 月 11 日源码验收。普通启动改为游戏服务探测 → 签名资源检查及下载确认 → 可信主题 → 预填账号表单 → 认证及默认区服会话交换 → 轻触开始。服务器列表不再自动弹出，右下角显示“不凋零的回忆”，点击才开列表。当前单区服，不虚构其他可连接服务器。

源码行为在稳定 Bootstrap，不能热更到旧母包；本轮不构建、签名、发布或部署。现有 R70 分发及正在运行的玩家库、服务不变。

## 参考与实际对照

原片为用户 2026-12-10 登录录像，2348×1320、60 fps、21.133 秒。0–9 秒可见轻触与主动选择服务器，12 秒转场，15–21 秒主页；账号输入、断网错误和注册未出现在这段视频，继续使用工程已有控件。实际查看原片联系图和两张原始背景，未把账号弹板称为原录像像素还原。

原片与采图目录分别为 `.artifacts/LoginFlow/Reference`、`.artifacts/LoginFlow/Views`。新采图用真实 EntryScreen、Canvas、相机和 GPU RenderTexture 读回，不是绘图模拟或拼图。四状态各有2348×1320、2464×1200、1280×1024，共12张；页面构造、按钮返回和图片保持分别回归。当前只有一个服务器，列表行数和原作六服不同；显示名按用户要求。

- [登录表单](../../.artifacts/LoginFlow/Views/Auth2348X1320.png)：使用合成夹具账号，密码掩码，无真实账号。
- [轻触与服务器按钮](../../.artifacts/LoginFlow/Views/Tap2348X1320.png)：保留原提示字形、椭圆底光与共同脉冲。
- [手动打开服务器](../../.artifacts/LoginFlow/Views/Realm2348X1320.png)。
- [窄比例错误提示](../../.artifacts/LoginFlow/Views/Offline1280X1024.png)。

采图未赋值版本文字，沿用 mini 的旧 EpicSeven 字体，不等价当前 Main 的字体 WIP，也不是 Player 或真实指针事件路由验收。原服务器按钮为圆形箭头＋下方昵称，新增图精确复用已有原像素的 AOT 副本，来源记在 EntryAssetSources.json。主题需先通过现有资源校验才可显示，初始检查期间仍用母包树背景；取得后不会因表单、错误或选服返回重置。

## 真实验证

- 安全记忆：Windows DPAPI 实际 RED 后14/14 GREEN；读回、新实例、覆盖、错误身份／损坏拒绝、失败保留旧记录及文件无凭据明文。Android Keystore AES-GCM 条件分支编译通过，未上设备。
- 严格网络探测：真实临时 loopback HTTP，RED1例后9/9 GREEN，覆盖3秒超时、普通请求仍20秒、错误及空响应、无效配置、重定向拒绝和取消。未访问当前游戏服务或真实账号。
- 顺序与页面：原先账号表早于版本探测，实际1例 RED；新增记忆后又实际复现 Hide 时 TMP 密码等到延迟销毁才消失。针对修复后 PlayMode 12/12 GREEN、零跳过，覆盖先内容后认证、断网重试／退出、强更前置、late content取消释放、默认不弹选服、显式按钮、主题保持、预取消和工作线程取消只清旧表。
- 单项报告：[记忆](../../.artifacts/LoginFlow/MemoryCompletion.json)、[网络](../../.artifacts/LoginFlow/ProbeCompletion.json)、[最终顺序／图片与源码身份](../../.artifacts/LoginFlow/SequenceCompletion.json)。旧整场景 EntryFlowTests 的期望已同步新顺序，但本轮没有重新执行完整主页资源链；不能并入12项数字。

## 文件与边界

EntryFlow 负责顺序、内容所有权及认证成功保存；EntryWebClient 增严格 Probe 和只读 Endpoint，保留现有认证协议。EntryScreen／EntryLayout 管理主题、可取消表单和服务器动作。新增 LoginMemory、LoginCipher、LoginStore 提供原子密文文件及平台安全边界。EntryThemeAddressRule 加启动图片校验，新增三张 Resources 图片及各自 meta；旧 GUID 不变。测试入口为 LoginMemoryTests、EntryProbeTests、LoginSequenceTests，旧 EntryFlowTests 更新断言。详细源码 SHA 在上述收据，状态文档与模块 README 同批更新。

没有真实收信／注册、两端 Player、Android Keystore/JNI 设备、人工声音试听或主观脉冲重新拟合。本轮无新增音效编排，沿用已有 Canvas 单次点击反馈；未把引用原音频当作已试听。Windows 加密临时文件若部分写入失败，保留无法核对完整身份的密文残片，不删除身份不明文件；完整旧记录仍保留。现有共同 HTTP DownloadHandlerBuffer 仅在整段缓冲后限制 JSON 长度，未验证大流量接收上限；该既有风险单列，不把8192解析拒绝当内存上限证明。
