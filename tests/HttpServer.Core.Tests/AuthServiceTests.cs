using HttpServer.Core.Configuration;
using HttpServer.Core.Http;
using HttpServer.Core.Services;

namespace HttpServer.Core.Tests;

/// <summary>
/// AuthService 纯单元测试:把原分散在 BasicAuthMiddleware.ResolveAccount、
/// SessionManager.CanAccess、LoginApi.Authenticate、ManagementApi.BuildVdirs
/// 四处的 AuthMode 决策语义固化为单元级矩阵,不启动服务器。
/// </summary>
public sealed class AuthServiceTests
{
    private static readonly AuthService Auth = new();

    private static ServerConfig Config(bool globalAuthEnabled = false) => new()
    {
        GlobalAuth = new GlobalAuthConfig
        {
            Enabled = globalAuthEnabled,
            Username = "admin",
            Password = "secret",
            Realm = "HttpServer",
        },
    };

    private static VirtualDirectoryConfig Vdir(
        string virtualPath, AuthMode authMode = AuthMode.Inherit,
        string? username = null, string? password = null, bool enabled = true) =>
        new()
        {
            VirtualPath = virtualPath,
            PhysicalPath = Path.Combine(Path.GetTempPath(), "httpfs-auth-tests", virtualPath.Trim('/')),
            AuthMode = authMode,
            Username = username,
            Password = password,
            Enabled = enabled,
        };

    private static SessionManager.Session GlobalSession(string username = "admin") =>
        new(username, isGlobal: true, directoryPath: null);

    private static SessionManager.Session DirSession(string virtualPath, string username = "alice") =>
        new(username, isGlobal: false, directoryPath: virtualPath);

    // ---------- ResolveAccount(BasicAuthMiddleware 的账号决策) ----------

    [Fact]
    public void ResolveAccount_NoTarget_ReturnsNull()
    {
        Assert.Null(Auth.ResolveAccount(Config(globalAuthEnabled: true), vd: null));
    }

    [Fact]
    public void ResolveAccount_Anonymous_ReturnsNull_EvenWhenGlobalAuthEnabled()
    {
        var vd = Vdir("/pub", AuthMode.Anonymous);
        Assert.Null(Auth.ResolveAccount(Config(globalAuthEnabled: true), vd));
    }

    [Fact]
    public void ResolveAccount_Custom_ReturnsDirectoryAccount_WithDirectoryRealm()
    {
        var vd = Vdir("/priv", AuthMode.Custom, username: "alice", password: "pw");
        var account = Auth.ResolveAccount(Config(globalAuthEnabled: false), vd);

        Assert.NotNull(account);
        Assert.Equal("alice", account.Username);
        Assert.Equal("pw", account.Password);
        Assert.Equal("httpfs:/priv", account.Realm);
    }

    [Fact]
    public void ResolveAccount_Custom_NullCredentials_BecomeEmptyStrings()
    {
        var vd = Vdir("/priv", AuthMode.Custom, username: null, password: null);
        var account = Auth.ResolveAccount(Config(), vd);

        Assert.NotNull(account);
        Assert.Equal("", account.Username);
        Assert.Equal("", account.Password);
    }

    [Fact]
    public void ResolveAccount_Inherit_GlobalAuthEnabled_ReturnsGlobalAccount()
    {
        var vd = Vdir("/docs", AuthMode.Inherit);
        var account = Auth.ResolveAccount(Config(globalAuthEnabled: true), vd);

        Assert.NotNull(account);
        Assert.Equal("admin", account.Username);
        Assert.Equal("secret", account.Password);
        Assert.Equal("HttpServer", account.Realm);
    }

    [Fact]
    public void ResolveAccount_Inherit_GlobalAuthDisabled_ReturnsNull()
    {
        var vd = Vdir("/docs", AuthMode.Inherit);
        Assert.Null(Auth.ResolveAccount(Config(globalAuthEnabled: false), vd));
    }

