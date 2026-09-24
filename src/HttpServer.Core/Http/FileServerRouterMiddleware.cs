using HttpServer.Core.Configuration;
using HttpServer.Core.Services;
using Microsoft.AspNetCore.Http;

namespace HttpServer.Core.Http;

/// <summary>
/// 文件服务路由:按请求匹配虚拟目录 → 目录渲染列表页 / 文件流式响应。
/// 每次请求读 ServerConfig,因此虚拟目录可热增删,无需重启。
/// </summary>
public sealed class FileServerRouterMiddleware
{
    private readonly RequestDelegate _next;

    public FileServerRouterMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ServerConfig config, IVirtualDirectoryResolver resolver)
    {
        var reqPath = context.Request.Path.Value ?? "/";

        // /web/* 静态资源已由 UseStaticFiles 提前接管;未命中即 404,不落入虚拟目录匹配(防撞名)
        if (RequestPathUtil.IsWebRequest(context))
        {
            context.Response.StatusCode = 404;
            return;
        }

        // 管理端点(/.httpfs-api/*)与登录/退出路由交给 endpoint routing
        if (RequestPathUtil.IsManagementRequest(context) || reqPath is HttpPaths.Login or HttpPaths.Logout)
        {
            await _next(context);
            return;
        }

        var path = reqPath;
        var resolve = resolver.ResolveForRequestPath(config, path);

        // 未匹配虚拟目录:根路径存在任一启用 vdir → 返回 SPA 壳(前端用 /.httpfs-api/state 列目录);否则 404
        if (resolve.Location is not { } location)
        {
            if (resolve.Failure == ResolveFailure.InvalidPath)
            {
                // 防穿越校验拒绝(ResolveWithin 返回 null)
                context.Response.StatusCode = 400;
                return;
            }

            if (path == "/" && config.VirtualDirectories.Any(v => v.Enabled))
            {
                context.Response.ContentType = "text/html; charset=utf-8";
                await context.Response.WriteAsync(WebShell.GetIndex());
                return;
            }

            context.Response.StatusCode = 404;
            return;
        }

        if (Directory.Exists(location.FullPath))
        {
            // 目录浏览返回 SPA 壳;条目数据由前端经 /.httpfs-api/list 拉取
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.WriteAsync(WebShell.GetIndex());
            return;
        }

        if (File.Exists(location.FullPath))
        {
            await FileResponder.SendAsync(context, location.FullPath);
            return;
        }

        context.Response.StatusCode = 404;
    }
}
