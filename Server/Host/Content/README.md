# 游戏服只读资源分发

游戏 API、当前版本的资源、历史回放归档共用游戏服现有的 Kestrel 监听器。正式服使用 HTTPS，默认端口为 7728。无需另开文件服务或管理端口。

## 发布目录

未配置 `Content:Root` 时不注册下载路由。需要启用时，将环境变量 `Content__Root` 指向已发布资源的绝对目录。这个目录与游戏服的安装目录及内容根目录应相互独立，不能相互包含。服务账号只需要读取权限。不要放入密钥、程序配置、上传目录或指向其他位置的链接。

```text
<发布根目录>/
  Windows/
    archives/<归档 ID>/
  AndroidEtc2/
    archives/<归档 ID>/
  AndroidAstc/
    archives/<归档 ID>/
  archives/<旧归档 ID>/
```

按实际发布的平台创建子目录。每个平台和每份归档分别放置一套已通过发布工具验签的完整内容，保持清单中的相对路径。启动时扫描各版 `manifest.json`，检查 `manifest.sig` 和载荷是否存在，并核对声明大小、目录边界和重解析点。清单条目限于 `ReplayIdentity.json` 以及 `yooasset/Foundation/`、`yooasset/ReplayArchive/` 内的 `.bundle`、`.version`、`.bytes` 和 `.hash` 文件。服务不进行签名或重新生成清单，客户端仍需验签与校验文件内容。

服务只接受与索引完全匹配的 GET 和 HEAD 请求，支持 Range 断点续传。Windows 客户端的清单与签名路径为 `/Windows/manifest.json` 和 `/Windows/manifest.sig`，Android 使用对应纹理平台目录。未列出的文件即便位于发布目录中也不可下载。

双端同批发布共享战斗归档 ID，使用各自的母包、签名清单和载荷。将同批 ID 配置为游戏服的 `BattleReplay__PresentationArchiveId`。升级时把原先各端的完整发行内容分别保存在对应平台的 `archives/<归档 ID>/` 子目录，ID 从原发行内容的 `ReplayIdentity.json` 读取，是 32 位小写十六进制字符串。平台目录可只保留历史归档，此时访问该平台的当前清单返回 404。

例如，启动使用 `/Windows/manifest.json` 的客户端从 `/Windows/archives/<归档 ID>/manifest.json` 开始取历史版本。Android 按各自纹理平台使用同样的目录结构。其他启动清单路径沿用旧式的 `/archives/<归档 ID>/manifest.json`，与各平台目录互相独立，不做跨平台回退。

## 更新和验证

先在独立目录准备并验证完整发布内容，保留仍需支持的历史归档。切换 `Content__Root` 并重启游戏服，使启动索引与文件一致。不要在运行期间覆盖已挂载的文件。回滚时切回上一份完整目录并重启。删除配置并重启即可关闭下载路由。

`ContentDeliveryTests` 在隔离测试宿主验证平台和回放下载、范围续传、路径限制与未开启时的行为。上线前还需使用实际域名、TLS 证书和签名资源验证两个平台的冷启动和回放下载。