    // ---------- CanAccess(SessionManager 的目录访问判定;Inherit 分支为高风险护栏) ----------

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CanAccess_Anonymous_AlwaysTrue(bool globalAuthEnabled)
    {
        var config = Config(globalAuthEnabled);
        var vd = Vdir("/pub", AuthMode.Anonymous);

        Assert.True(Auth.CanAccess(null, vd, config));
        Assert.True(Auth.CanAccess(GlobalSession(), vd, config));
        Assert.True(Auth.CanAccess(DirSession("/other"), vd, config));
    }

    [Fact]
    public void CanAccess_Custom_MatchingDirectorySessionOnly()
    {
        var config = Config(globalAuthEnabled: true);
        var vd = Vdir("/priv", AuthMode.Custom, username: "alice");

        Assert.False(Auth.CanAccess(null, vd, config));
        Assert.False(Auth.CanAccess(GlobalSession(), vd, config));
        Assert.False(Auth.CanAccess(DirSession("/other"), vd, config));
        Assert.True(Auth.CanAccess(DirSession("/priv"), vd, config));
    }

    [Fact]
    public void CanAccess_Custom_DirectoryPathCaseInsensitive()
    {
        var config = Config(globalAuthEnabled: true);
        var vd = Vdir("/Priv", AuthMode.Custom, username: "alice");

        Assert.True(Auth.CanAccess(DirSession("/PRIV"), vd, config));
    }

