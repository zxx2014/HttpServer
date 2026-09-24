using Microsoft.Extensions.FileProviders;

namespace HttpServer.Core.Http;

/// <summary>
/// 读取并缓存静态壳页(index/login)。资源内嵌于 HttpServer.Web 程序集(wwwroot 前缀),
/// 单文件发布后不再依赖磁盘目录。文件缺失时返回友好降级页,不抛异常。
/// </summary>
public static class WebShell
{
    private static readonly Lazy<string?> Index = new(() => Read("index.html"));
    private static readonly Lazy<string?> Login = new(() => Read("login.html"));

    private static string? Read(string name)
    {
        var provider = new ManifestEmbeddedFileProvider(
            typeof(global::HttpServer.Web.WebAssemblyMarker).Assembly, "wwwroot");
        var file = provider.GetFileInfo(name);
        if (!file.Exists) return null;
        using var stream = file.CreateReadStream();
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>SPA 壳页(落地/目录浏览共用)。</summary>
    public static string GetIndex() => Index.Value ?? Missing("index.html");

    /// <summary>公开登录页。</summary>
    public static string GetLogin() => Login.Value ?? Missing("login.html");

    private static string Missing(string name) =>
        "<!DOCTYPE html><html><head><meta charset=\"utf-8\"/></head><body><p>Web resource missing: "
        + name + ". Ensure the web resources are embedded in this application.</p></body></html>";
}
