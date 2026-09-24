using HttpServer.Core.Configuration;
using HttpServer.Core.Http;

namespace HttpServer.Core.Tests;

/// <summary>端口 0 起一个真实 Kestrel 实例,供集成测试使用。</summary>
public sealed class ServerTestHarness : IAsyncDisposable
{
    private readonly EmbeddedServer _server;
    private readonly string _root;

    public ServerTestHarness(Action<ServerConfig>? configure = null)
    {
        _root = Path.Combine(Path.GetTempPath(), "httpfs-it-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);

        var cfg = ServerConfig.CreateDefault();
        cfg.Port = 0;
        cfg.VirtualDirectories.Add(new VirtualDirectoryConfig { VirtualPath = "/", PhysicalPath = _root });
        configure?.Invoke(cfg);

        _server = new EmbeddedServer(cfg);
        _server.StartAsync().GetAwaiter().GetResult();
    }

    public string Root => _root;

    public int Port => _server.ActualPort;

    public string BaseUrl => $"http://127.0.0.1:{Port}";

    public HttpClient CreateClient() => new() { BaseAddress = new Uri(BaseUrl) };

    /// <summary>禁用自动重定向的 client,用于断言 302 重定向本身。</summary>
    public HttpClient CreateClientNoRedirect() =>
        new(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(BaseUrl),
        };

    public async ValueTask DisposeAsync()
    {
        await _server.StopAsync();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }
}