    [Fact]
    public void CanAccess_Custom_GlobalSession_IgnoredEvenIfSameUsername()
    {
        var config = Config(globalAuthEnabled: true);
        var vd = Vdir("/priv", AuthMode.Custom, username: "alice");

        // 全局会话即使同名也不是该目录账号,不得放行
        Assert.False(Auth.CanAccess(GlobalSession("alice"), vd, config));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CanAccess_Inherit_GlobalSession_AlwaysTrue(bool globalAuthEnabled)
    {
        var vd = Vdir("/docs", AuthMode.Inherit);
        Assert.True(Auth.CanAccess(GlobalSession(), vd, Config(globalAuthEnabled)));
    }

    [Fact]
    public void CanAccess_Inherit_DirectorySession_FalseWhenGlobalAuthEnabled()
    {
        var vd = Vdir("/docs", AuthMode.Inherit);
        var config = Config(globalAuthEnabled: true);

        Assert.False(Auth.CanAccess(DirSession("/docs"), vd, config));
        Assert.False(Auth.CanAccess(DirSession("/priv"), vd, config));
    }

    [Fact]
    public void CanAccess_Inherit_AnySession_TrueWhenGlobalAuthDisabled()
    {
        // 与原实现一致:!globalAuthEnabled 短路放行,目录会话也不例外(目录本身即匿名)
        var vd = Vdir("/docs", AuthMode.Inherit);
        var config = Config(globalAuthEnabled: false);

        Assert.True(Auth.CanAccess(null, vd, config));
        Assert.True(Auth.CanAccess(GlobalSession(), vd, config));
        Assert.True(Auth.CanAccess(DirSession("/priv"), vd, config));
    }

    [Fact]
    public void CanAccess_Inherit_Anonymous_FalseWhenGlobalAuthEnabled()
    {
        var vd = Vdir("/docs", AuthMode.Inherit);
        Assert.False(Auth.CanAccess(null, vd, Config(globalAuthEnabled: true)));
    }

    [Fact]
    public void CanAccess_Inherit_Anonymous_TrueWhenGlobalAuthDisabled()
    {
        // 高风险分支:session is { IsGlobal: true } || !globalAuthEnabled —— 匿名 + 全局未启用 = 放行
        var vd = Vdir("/docs", AuthMode.Inherit);
        Assert.True(Auth.CanAccess(null, vd, Config(globalAuthEnabled: false)));
    }

    [Fact]
    public void CanAccess_Inherit_Anonymous_GlobalAuthEnabledButEmptyCredentials_StillFalse()
    {
        // Enabled 标志(而非凭据是否为空)决定匿名是否放行
        var config = new ServerConfig { GlobalAuth = new GlobalAuthConfig { Enabled = true } };
        var vd = Vdir("/docs", AuthMode.Inherit);
        Assert.False(Auth.CanAccess(null, vd, config));
    }

    // ---------- Authenticate(LoginApi 的凭据校验 + 会话发放) ----------

    [Fact]
    public void Authenticate_GlobalCredentials_ReturnsGlobalSession()
    {
        var config = Config(globalAuthEnabled: true);
        var sessions = new SessionManager();

        var token = Auth.Authenticate(config, sessions, "admin", "secret");

        Assert.NotNull(token);
        var session = sessions.TryGet(token);
        Assert.NotNull(session);
        Assert.True(session.IsGlobal);
        Assert.Equal("admin", session.Username);
        Assert.Null(session.DirectoryPath);
    }

    [Fact]
    public void Authenticate_WrongGlobalPassword_ReturnsNull()
    {
        var config = Config(globalAuthEnabled: true);
        var sessions = new SessionManager();

        Assert.Null(Auth.Authenticate(config, sessions, "admin", "wrong"));
        Assert.Null(Auth.Authenticate(config, sessions, "wrong", "secret"));
    }

    [Fact]
    public void Authenticate_GlobalAuthDisabled_GlobalCredentials_ReturnsNull()
    {
        var config = Config(globalAuthEnabled: false);
        var sessions = new SessionManager();

        Assert.Null(Auth.Authenticate(config, sessions, "admin", "secret"));
    }

    [Fact]
    public void Authenticate_CustomDirectoryCredentials_ReturnsDirectorySession()
    {
        var config = Config(globalAuthEnabled: false);
        config.VirtualDirectories.Add(Vdir("/priv", AuthMode.Custom, username: "alice", password: "pw"));
        var sessions = new SessionManager();

        var token = Auth.Authenticate(config, sessions, "alice", "pw");

        Assert.NotNull(token);
        var session = sessions.TryGet(token);
        Assert.NotNull(session);
        Assert.False(session.IsGlobal);
        Assert.Equal("alice", session.Username);
        Assert.Equal("/priv", session.DirectoryPath);
    }

    [Fact]
    public void Authenticate_DisabledCustomDirectory_Ignored()
    {
        var config = Config(globalAuthEnabled: false);
        config.VirtualDirectories.Add(Vdir("/priv", AuthMode.Custom, username: "alice", password: "pw", enabled: false));
        var sessions = new SessionManager();

        Assert.Null(Auth.Authenticate(config, sessions, "alice", "pw"));
    }

    [Theory]
    [InlineData(AuthMode.Inherit)]
    [InlineData(AuthMode.Anonymous)]
    public void Authenticate_NonCustomDirectoryCredentials_Ignored(AuthMode authMode)
    {
        var config = Config(globalAuthEnabled: false);
        config.VirtualDirectories.Add(Vdir("/docs", authMode, username: "alice", password: "pw"));
        var sessions = new SessionManager();

        Assert.Null(Auth.Authenticate(config, sessions, "alice", "pw"));
    }

    [Fact]
    public void Authenticate_GlobalCheckedBeforeCustomDirectories()
    {
        var config = Config(globalAuthEnabled: true);
        config.VirtualDirectories.Add(Vdir("/priv", AuthMode.Custom, username: "admin", password: "secret"));
        var sessions = new SessionManager();

        var token = Auth.Authenticate(config, sessions, "admin", "secret");

        Assert.NotNull(token);
        var session = sessions.TryGet(token);
        Assert.NotNull(session);
        Assert.True(session.IsGlobal);
    }

    [Fact]
    public void Authenticate_FirstMatchingCustomDirectoryWins()
    {
        var config = Config(globalAuthEnabled: false);
        config.VirtualDirectories.Add(Vdir("/a", AuthMode.Custom, username: "alice", password: "pw"));
        config.VirtualDirectories.Add(Vdir("/b", AuthMode.Custom, username: "alice", password: "pw"));
        var sessions = new SessionManager();

        var token = Auth.Authenticate(config, sessions, "alice", "pw");

        var session = sessions.TryGet(token);
        Assert.NotNull(session);
        Assert.Equal("/a", session.DirectoryPath);
    }

    // ---------- AccessibleVdirs(ManagementApi.BuildVdirs 的可见性过滤) ----------

    [Fact]
    public void AccessibleVdirs_DisabledDirectories_Excluded()
    {
        var config = Config(globalAuthEnabled: true);
        config.VirtualDirectories.Add(Vdir("/on"));
        config.VirtualDirectories.Add(Vdir("/off", enabled: false));

        var result = Auth.AccessibleVdirs(config, GlobalSession(), exclude: null);

        Assert.Equal(new[] { "/on" }, result.Select(v => v.VirtualPath));
    }

    [Fact]
    public void AccessibleVdirs_Exclude_RemovesMatchingDirectory_CaseInsensitive()
    {
        var config = Config(globalAuthEnabled: false);
        config.VirtualDirectories.Add(Vdir("/a"));
        config.VirtualDirectories.Add(Vdir("/b"));

        var result = Auth.AccessibleVdirs(config, null, exclude: "/B");

        Assert.Equal(new[] { "/a" }, result.Select(v => v.VirtualPath));
    }

    [Fact]
    public void AccessibleVdirs_PreservesConfigOrder()
    {
        var config = Config(globalAuthEnabled: false);
        config.VirtualDirectories.Add(Vdir("/z"));
        config.VirtualDirectories.Add(Vdir("/a"));

        var result = Auth.AccessibleVdirs(config, null, exclude: null);

        Assert.Equal(new[] { "/z", "/a" }, result.Select(v => v.VirtualPath));
    }

    [Theory]
    [InlineData(true, new[] { "/pub" })]
    [InlineData(false, new[] { "/pub", "/docs" })]
    public void AccessibleVdirs_Anonymous_GlobalAuthFiltersInheritAndCustom(
        bool globalAuthEnabled, string[] expected)
    {
        var config = Config(globalAuthEnabled);
        config.VirtualDirectories.Add(Vdir("/pub", AuthMode.Anonymous));
        config.VirtualDirectories.Add(Vdir("/docs", AuthMode.Inherit));
        config.VirtualDirectories.Add(Vdir("/priv", AuthMode.Custom, username: "alice", password: "pw"));

        var result = Auth.AccessibleVdirs(config, session: null, exclude: null);

        Assert.Equal(expected, result.Select(v => v.VirtualPath));
    }

    [Fact]
    public void AccessibleVdirs_GlobalSession_SeesInheritAndAnonymous_NotCustom()
    {
        var config = Config(globalAuthEnabled: true);
        config.VirtualDirectories.Add(Vdir("/pub", AuthMode.Anonymous));
        config.VirtualDirectories.Add(Vdir("/docs", AuthMode.Inherit));
        config.VirtualDirectories.Add(Vdir("/priv", AuthMode.Custom, username: "alice", password: "pw"));

        var result = Auth.AccessibleVdirs(config, GlobalSession(), exclude: null);

        Assert.Equal(new[] { "/pub", "/docs" }, result.Select(v => v.VirtualPath));
    }

    [Fact]
    public void AccessibleVdirs_DirectorySession_SeesItsOwnDirectoryAndAnonymous()
    {
        var config = Config(globalAuthEnabled: true);
        config.VirtualDirectories.Add(Vdir("/pub", AuthMode.Anonymous));
        config.VirtualDirectories.Add(Vdir("/priv", AuthMode.Custom, username: "alice", password: "pw"));
        config.VirtualDirectories.Add(Vdir("/other", AuthMode.Custom, username: "bob", password: "pw"));

        var result = Auth.AccessibleVdirs(config, DirSession("/priv"), exclude: null);

        Assert.Equal(new[] { "/pub", "/priv" }, result.Select(v => v.VirtualPath));
    }

    [Fact]
    public void AccessibleVdirs_DirectorySession_ExcludeStillApplies()
    {
        var config = Config(globalAuthEnabled: false);
        config.VirtualDirectories.Add(Vdir("/a"));
        config.VirtualDirectories.Add(Vdir("/b"));

        var result = Auth.AccessibleVdirs(config, DirSession("/b"), exclude: "/b");

        Assert.Equal(new[] { "/a" }, result.Select(v => v.VirtualPath));
    }
}
