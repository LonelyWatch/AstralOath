# ADR：冻结权威事件磁带作为历史战斗回放来源

日期：2026-12-02。状态：实施中，用户已决定建设回放；后端和Player验收分别记录。

既有Tower/Arena重连通过seed和命令在当前catalog重建。它适合同版本运行中的战斗，不保证改规则后历史回放，且内存保留事件有长度上限。

采用服务端事务内的冻结开场、逐操作Snapshot/Events、最终结果和操作等待毫秒。持久磁带不截断2048事件，客户端直接重放权威事件，避免历史被当前技能/装备/随机规则重算。另存原seed、完整规则配置及其hash、冻结阵容/装备/技能，供审计和同版本重演验证。新战斗开场分配最少8位的递增编号；仅完成事务后对列表可见，来源唯一键实现幂等。

替代方案只存录像文件体积较大且难做单位统计和镜头控制；只存seed/命令较小但规则升级会改变结果，故未选。事件磁带比命令多占空间，分步读取与最大50条分页控制响应；历史记录不承诺不存在的时序。

实际画面还依赖对应签名内容和表现配置。记录必须携带身份，历史签名发布须按hash留存；没有匹配资源不能声称逐像素原样回放。禁止客户端回放结算奖励、修改真实战斗或根据动画回调发奖。

服务端写入与结算/audit同事务，公开列表仅显示玩家公开名、头像、阵容与结果，内部参与者ID只用于权限筛选，realm过滤覆盖列表、详情和磁带。没有数据库迁移/原生回放验收时不标部署通过。

## 签名身份与历史资源隔离

实际发行的Yoo版本是 `foundation-59` 一类字符串，不是发行构建32位ID。因此 `PackageUnity.ps1` 从完成构建目录末尾取真实GUID、从完成收据取母包和目标平台，生成顶层 `ReplayIdentity.json` 并纳入同一RSA签名清单；包含archiveId、baselineId/platform/architecture、packageVersion、presentationContract=1和presentationPackage=ReplayArchive。未带此文件的旧包不能用外部目录名假装可信身份。CurrentPresentation只收已验证的32位ID，内置/编辑器缺签名时允许空但不冒称视觉可回放。

已否决「只给Foundation元文件改名成ReplayArchive」方案。Yoo各ResourcePackage独立维护loader，默认文件系统直接LoadFromFileAsync；同一CAB在当前包仍持有时再次装载会冲突，且解密接口不能安全接管默认卸载所有权。只读源码调查及待原生验证事实见 `.artifacts/battle-record-review/YooIsolation/Review.md`。产品已删除元文件改名，不把别名视作资源隔离。

采用公开构建API另外构建固定名 `ReplayArchive` 的资源包，在其构建期间暂用UniqueBundleName=true，finally恢复原收集器和设置；原Foundation包维持既有设置。只收battle地址、其完整依赖、原角色依赖分包、通用shader变体及code/manifest纯数据；不把历史业务DLL作为可执行入口。签名前校验独立包全部内部bundle名含replayarchive_前缀，连shader/share等特殊bundle也必须满足，不满足直接拒绝发行。主包和回放包各有对应冻结源索引；相同registry源再次出现必须字节一致。专用包增加发布体积，换取与当前包明确独立的Unity bundle身份。

历史加载先通过ContentUpdater.GetRelease只读验签/路径/schema/全部SHA，不Activate、不改当前active pointer。ContentRelease同时封存本次已验签manifest指纹，identity/version读取及稍后的复制再次绑定该指纹，防止验签后合法清单替换或身份文件篡改。复制只取签名清单中ReplayArchive包条目，复制每段字节时重验大小/SHA；目标是独立受控GUID缓存，清理前再验证绝对路径和父目录。历史租约以独立asset/scene服务加载专用包。关闭须先卸回放场景/绑定，再CloseAsync；只DestroyAsync+RemovePackage此子包，不销毁当前Yoo全局owner。当前同archiveId走当前服务借用快路径。

2026-12-06 按用户明确要求，本段更新历史资源的母包限制。新战斗仍用当前客户端和服务的同一签名演出身份。历史读档核对归档自身签名的来源母包、磁带的 archiveId、平台、架构及 `presentationContract`。当前运行母包变化时，仍可以读取相同表现合同的旧资产。归档内的 `code/manifest` 作为元数据与归档来源核对，不参与业务程序集激活。丢失签名身份、未发布 `ReplayArchive`、平台或架构不匹配及未知合同仍拒绝。旧磁带沿用已经录制的事件和等待时间，不按新版本规则重算。

