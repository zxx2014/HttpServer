using Microsoft.AspNetCore.Http;

namespace HttpServer.Core.Http;

/// <summary>
/// 请求路径判定工具。路径前缀统一取自 <see cref="HttpPaths"/>。
/// 仅"前缀 + 动作"(如 /.httpfs-api/upload)算管理请求,单独的 /.httpfs-api 按普通路径处理,
/// 因此真实文件名为 .httpfs-api 时仍可访问。
/// </summary>
internal static class RequestPathUtil
{
    public static bool IsManagementRequest(HttpContext context)
    {
        var path = context.Request.Path.Value ?? "/";
        return path.StartsWith(HttpPaths.ManagementPrefix + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>是否为静态前端资源请求(/web/*)。该前缀由 EmbeddedServer 的 UseStaticFiles 提前接管,不落入虚拟目录匹配。</summary>
    public static bool IsWebRequest(HttpContext context)
    {
        var path = context.Request.Path.Value ?? "/";
        return path.Equals(HttpPaths.WebPrefix, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(HttpPaths.WebPrefix + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>把规范化虚拟路径转成可导航 href:根为 "/",否则 "/seg/seg/" 每段 URL 编码。</summary>
    public static string HrefFor(string virtualPath)
    {
        var segments = virtualPath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length == 0 ? "/" : "/" + string.Join("/", segments.Select(Uri.EscapeDataString)) + "/";
    }

    /// <summary>仅允许站内相对路径,防开放重定向。</summary>
    public static string SafeReturnUrl(string? url)
    {
        if (!string.IsNullOrEmpty(url) && url.StartsWith('/') && !url.StartsWith("//"))
            return url;
        return "/";
    }
}
