using System.Globalization;
using System.Text.Json.Serialization;
using HttpServer.Core.Configuration;
using HttpServer.Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace HttpServer.Core.Http;

/// <summary>
/// 管理端点:上传 / 删除 / 重命名 + 前后端解耦后供前端调用的 state/list/login/logout。
/// 目标虚拟目录一律由查询参数 <c>?dir=</c>(或 state 的 <c>?path=</c>)指定,便于认证中间件(BasicAuth)按同一来源解析。
/// 依赖经构造注入,由 <see cref="CoreServiceCollectionExtensions.AddCoreServices"/> 注册。
/// </summary>
public sealed class ManagementEndpoints
{
    private readonly ServerConfig _config;
    private readonly SessionManager _sessions;
    private readonly IAuthService _auth;
    private readonly IFileService _files;
    private readonly IVirtualDirectoryResolver _resolver;

    public ManagementEndpoints(
        ServerConfig config,
        SessionManager sessions,
        IAuthService auth,
        IFileService files,
        IVirtualDirectoryResolver resolver)
    {
        _config = config;
        _sessions = sessions;
        _auth = auth;
        _files = files;
        _resolver = resolver;
    }

    internal async Task<IResult> UploadAsync(HttpContext context)
    {
        if (!_config.AllowUpload) return Results.StatusCode(403);

        var dir = context.Request.Query["dir"].ToString();
        var sub = context.Request.Query["path"].ToString();
        var uploadResolve = _resolver.ResolveForManagement(_config, dir, sub);
        if (uploadResolve.Location is not { } uploadLocation) return BadResolve(uploadResolve.Failure);
        var target = uploadLocation.FullPath;
        if (!Directory.Exists(target)) return Results.NotFound("directory not found");

        var form = await context.Request.ReadFormAsync();
        var uploaded = await _files.Upload(target, form.Files);
        return Results.Ok(new { uploaded = uploaded.Count });
    }

    internal async Task<IResult> DeleteAsync(HttpContext context, ManageRequest req)
    {
        if (!_config.AllowDelete) return Results.StatusCode(403);

        var dir = context.Request.Query["dir"].ToString();
        var deleteResolve = _resolver.ResolveForManagement(_config, dir, req.Path);
        if (deleteResolve.Location is not { } deleteLocation) return BadResolve(deleteResolve.Failure);
        if (deleteLocation.IsVirtualRoot) return Results.BadRequest("cannot delete virtual directory root");

        var deleted = _files.Delete(deleteLocation.FullPath);
        if (deleted.NotFound) return Results.NotFound();
        return Results.Ok(new { deleted = true });
    }

    internal async Task<IResult> RenameAsync(HttpContext context, ManageRequest req)
    {
        if (!_config.AllowRename) return Results.StatusCode(403);

        var dir = context.Request.Query["dir"].ToString();
        // 注意:原实现中 "missing dir" 先于 "missing newName"/"invalid name" 判定,而
        // "invalid directory" 在其后,故此处保留缺省检查、解析放在名称校验之后,保证顺序等价。
        if (string.IsNullOrEmpty(dir)) return Results.BadRequest("missing dir");
        if (string.IsNullOrWhiteSpace(req.NewName)) return Results.BadRequest("missing newName");
        if (req.NewName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return Results.BadRequest("invalid name");

        var renameResolve = _resolver.ResolveForManagement(_config, dir, req.Path);
        if (renameResolve.Location is not { } renameLocation) return BadResolve(renameResolve.Failure);

        var renamed = _files.Rename(renameLocation.FullPath, req.NewName!);
        if (renamed.NotFound) return Results.NotFound();
        if (renamed.Conflict) return Results.Conflict("target already exists");
        return Results.Ok(new { renamed = true });
    }

    // ---- 状态:当前身份 + 可访问目录 + 当前目录判定(替代落地页服务端渲染) ----
    internal IResult State(HttpContext context)
    {
        var session = _sessions.TryGet(context.Request);
        return Results.Ok(new
        {
            language = _config.Language,
            authenticated = session is not null,
            username = session?.Username,
            isGlobal = session?.IsGlobal,
            allowUpload = _config.AllowUpload,
            allowDelete = _config.AllowDelete,
            allowRename = _config.AllowRename,
            vdirs = BuildVdirs(_config, session, exclude: null),
            current = ResolveCurrent(_config, context.Request.Query["path"].ToString()),
        });
    }

    // ---- 列表:目录条目(替代 DirectoryListPage 的服务端 pageJson 注入) ----
    internal IResult List(HttpContext context)
    {
        var dir = context.Request.Query["dir"].ToString();
        var sub = context.Request.Query["path"].ToString();
        var listResolve = _resolver.ResolveForManagement(_config, dir, sub);
        if (listResolve.Location is not { } listLocation) return BadResolve(listResolve.Failure);
        var full = listLocation.FullPath;
        if (!Directory.Exists(full)) return Results.NotFound("directory not found");

        var session = _sessions.TryGet(context.Request);
        var relClean = listLocation.Relative.Trim('/');
        var entries = _files.ListEntries(full, _config.HideDotFiles)
            .Select(e => new
            {
                name = e.Name,
                directory = e.IsDirectory,
                size = e.IsDirectory ? (long?)null : e.Size,
                modified = e.LastWrite.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            })
            .ToArray();

        return Results.Ok(new
        {
            language = _config.Language,
            virtualPath = listLocation.VirtualDirectory.VirtualPath,
            sub = relClean,
            currentPath = CombinePath(listLocation.VirtualDirectory.VirtualPath, relClean),
            allowUpload = _config.AllowUpload,
            allowDelete = _config.AllowDelete,
            allowRename = _config.AllowRename,
            vdirs = BuildVdirs(_config, session, exclude: listLocation.VirtualDirectory.VirtualPath),
            entries = entries,
        });
    }

    internal IResult Login(HttpContext context, LoginRequest req)
    {
        var token = _auth.Authenticate(_config, _sessions, req.Username ?? "", req.Password ?? "");
        if (token is not null)
        {
            context.Response.Cookies.Append(SessionManager.CookieName, token, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Path = "/",
                MaxAge = SessionManager.SessionLifetime,
            });
            return Results.Ok(new { success = true, redirect = RequestPathUtil.SafeReturnUrl(req.Return) });
        }

        return Results.Ok(new { success = false, error = "invalid" });
    }

