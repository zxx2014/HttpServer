namespace HttpServer.Core.Configuration;

/// <summary>监听地址。</summary>
public enum BindMode
{
    /// <summary>仅本机(localhost),不触发防火墙提示。</summary>
    Localhost,
    /// <summary>局域网 / 所有网卡(AnyIP),Windows 首次会弹防火墙授权。</summary>
    Lan,
}
