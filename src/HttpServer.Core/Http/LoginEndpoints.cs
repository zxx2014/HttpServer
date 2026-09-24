using HttpServer.Core.Configuration;
using HttpServer.Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace HttpServer.Core.Http;

/// <summary>
/// 网页登录/退出路由:/login 表单、POST 校验发会话 cookie、/logout 清除会话。
/// 依赖经构造注入,由 <see cref="CoreServiceCollectionExtensions.AddCoreServices"/> 注册。
/// </summary>
public sealed class LoginEndpoints
{
    private readonly ServerConfig _config;
    private readonly SessionManager _sessions;
    private readonly IAuthService _auth;

    public LoginEndpoints(ServerConfig config, SessionManager sessions, IAuthService auth)
    {
        _config = config;
        _sessions = sessions;
        _auth = auth;
    }

    internal async Task GetLogin(HttpContext context)
    {
        var session = _sessions.TryGet(context.Request);
        var returnUrl = RequestPathUtil.SafeReturnUrl(context.Request.Query["return"].ToString());

        if (session is not null)
        {
            context.Response.Redirect(returnUrl, permanent: false);
            return;
        }

        context.Response.ContentType = "text/html; charset=utf-8";
        await context.Response.WriteAsync(WebShell.GetLogin());
    }

    internal async Task PostLogin(HttpContext context)
    {
        var form = await context.Request.ReadFormAsync();
        var username = form["username"].ToString() ?? "";
        var password = form["password"].ToString() ?? "";
        var returnUrl = RequestPathUtil.SafeReturnUrl(form["return"].ToString());

        var token = _auth.Authenticate(_config, _sessions, username, password);

        if (token is not null)
        {
            context.Response.Cookies.Append(SessionManager.CookieName, token, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Path = "/",
                MaxAge = SessionManager.SessionLifetime,
            });
            context.Response.Redirect(returnUrl, permanent: false);
            return;
        }

        context.Response.Redirect($"{HttpPaths.Login}?error=1&return={Uri.EscapeDataString(returnUrl)}", permanent: false);
    }

    internal Task Logout(HttpContext context)
    {
        if (context.Request.Cookies.TryGetValue(SessionManager.CookieName, out var token))
            _sessions.Remove(token);
        context.Response.Cookies.Delete(SessionManager.CookieName);
        var returnUrl = RequestPathUtil.SafeReturnUrl(context.Request.Query["return"].ToString());
        context.Response.Redirect(returnUrl, permanent: false);
        return Task.CompletedTask;
    }
}

/// <summary>端点映射扩展:从 DI 解析端点实例后注册登录/退出路由。</summary>
public static class LoginEndpointsExtensions
{
    public static void MapLoginEndpoints(this WebApplication app)
    {
        var eps = app.Services.GetRequiredService<LoginEndpoints>();
        app.MapGet(HttpPaths.Login, eps.GetLogin);
        app.MapPost(HttpPaths.Login, eps.PostLogin);
        app.MapGet(HttpPaths.Logout, eps.Logout);
    }
}
