namespace HttpServer.Core.Configuration;

/// <summary>一个虚拟目录:URL 路径前缀 → 物理目录的映射。</summary>
public sealed class VirtualDirectoryConfig
{
    /// <summary>URL 路径,必须以 / 开头;根目录为 "/"。</summary>
    public string VirtualPath { get; set; } = "/";

    /// <summary>物理目录绝对路径。</summary>
    public string PhysicalPath { get; set; } = "";

    public AuthMode AuthMode { get; set; } = AuthMode.Inherit;

    /// <summary>AuthMode 为 Custom 时使用的用户名。</summary>
    public string? Username { get; set; }

    /// <summary>AuthMode 为 Custom 时使用的密码。</summary>
    public string? Password { get; set; }

    public bool Enabled { get; set; } = true;
}
