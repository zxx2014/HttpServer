using HttpServer.Core.Localization;

namespace HttpServer.Core.Configuration;

/// <summary>服务根配置。直接与 config.json 对应,字段命名 camelCase 序列化。</summary>
public sealed class ServerConfig
{
    /// <summary>监听端口;0 = 动态分配。</summary>
    public int Port { get; set; } = 8080;

    public BindMode Bind { get; set; } = BindMode.Localhost;

    /// <summary>界面语言代码,见 <see cref="AppLanguages"/>。</summary>
    public string Language { get; set; } = AppLanguages.SimplifiedChinese;

    /// <summary>单个请求体上限;null = 不限。</summary>
    public long? MaxUploadBytes { get; set; } = 1L << 30;

    /// <summary>目录列表中隐藏以 . 开头的文件/文件夹。</summary>
    public bool HideDotFiles { get; set; } = true;

    public bool AllowUpload { get; set; } = true;

    public bool AllowDelete { get; set; } = true;

    public bool AllowRename { get; set; } = true;

    public GlobalAuthConfig GlobalAuth { get; set; } = new();

    public List<VirtualDirectoryConfig> VirtualDirectories { get; set; } = [];

    public static ServerConfig CreateDefault() => new();

    /// <summary>就地规范化字段(端口/语言/虚拟路径),供加载后与保存前调用。</summary>
    public void Normalize()
    {
        if (Port is < 0 or > 65535) Port = 8080;
        if (!AppLanguages.IsSupported(Language)) Language = AppLanguages.SimplifiedChinese;
        if (MaxUploadBytes is < 0) MaxUploadBytes = null;
        foreach (var vd in VirtualDirectories) NormalizeVirtualDirectory(vd);
    }

    public static void NormalizeVirtualDirectory(VirtualDirectoryConfig vd)
    {
        vd.VirtualPath = NormalizeVirtualPath(vd.VirtualPath);
        if (vd.AuthMode == AuthMode.Custom)
        {
            if (string.IsNullOrWhiteSpace(vd.Username)) vd.Username = null;
            if (string.IsNullOrWhiteSpace(vd.Password)) vd.Password = null;
        }
    }

    /// <summary>规范化虚拟路径:保证以 / 开头、无尾部斜杠、路径段用 / 分隔。</summary>
    public static string NormalizeVirtualPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "/";
        var segments = path.Trim().Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length == 0 ? "/" : "/" + string.Join('/', segments);
    }
}
