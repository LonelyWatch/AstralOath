namespace AstralOath.Server.Foundation;

/// <summary>Enabled 表示启动时为开发环境且仅监听回环地址。实例在宿主生命周期内只读，避免配置重载改变开发权限。</summary>
internal sealed record DevelopmentAccess(bool Enabled);
