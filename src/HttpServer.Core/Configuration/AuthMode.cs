namespace HttpServer.Core.Configuration;

/// <summary>每个虚拟目录的认证方式。</summary>
public enum AuthMode
{
    /// <summary>继承全局账号(全局未启用则匿名)。</summary>
    Inherit,
    /// <summary>允许匿名访问。</summary>
    Anonymous,
    /// <summary>使用该目录自己的账号密码。</summary>
    Custom,
}
