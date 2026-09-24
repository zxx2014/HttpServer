using HttpServer.Core.Configuration;
using HttpServer.Core.Http;

namespace HttpServer.Core.Services;

/// <summary>
/// <see cref="IAuthService"/> 默认实现:各方法逐字符对应原 BasicAuthMiddleware.ResolveAccount、
/// SessionManager.CanAccess、LoginEndpoints 的凭据校验与 ManagementEndpoints.BuildVdirs 的过滤逻辑。
/// SessionManager.Session 为纯数据类,Services 引用它是既定裁定;会话发放仍走 SessionManager。
/// </summary>
public sealed class AuthService : IAuthService
{
    public AuthAccount? ResolveAccount(ServerConfig config, VirtualDirectoryConfig? vd)
    {
        if (vd is null) return null;

        return vd.AuthMode switch
        {
            AuthMode.Anonymous => null,
            AuthMode.Custom => new AuthAccount(
                vd.Username ?? "", vd.Password ?? "",
                $"httpfs:{vd.VirtualPath}"),
            _ => config.GlobalAuth.Enabled
                ? new AuthAccount(config.GlobalAuth.Username, config.GlobalAuth.Password, config.GlobalAuth.Realm)
                : null,
        };
    }

    public bool CanAccess(SessionManager.Session? session, VirtualDirectoryConfig vd, ServerConfig config)
    {
        return vd.AuthMode switch
        {
            AuthMode.Anonymous => true,
            AuthMode.Custom => session is not null
                && !session.IsGlobal
                && string.Equals(session.DirectoryPath, vd.VirtualPath, StringComparison.OrdinalIgnoreCase),
            _ => session is { IsGlobal: true } || !config.GlobalAuth.Enabled,
        };
    }

    public string? Authenticate(ServerConfig config, SessionManager sessions, string username, string password)
    {
        if (config.GlobalAuth.Enabled
            && SecureComparer.Equals(username, config.GlobalAuth.Username)
            && SecureComparer.Equals(password, config.GlobalAuth.Password))
        {
            return sessions.CreateGlobal(username);
        }

        foreach (var vd in config.VirtualDirectories)
        {
            if (vd.Enabled && vd.AuthMode == AuthMode.Custom
                && SecureComparer.Equals(username, vd.Username)
                && SecureComparer.Equals(password, vd.Password))
            {
                return sessions.CreateDirectory(username, vd.VirtualPath);
            }
        }

        return null;
    }

    public IReadOnlyList<VirtualDirectoryConfig> AccessibleVdirs(
        ServerConfig config, SessionManager.Session? session, string? exclude)
    {
        return config.VirtualDirectories
            .Where(v => v.Enabled)
            .Where(v => exclude is null || !string.Equals(v.VirtualPath, exclude, StringComparison.OrdinalIgnoreCase))
            .Where(v => CanAccess(session, v, config))
            .ToList();
    }
}