`ReplayYooTests` 在 Unity 加载真实 R63 Foundation 和较早 R62 的战斗场景，核对场景关闭后当前资产仍可读、旧资源临时目录释放、活动指针未改。本机原始分发 R59 的签名清单未包含回放包，其中没有可验证的旧战斗表现可以恢复。更早未记录事件磁带的对局同样没有可播放记录。[实际 R62 档案核验](../../../.artifacts/HistoricalReplay/Green.log) · [Unity 图形回归证据](../../../.artifacts/HeroPortraitFix/Green.xml)

后续发行须保留已可播放对局的原始磁带、签名清单与资源。增加磁带格式或表现合同时，须保留旧格式读取路径，并用发布前真实结算的历史对局在新客户端回放到原结局。发布验证覆盖旧归档可取、播放界面可用及结束退出后新战斗仍可开始。

2026-12-07 单步以 v1 磁带中保存的操作及其结算快照为边界，开场单独计作第零步。同一次指令内的反击、连携和被动仍属于这一条操作。跳转用所选快照同步表现，当前技能尾效和声音由播放器释放。快照照原规则版本解析，单步无需新增磁带字段、服务器请求或写入。技能进行中底栏仍可输入。

资源 62 的历史场景使用各自的状态回合数及连击数字贴图，沿用原有位置与颜色。回放的播放控制条掌管等待，历史场景可在缺少后来加入的联机决策倒计时字体时加载。旧 Yoo 包可在多个依赖包内重复嵌入同源技能表现。旧档载入只合并内容一致的重复副本，冲突时终止加载。当前联机包继续按引用身份核对。过往业务程序集作为归档元数据保留，播放使用当前程序集。[旧场景首次进入的资源失败](../../../.artifacts/BattleCompat/EditorHistoryAssetRed.xml)

本机缺档时，ReplayArchiveFetch只接受启动已pin源的authority，从不接受记录中的URL，固定请求同源 `/archives/<32hex>/manifest.json` 和 `.sig`。正式环境只HTTPS，开发只显式回环HTTP，禁用全部重定向。每个ID在独立archive store安装，进程锁防同机竞争；候选签名、全部SHA、ID、母包及表现合同验证通过后才原子提交到缓存，不切主active pointer、不执行旧DLL。失败/取消的独立stage清理，后续用户请求可重试；已验证缓存不再联网。本地静态feed只读不可变签名发行目录，路由和工具身份保护另由LocalPlay执行。真实HTTP/RSA的11项安全/重试测试通过；真实不同发行资源从本机feed下载、原生播放和普通窗口截图仍须整体验收。

## 开战时冻结并限制表现身份

只保存部署当前ID不能证明客户端使用同一表现，因此真实战斗在创建房间/加入/选禁及battle请求增加X-Astral-Presentation准入。客户端只从已验证的CurrentPresentation传入，服务端以自己的部署ID严格匹配，未配置503，缺失/不一致409。房间从创建时即在现有draft JSON冻结身份；锁内检查先于超时推进和幂等返回。爬塔从已冻结record metadata验证旧attempt，不对旧记录重写当前ID。这允许不变更037/038结构完成此边界。当前部署不继续旧身份房间/attempt，明确要求重开；离房和历史只读接口继续可用。

此请求头用于限制产品版本一致性，并不作为用户认证或客户端完整性证明；用户权限仍走Bearer/session/realm，规则权威仍在服务端。不能将用户自报URL、Yoo版本字符串、未签目录身份用于历史资源信任。实际HTTP路径只接收格式受限ID，历史manifest来源由启动pin派生。

本轮证据：真实SQL先红后绿，最终完整761/761；当前实际客户端源码的纯.NET HTTP合同7/7；移除复制源码发头语句的事后负向控制4项失败，与原Git HEAD缺构造参数的编译失败分开记录。归档pointer夹具已纠正为实际active-release，跨端口redirect不跟随，25项归档证明验证通过。普通Unity和真实同母包历史包并存/回放仍须协调者单独执行。
