namespace HttpServer.Core.Configuration;

/// <summary>全局访问认证(Basic Auth)。启用后,认证方式为 Inherit 的虚拟目录默认使用此账号。</summary>
public sealed class GlobalAuthConfig
{
    public bool Enabled { get; set; }

    public string Username { get; set; } = "";

    public string Password { get; set; } = "";

    public string Realm { get; set; } = "HttpServer";
}
