namespace HttpServer.Core.Http;

/// <summary>
/// HTTP 路径常量的唯一来源:登录/退出路由、管理端点与静态前端前缀。
/// 禁止在中间件/端点映射中散落这些路径字面量,改动时只需改这里。
/// </summary>
public static class HttpPaths
{
    /// <summary>网页登录页(GET 表单 / POST 校验发会话 cookie)。</summary>
    public const string Login = "/login";

    /// <summary>网页退出:清除会话 cookie。</summary>
    public const string Logout = "/logout";

    /// <summary>
    /// 管理端点保留前缀 <c>/.httpfs-api/*</c>。
    /// 采用点前缀:默认 HideDotFiles 下同名文件不出现在列表,冲突面最小。
    /// 仅"前缀 + 动作"(如 /.httpfs-api/upload)算管理请求,单独的 /.httpfs-api 按普通路径处理。
    /// </summary>
    public const string ManagementPrefix = "/.httpfs-api";

    /// <summary>静态前端资源前缀(/web/*),由 EmbeddedServer 的 UseStaticFiles 提前接管。</summary>
    public const string WebPrefix = "/web";
}
