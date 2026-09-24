using System.Text;
using HttpServer.Core.Configuration;
using HttpServer.Core.Services;
using Microsoft.AspNetCore.Http;

namespace HttpServer.Core.Http;

/// <summary>
/// 最外层认证:先查网页登录会话(cookie),再兼容 Basic Auth(程序化客户端)。
/// 未认证时:管理 API 返回 401;普通网页请求重定向到 /login 网页登录页。
/// 认证语义按目标虚拟目录的 AuthMode 决定(全局/匿名/自定义)。
/// </summary>
public sealed class BasicAuthMiddleware
{
    private readonly RequestDelegate _next;
    private readonly SessionManager _sessions;
    private readonly IAuthService _auth;
    private readonly IVirtualDirectoryResolver _resolver;

    public BasicAuthMiddleware(
        RequestDelegate next, SessionManager sessions, IAuthService auth, IVirtualDirectoryResolver resolver)
    {
        _next = next;
        _sessions = sessions;
        _auth = auth;
        _resolver = resolver;
    }

    public async Task InvokeAsync(HttpContext context, ServerConfig config)
    {
        // 登录/退出路由不参与认证,交给 endpoint routing
        var reqPath = context.Request.Path.Value ?? "/";
        if (reqPath is HttpPaths.Login or HttpPaths.Logout)
        {
            await _next(context);
            return;
        }

        var target = ResolveTarget(context.Request, config);

        // 1. 网页登录会话优先
        var session = _sessions.TryGet(context.Request);
        if (session is not null
            && (target is null || _auth.CanAccess(session, target, config)))
        {
            await _next(context);
            return;
        }

        // 2. 目标无需认证 → 放行(匿名目录 / 无匹配路径如 /login、/logout、落地页 /)
        var account = _auth.ResolveAccount(config, target);
        if (account is null)
        {
            await _next(context);
            return;
        }

        // 3. Basic Auth 校验(带有效 Authorization 头的程序化客户端兼容)
        var (user, password) = ParseBasicAuth(context.Request);
        if (user is not null && Validate(user, password, account))
        {
            await _next(context);
            return;
        }

        // 4. 未认证
        if (RequestPathUtil.IsManagementRequest(context))
        {
            // 管理 API:返回 401,前端 JS(fetch)处理,不触发浏览器弹窗
            context.Response.StatusCode = 401;
            context.Response.Headers.WWWAuthenticate = $"Basic realm=\"{account.Realm}\"";
            await context.Response.WriteAsync("401 Unauthorized");
            return;
        }

        // 普通网页请求:重定向到网页登录页
        var returnUrl = Uri.EscapeDataString(context.Request.Path.Value ?? "/");
        context.Response.Redirect($"{HttpPaths.Login}?return={returnUrl}", permanent: false);
    }

    /// <summary>
    /// 解析请求目标虚拟目录:管理端点按 ?dir=,普通请求按路径。
    /// 仅用于鉴权语义判定,故只取命中的虚拟目录;路径越界(InvalidPath)时
    /// 结果仍携带命中目录,路径合法性由后续管道以 400 拒绝 —— 与原实现一致。
    /// </summary>
    private VirtualDirectoryConfig? ResolveTarget(HttpRequest request, ServerConfig config)
    {
        if (RequestPathUtil.IsManagementRequest(request.HttpContext))
        {
            var dir = request.Query["dir"].ToString();
            if (string.IsNullOrEmpty(dir)) return null;
            return _resolver.ResolveForManagement(config, dir, sub: null).VirtualDirectory;
        }

        return _resolver.ResolveForRequestPath(config, request.Path.Value ?? "/").VirtualDirectory;
    }

    private static (string? User, string? Password) ParseBasicAuth(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        if (!header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase)) return (null, null);

        var token = header["Basic ".Length..].Trim();
        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(token));
            var idx = decoded.IndexOf(':');
            if (idx < 0) return (null, null);
            return (decoded[..idx], decoded[(idx + 1)..]);
        }
        catch (FormatException)
        {
            return (null, null);
        }
    }

    private static bool Validate(string? user, string? password, AuthAccount account) =>
        SecureComparer.Equals(user, account.Username)
        && SecureComparer.Equals(password, account.Password);
}
