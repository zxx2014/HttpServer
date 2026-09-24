using System.Net;
using HttpServer.Core.Configuration;
using HttpServer.Core.Events;
using HttpServer.Core.Logging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Server.Kestrel;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace HttpServer.Core.Http;

/// <summary>
/// 内嵌 Kestrel 服务:承载认证、文件路由与管理端点。
/// 通过 StartAsync/StopAsync 控制生命周期;事件与日志回调供 UI 订阅。
/// </summary>
public sealed class EmbeddedServer : IAsyncDisposable
{
    private readonly ServerConfig _config;
    private readonly Action<ServerStatus> _onStatus;
    private readonly Action<LogEntry> _onLog;
    private WebApplication? _app;
    private int _actualPort;

    public EmbeddedServer(ServerConfig config, IServerEventSink? sink = null)
    {
        _config = config;
        _onStatus = sink is null ? _ => { } : sink.OnStatusChanged;
        _onLog = sink is null ? _ => { } : sink.OnLog;
    }

    public int ActualPort => _actualPort;

    public bool IsRunning => _app is not null;

    public async Task StartAsync(CancellationToken ct = default)
    {
        if (_app is not null) return;
        _onStatus(ServerStatus.Starting);

        var builder = WebApplication.CreateBuilder();
        builder.Environment.ContentRootPath = AppContext.BaseDirectory;
        builder.WebHost.UseSetting(WebHostDefaults.ServerUrlsKey, string.Empty);
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(new ServerLoggerProvider(_onLog));
        builder.Services.AddCoreServices(_config);
        builder.WebHost.ConfigureKestrel(o =>
        {
            o.Limits.MaxRequestBodySize = _config.MaxUploadBytes;
            if (_config.Port == 0)
            {
                // 动态端口:ListenLocalhost(0) 不支持,需显式 IP
                o.Listen(_config.Bind == BindMode.Lan ? IPAddress.Any : IPAddress.Loopback, 0);
            }
            else if (_config.Bind == BindMode.Lan)
            {
                o.ListenAnyIP(_config.Port);
            }
            else
            {
                o.ListenLocalhost(_config.Port);
            }
        });

        var app = builder.Build();
        ConfigurePipeline(app);
        _app = app;

        try
        {
            await app.StartAsync(ct);
        }
        catch
        {
            _app = null;
            await app.DisposeAsync();
            _onStatus(ServerStatus.Stopped);
            throw;
        }

        _actualPort = ReadActualPort(app);
        _onLog(new LogEntry(DateTimeOffset.Now, Severity.Info, $"服务已启动,地址 http://127.0.0.1:{_actualPort}"));
        _onStatus(ServerStatus.Running);
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        var app = _app;
        if (app is null) return;
        _app = null;

        _onStatus(ServerStatus.Stopping);
        try
        {
            await app.StopAsync(ct);
        }
        finally
        {
            await app.DisposeAsync();
        }

        _actualPort = 0;
        _onLog(new LogEntry(DateTimeOffset.Now, Severity.Info, "服务已停止"));
        _onStatus(ServerStatus.Stopped);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        GC.SuppressFinalize(this);
    }

    private void ConfigurePipeline(WebApplication app)
    {
        // 静态前端资源(/web/*)挂在认证之前,使匿名也能拿到登录页与样式/脚本。
        // 资源内嵌于 HttpServer.Web 程序集,单文件发布后不再依赖磁盘 wwwroot 目录。
        app.UseStaticFiles(new StaticFileOptions
        {
            RequestPath = HttpPaths.WebPrefix,
            FileProvider = new ManifestEmbeddedFileProvider(
                typeof(global::HttpServer.Web.WebAssemblyMarker).Assembly, "wwwroot"),
            OnPrepareResponse = ctx =>
                ctx.Context.Response.Headers.CacheControl = "public,max-age=3600",
        });

        app.UseMiddleware<BasicAuthMiddleware>();
        app.UseMiddleware<FileServerRouterMiddleware>();
        app.MapManagementEndpoints();
        app.MapLoginEndpoints();
    }

    private static int ReadActualPort(WebApplication app)
    {
        var server = app.Services.GetRequiredService<IServer>();
        var feature = server.Features.Get<IServerAddressesFeature>();
        var address = feature?.Addresses.FirstOrDefault();
        if (address is null) return 0;
        try
        {
            return new Uri(address).Port;
        }
        catch (UriFormatException)
        {
            return 0;
        }
    }
}
