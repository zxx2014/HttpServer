using HttpServer.Core.Configuration;
using HttpServer.Core.Http;

namespace HttpServer.Core.Services;

/// <summary>Basic Auth 校验所需的账号三元组:用户名、密码与 WWW-Authenticate realm。</summary>
public sealed record AuthAccount(string Username, string Password, string Realm);

/// <summary>
/// 认证决策:把分散在 BasicAuthMiddleware(账号解析)、SessionManager(目录访问判定)、
/// LoginEndpoints(凭据校验)、ManagementEndpoints(可见目录过滤)四处的 AuthMode 语义收敛为一处。
/// 纯计算,不触碰 HTTP 传输类型;经 AddCoreServices 注册后构造注入。
/// </summary>
public interface IAuthService
{
    /// <summary>
    /// 按目标虚拟目录的 AuthMode 决定 Basic Auth 要求的账号:null 表示无需认证
    /// (匿名目录 / 无匹配路径 / Inherit 且全局认证未启用)。
    /// </summary>
    AuthAccount? ResolveAccount(ServerConfig config, VirtualDirectoryConfig? vd);

    /// <summary>
    /// 当前身份(<paramref name="session"/> 为 null 表示匿名)能否访问某虚拟目录。
    /// 与 BasicAuthMiddleware 的 AuthMode 语义保持一致。
    /// </summary>
    bool CanAccess(SessionManager.Session? session, VirtualDirectoryConfig vd, ServerConfig config);

    /// <summary>校验凭证:匹配全局账号 或 任一 Custom 目录账号,成功返回会话 token。</summary>
    string? Authenticate(ServerConfig config, SessionManager sessions, string username, string password);

    /// <summary>
    /// 当前身份可见且启用的虚拟目录(按配置顺序):排除 <paramref name="exclude"/>
    /// 指定的目录,再按 <see cref="CanAccess"/> 过滤。JSON 投影由调用方完成。
    /// </summary>
    IReadOnlyList<VirtualDirectoryConfig> AccessibleVdirs(
        ServerConfig config, SessionManager.Session? session, string? exclude);
}
