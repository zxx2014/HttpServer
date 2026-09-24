using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;

namespace HttpServer.Core.Http;

/// <summary>
/// 内存会话管理:网页登录成功后发放一次性 token(cookie),后续请求凭 cookie 通过认证。
/// 会话身份 = 全局账号(可访问所有 Inherit 目录)或某个 Custom 目录的账号(只可访问该目录)。
/// 目录访问判定(AuthMode 语义)统一在 <see cref="Services.AuthService"/>,本类只负责会话生命周期。
/// 服务重启即清空,无需持久化。
/// </summary>
public sealed class SessionManager
{
    public const string CookieName = "httpfs_session";

    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(24);

    private readonly ConcurrentDictionary<string, Session> _sessions = new();

    /// <summary>创建全局账号会话,返回 token。</summary>
    public string CreateGlobal(string username) => Create(new Session(username, true, null));

    /// <summary>创建某 Custom 目录账号会话,返回 token。</summary>
    public string CreateDirectory(string username, string virtualPath) =>
        Create(new Session(username, false, virtualPath));

    private string Create(Session session)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _sessions[token] = session;
        return token;
    }

    public Session? TryGet(HttpRequest request)
    {
        if (!request.Cookies.TryGetValue(CookieName, out var token) || string.IsNullOrEmpty(token))
            return null;
        return TryGet(token);
    }

    public Session? TryGet(string token)
    {
        if (_sessions.TryGetValue(token, out var session))
        {
            if (session.ExpiresUtc < DateTimeOffset.UtcNow)
            {
                _sessions.TryRemove(token, out _);
                return null;
            }
            return session;
        }
        return null;
    }

    public void Remove(string token) => _sessions.TryRemove(token, out _);

    public sealed class Session
    {
        public Session(string username, bool isGlobal, string? directoryPath)
        {
            Username = username;
            IsGlobal = isGlobal;
            DirectoryPath = directoryPath;
            ExpiresUtc = DateTimeOffset.UtcNow.Add(SessionLifetime);
        }

        public string Username { get; }

        public bool IsGlobal { get; }

        /// <summary>Custom 目录账号会话对应的虚拟路径;全局会话为 null。</summary>
        public string? DirectoryPath { get; }

        public DateTimeOffset ExpiresUtc { get; set; }
    }
}
