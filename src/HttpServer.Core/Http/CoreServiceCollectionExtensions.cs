using HttpServer.Core.Configuration;
using HttpServer.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace HttpServer.Core.Http;

/// <summary>
/// Core 组合根:注册 HTTP 管道(认证中间件 / 文件路由 / 端点)所需的全部服务。
/// EmbeddedServer 在 <c>builder.Build()</c> 之前调用,保证端点与中间件的构造注入均可解析。
/// </summary>
public static class CoreServiceCollectionExtensions
{
    public static IServiceCollection AddCoreServices(this IServiceCollection services, ServerConfig config)
    {
        // sink 不进容器:EmbeddedServer 已在构造期把它接到 ServerLoggerProvider。
        return services
            .AddSingleton(config)
            .AddSingleton<SessionManager>()
            .AddSingleton<IVirtualDirectoryResolver, VirtualDirectoryResolver>()
            .AddSingleton<IAuthService, AuthService>()
            .AddSingleton<IFileService, FileService>()
            // 两个 Map 扩展在启动期 GetRequiredService 捕获单实例,Singleton 才与实际用法一致。
            .AddSingleton<ManagementEndpoints>()
            .AddSingleton<LoginEndpoints>();
    }
}
