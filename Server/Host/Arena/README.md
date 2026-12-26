# 竞技场会话与房间

游戏会话鉴权仍只接受当前有效令牌。社交接口在鉴权失败后使用 `WasReplaced` 区分成功换端和普通失效。查询仅用于通知，不恢复任何旧令牌权限。

开启选禁时由服务端写入战斗规则 40。已保存的规则 39 对局在进入战斗、断线恢复或观战时沿用原版吸血规则。双方命令仍须匹配本局版本和内容摘要。

玩家通过[账号登录和选服](../Entry/README.md)取得会话后，使用 `/api/arena` 的房间、对战与观战接口。固定防守关卡和周结算由[竞技场关卡模块](../ArenaTower/README.md)维护。

仅[本机开发服](../Foundation/README.md#本机开发功能)可显式设置 `Entry:AllowLegacyArenaGuests=true` 用于旧房间协议测试。默认关闭。关闭时，`POST /api/arena/sessions` 返回 `403 account_required`，既有游客令牌也无法通过认证。生产环境和非回环监听会忽略该开关。
