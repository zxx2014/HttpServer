using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using HttpServer.Core.Configuration;

namespace HttpServer.Core.Tests;

public class AuthTests
{
    private static HttpClient WithAuth(ServerTestHarness s, string user, string pass)
    {
        // 禁用自动重定向,便于断言 302;Basic Auth 放行本身不依赖重定向
        var client = s.CreateClientNoRedirect();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{pass}")));
        return client;
    }

    // ---------- 全局认证 ----------

    [Fact]
    public async Task GlobalAuth_NoCredentials_RedirectsToLogin()
    {
        await using var s = new ServerTestHarness(cfg =>
        {
            cfg.GlobalAuth.Enabled = true;
            cfg.GlobalAuth.Username = "admin";
            cfg.GlobalAuth.Password = "secret";
        });

        using var client = s.CreateClientNoRedirect();
        var resp = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Found, resp.StatusCode);  // 302 → 网页登录页
        Assert.StartsWith("/login", resp.Headers.Location!.ToString());
    }

    [Fact]
    public async Task GlobalAuth_CorrectCredentials_Succeeds()
    {
        await using var s = new ServerTestHarness(cfg =>
        {
            cfg.GlobalAuth.Enabled = true;
            cfg.GlobalAuth.Username = "admin";
            cfg.GlobalAuth.Password = "secret";
        });

        using var client = WithAuth(s, "admin", "secret");
        var resp = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    [Fact]
    public async Task GlobalAuth_WrongCredentials_RedirectsToLogin()
    {
        await using var s = new ServerTestHarness(cfg =>
        {
            cfg.GlobalAuth.Enabled = true;
            cfg.GlobalAuth.Username = "admin";
            cfg.GlobalAuth.Password = "secret";
        });

        using var client = WithAuth(s, "admin", "wrong");
        var resp = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Found, resp.StatusCode);  // 302 → 网页登录页
    }

    [Fact]
    public async Task GlobalAuth_Disabled_AccessIsAnonymous()
    {
        await using var s = new ServerTestHarness();  // 默认全局关闭
        using var client = s.CreateClient();
        var resp = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    // ---------- 目录级认证 ----------

    [Fact]
    public async Task Directory_Anonymous_AllowedDespiteGlobalAuth()
    {
        var pub = CreateTempDir();
        var priv = CreateTempDir();
        try
        {
            await using var s = new ServerTestHarness(cfg =>
            {
                cfg.GlobalAuth.Enabled = true;
                cfg.GlobalAuth.Username = "admin";
                cfg.GlobalAuth.Password = "secret";
                cfg.VirtualDirectories.Clear();
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig
                {
                    VirtualPath = "/public",
                    PhysicalPath = pub,
                    AuthMode = AuthMode.Anonymous,
                });
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig
                {
                    VirtualPath = "/private",
                    PhysicalPath = priv,
                    AuthMode = AuthMode.Inherit,
                });
            });

            using var client = s.CreateClientNoRedirect();
            var pubResp = await client.GetAsync("/public/");
            Assert.Equal(HttpStatusCode.OK, pubResp.StatusCode);

            // 受保护目录匿名访问 → 重定向到网页登录页
            var privResp = await client.GetAsync("/private/");
            Assert.Equal(HttpStatusCode.Found, privResp.StatusCode);
        }
        finally
        {
            Directory.Delete(pub, true);
            Directory.Delete(priv, true);
        }
    }

    [Fact]
    public async Task Directory_CustomUsesItsOwnAccount()
    {
        var dir = CreateTempDir();
        try
        {
            await using var s = new ServerTestHarness(cfg =>
            {
                cfg.GlobalAuth.Enabled = true;
                cfg.GlobalAuth.Username = "admin";
                cfg.GlobalAuth.Password = "secret";
                cfg.VirtualDirectories.Clear();
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig
                {
                    VirtualPath = "/custom",
                    PhysicalPath = dir,
                    AuthMode = AuthMode.Custom,
                    Username = "bob",
                    Password = "pw",
                });
            });

            using (var ok = WithAuth(s, "bob", "pw"))
            {
                Assert.Equal(HttpStatusCode.OK, (await ok.GetAsync("/custom/")).StatusCode);
            }
            // 全局账号对 Custom 目录无效,且未认证 → 重定向到登录页
            using (var wrong = WithAuth(s, "admin", "secret"))
            {
                Assert.Equal(HttpStatusCode.Found, (await wrong.GetAsync("/custom/")).StatusCode);
            }
            using (var anon = s.CreateClientNoRedirect())
            {
                Assert.Equal(HttpStatusCode.Found, (await anon.GetAsync("/custom/")).StatusCode);
            }
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    // ---------- 管理端点认证 ----------

    [Fact]
    public async Task ManagementApi_RequiresAuthWhenDirectoryProtected()
    {
        await using var s = new ServerTestHarness(cfg =>
        {
            cfg.GlobalAuth.Enabled = true;
            cfg.GlobalAuth.Username = "admin";
            cfg.GlobalAuth.Password = "secret";
        });

        // 未认证 → 401
        using (var anon = s.CreateClient())
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent([]), "files", "x.txt");
            var resp = await anon.PostAsync("/.httpfs-api/upload?dir=%2F&path=", form);
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }

        // 已认证 → 200
        using (var authed = WithAuth(s, "admin", "secret"))
        {
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("x")), "files", "x.txt");
            var resp = await authed.PostAsync("/.httpfs-api/upload?dir=%2F&path=", form);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }
    }

    [Fact]
    public async Task ManagementApi_AnonymousDirectory_NoAuthNeeded()
    {
        await using var s = new ServerTestHarness(cfg =>
        {
            cfg.GlobalAuth.Enabled = true;
            cfg.VirtualDirectories[0].AuthMode = AuthMode.Anonymous;
        });

        using var client = s.CreateClient();
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("x")), "files", "x.txt");
        var resp = await client.PostAsync("/.httpfs-api/upload?dir=%2F&path=", form);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    [Fact]
    public async Task ManagementApi_Delete_RequiresAuthWhenDirectoryProtected()
    {
        await using var s = new ServerTestHarness(cfg =>
        {
            cfg.GlobalAuth.Enabled = true;
            cfg.GlobalAuth.Username = "admin";
            cfg.GlobalAuth.Password = "secret";
        });
        await File.WriteAllTextAsync(Path.Combine(s.Root, "secret.txt"), "x");

        // 未认证的删除请求(即便 body 里带 dir)必须 401,不能绕过认证
        using (var anon = s.CreateClient())
        {
            var resp = await anon.PostAsJsonAsync("/.httpfs-api/delete?dir=%2F", new { path = "secret.txt" });
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
            Assert.True(File.Exists(Path.Combine(s.Root, "secret.txt")));
        }

        // 已认证 → 200,文件被删
        using (var authed = WithAuth(s, "admin", "secret"))
        {
            var resp = await authed.PostAsJsonAsync("/.httpfs-api/delete?dir=%2F", new { path = "secret.txt" });
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.False(File.Exists(Path.Combine(s.Root, "secret.txt")));
        }
    }

    [Fact]
    public async Task ManagementApi_InvalidDir_Returns400()
    {
        var dir = CreateTempDir();
        try
        {
            // 无根目录兜底时,不存在的 dir 才真正无效
            await using var s = new ServerTestHarness(cfg =>
            {
                cfg.VirtualDirectories.Clear();
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig { VirtualPath = "/docs", PhysicalPath = dir });
            });
            using var client = s.CreateClient();
            var resp = await client.PostAsJsonAsync("/.httpfs-api/delete?dir=%2Fnonexistent", new { path = "x" });
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    // ---------- 网页登录 ----------

    [Fact]
    public async Task LoginPage_Get_RendersForm()
    {
        await using var s = new ServerTestHarness();
        using var client = s.CreateClient();

        var resp = await client.GetAsync("/login");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var html = await resp.Content.ReadAsStringAsync();
        Assert.Contains("action=\"/login\"", html);
        Assert.Contains("name=\"username\"", html);
        Assert.Contains("用户名", html);   // 默认简体中文
    }

    [Fact]
    public async Task Login_GlobalAccount_SetsCookie_AndGrantsAccess()
    {
        await using var s = new ServerTestHarness(cfg =>
        {
            cfg.GlobalAuth.Enabled = true;
            cfg.GlobalAuth.Username = "admin";
            cfg.GlobalAuth.Password = "secret";
        });

        using var client = s.CreateClientNoRedirect();
        using (var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = "admin",
            ["password"] = "secret",
            ["return"] = "/docs/",
        }))
        {
            var resp = await client.PostAsync("/login", form);
            Assert.Equal(HttpStatusCode.Found, resp.StatusCode);
            Assert.Equal("/docs/", resp.Headers.Location!.ToString());
        }

        // 会话 cookie 已自动存储:受保护根目录可直接访问
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task Login_WrongCredentials_ShowsError()
    {
        await using var s = new ServerTestHarness(cfg =>
        {
            cfg.GlobalAuth.Enabled = true;
            cfg.GlobalAuth.Username = "admin";
            cfg.GlobalAuth.Password = "secret";
        });

        // 无 JS 兼容路径:POST /login 校验失败 → 302 回登录页并带 error 标记
        using (var client = s.CreateClientNoRedirect())
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["username"] = "admin",
                ["password"] = "wrong",
            });
            var resp = await client.PostAsync("/login", form);
            Assert.Equal(HttpStatusCode.Found, resp.StatusCode);
            Assert.Contains("error=1", resp.Headers.Location!.ToString());
        }

        // 前端 JSON 端点:校验失败 → success=false + error key(前端查表显示文案)
        using (var client = s.CreateClient())
        {
            var resp = await client.PostAsJsonAsync("/.httpfs-api/login", new { username = "admin", password = "wrong", @return = "/" });
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var body = await resp.Content.ReadAsStringAsync();
            Assert.Contains("\"success\":false", body);
            Assert.Contains("\"error\":\"invalid\"", body);
        }
    }

    [Fact]
    public async Task Login_CustomDirectoryAccount_GrantsThatDirectoryOnly()
    {
        var custom = CreateTempDir();
        var other = CreateTempDir();
        try
        {
            await using var s = new ServerTestHarness(cfg =>
            {
                cfg.GlobalAuth.Enabled = true;
                cfg.GlobalAuth.Username = "admin";
                cfg.GlobalAuth.Password = "secret";
                cfg.VirtualDirectories.Clear();
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig
                {
                    VirtualPath = "/custom",
                    PhysicalPath = custom,
                    AuthMode = AuthMode.Custom,
                    Username = "bob",
                    Password = "pw",
                });
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig
                {
                    VirtualPath = "/other",
                    PhysicalPath = other,
                    AuthMode = AuthMode.Inherit,
                });
            });

            using var client = s.CreateClientNoRedirect();
            using (var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["username"] = "bob",
                ["password"] = "pw",
            }))
            {
                Assert.Equal(HttpStatusCode.Found, (await client.PostAsync("/login", form)).StatusCode);
            }

            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/custom/")).StatusCode);
            Assert.Equal(HttpStatusCode.Found, (await client.GetAsync("/other/")).StatusCode);  // 无权 → 登录页
        }
        finally
        {
            Directory.Delete(custom, true);
            Directory.Delete(other, true);
        }
    }

    [Fact]
    public async Task Logout_ClearsSession()
    {
        await using var s = new ServerTestHarness(cfg =>
        {
            cfg.GlobalAuth.Enabled = true;
            cfg.GlobalAuth.Username = "admin";
            cfg.GlobalAuth.Password = "secret";
        });

        using var client = s.CreateClientNoRedirect();
        using (var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = "admin",
            ["password"] = "secret",
        }))
        {
            await client.PostAsync("/login", form);
        }
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/")).StatusCode);

        Assert.Equal(HttpStatusCode.Found, (await client.GetAsync("/logout")).StatusCode);
        Assert.Equal(HttpStatusCode.Found, (await client.GetAsync("/")).StatusCode);  // 会话已清除
    }

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "httpfs-auth-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }
}