    internal IResult Logout(HttpContext context)
    {
        if (context.Request.Cookies.TryGetValue(SessionManager.CookieName, out var token))
            _sessions.Remove(token);
        context.Response.Cookies.Delete(SessionManager.CookieName);
        return Results.Ok(new { success = true });
    }

    // ---- helpers ----

    /// <summary>把解析失败映射为各端点原有的 400 语义;物理路径不存在(404)由调用方自行检查。</summary>
    private static IResult BadResolve(ResolveFailure failure) => failure switch
    {
        ResolveFailure.MissingDirectory => Results.BadRequest("missing dir"),
        ResolveFailure.InvalidDirectory => Results.BadRequest("invalid directory"),
        _ => Results.BadRequest("invalid path"),
    };

    private object? ResolveCurrent(ServerConfig config, string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var resolved = _resolver.ResolveForRequestPath(config, path);
        if (resolved.Location is not { } location || !Directory.Exists(location.FullPath)) return null;
        return new
        {
            virtualPath = location.VirtualDirectory.VirtualPath,
            sub = location.Relative.Trim('/'),
            currentPath = path,
        };
    }

    /// <summary>可见性判定(AuthMode 语义)在 <see cref="Services.AuthService"/>,此处只做 JSON 投影。</summary>
    private object[] BuildVdirs(ServerConfig config, SessionManager.Session? session, string? exclude)
    {
        return _auth.AccessibleVdirs(config, session, exclude)
            .Select(v => new
            {
                path = v.VirtualPath,
                href = RequestPathUtil.HrefFor(v.VirtualPath),
                physicalPath = v.PhysicalPath,
            })
            .ToArray();
    }

    private static string CombinePath(string virtualPath, string sub) =>
        (virtualPath == "/" ? "" : virtualPath) + (sub.Length == 0 ? "" : "/" + sub);
}

internal sealed record ManageRequest(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("newName")] string? NewName);

internal sealed record LoginRequest(
    [property: JsonPropertyName("username")] string? Username,
    [property: JsonPropertyName("password")] string? Password,
    [property: JsonPropertyName("return")] string? Return);

/// <summary>端点映射扩展:从 DI 解析端点实例后注册管理路由。</summary>
public static class ManagementEndpointsExtensions
{
    public static void MapManagementEndpoints(this WebApplication app)
    {
        var eps = app.Services.GetRequiredService<ManagementEndpoints>();
        // 注意:UploadAsync 为"单参 HttpContext + Task<IResult>"形态,方法组会被推断为
        // RequestDelegate 并丢弃返回的 IResult(ASP0016),须转为 Delegate 走路由处理器路径。
        app.MapPost(HttpPaths.ManagementPrefix + "/upload", (Delegate)eps.UploadAsync);
        app.MapPost(HttpPaths.ManagementPrefix + "/delete", eps.DeleteAsync);
        app.MapPost(HttpPaths.ManagementPrefix + "/rename", eps.RenameAsync);
        app.MapGet(HttpPaths.ManagementPrefix + "/state", eps.State);
        app.MapGet(HttpPaths.ManagementPrefix + "/list", eps.List);
        app.MapPost(HttpPaths.ManagementPrefix + "/login", eps.Login);
        app.MapPost(HttpPaths.ManagementPrefix + "/logout", eps.Logout);
    }
}
