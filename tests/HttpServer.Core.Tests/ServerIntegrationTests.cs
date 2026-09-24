using System.Net;
using System.Net.Http.Json;
using System.Text;
using HttpServer.Core.Configuration;

namespace HttpServer.Core.Tests;

public class ServerIntegrationTests : IDisposable
{
    public void Dispose() { GC.SuppressFinalize(this); }

    // ---------- 目录列表(数据来自 /.httpfs-api JSON) ----------

    [Fact]
    public async Task GetRoot_ReturnsHtmlListPage()
    {
        await using var s = new ServerTestHarness();
        Directory.CreateDirectory(Path.Combine(s.Root, "sub"));
        await File.WriteAllTextAsync(Path.Combine(s.Root, "a.txt"), "hello");

        using var client = s.CreateClient();
        var resp = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.StartsWith("text/html", resp.Content.Headers.ContentType!.ToString());
        var html = await resp.Content.ReadAsStringAsync();
        Assert.Contains("id=\"app\"", html);      // 前后端解耦后返回 SPA 壳
        Assert.Contains("/web/app.js", html);      // 引用前端脚本

        var list = await client.GetFromJsonAsync<ListResponse>("/.httpfs-api/list?dir=%2F&path=");
        Assert.NotNull(list);
        Assert.Contains(list!.Entries!, e => e.Name == "a.txt");
        Assert.Contains(list.Entries!, e => e.Name == "sub" && e.Directory);
    }

    [Fact]
    public async Task GetSubDirectory_ShowsContents()
    {
        await using var s = new ServerTestHarness();
        Directory.CreateDirectory(Path.Combine(s.Root, "sub"));
        await File.WriteAllTextAsync(Path.Combine(s.Root, "sub", "b.txt"), "x");

        using var client = s.CreateClient();
        var list = await client.GetFromJsonAsync<ListResponse>("/.httpfs-api/list?dir=%2F&path=sub");
        Assert.Contains(list!.Entries!, e => e.Name == "b.txt");
    }

    [Fact]
    public async Task ListPage_FollowsLanguage()
    {
        await using var s = new ServerTestHarness(cfg => cfg.Language = "en");
        using var client = s.CreateClient();
        var state = await client.GetFromJsonAsync<StateResponse>("/.httpfs-api/state");
        Assert.Equal("en", state!.Language);
    }

    [Fact]
    public async Task HideDotFiles_ExcludesDotFiles()
    {
        await using var s = new ServerTestHarness();  // HideDotFiles 默认 true
        await File.WriteAllTextAsync(Path.Combine(s.Root, ".hidden"), "x");
        await File.WriteAllTextAsync(Path.Combine(s.Root, "visible.txt"), "x");

        using var client = s.CreateClient();
        var list = await client.GetFromJsonAsync<ListResponse>("/.httpfs-api/list?dir=%2F&path=");
        Assert.Contains(list!.Entries!, e => e.Name == "visible.txt");
        Assert.DoesNotContain(list.Entries!, e => e.Name == ".hidden");
    }

    // ---------- 下载与 Range ----------

    [Fact]
    public async Task Download_ReturnsContentAndMime()
    {
        await using var s = new ServerTestHarness();
        await File.WriteAllTextAsync(Path.Combine(s.Root, "hello.txt"), "hello world");

        using var client = s.CreateClient();
        var resp = await client.GetAsync("/hello.txt");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.StartsWith("text/plain", resp.Content.Headers.ContentType!.ToString());
        Assert.Equal("hello world", await resp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Range_FirstPart_Returns206()
    {
        await using var s = new ServerTestHarness();
        var data = Enumerable.Range(0, 1000).Select(i => (byte)(i % 256)).ToArray();
        await File.WriteAllBytesAsync(Path.Combine(s.Root, "data.bin"), data);

        using var client = s.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/data.bin");
        req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 99);
        var resp = await client.SendAsync(req);

        Assert.Equal(HttpStatusCode.PartialContent, resp.StatusCode);
        Assert.Equal("bytes 0-99/1000", resp.Content.Headers.ContentRange!.ToString());
        var body = await resp.Content.ReadAsByteArrayAsync();
        Assert.Equal(100, body.Length);
        Assert.Equal(data[..100], body);
    }

    [Fact]
    public async Task Range_OpenEnded_ReturnsRest()
    {
        await using var s = new ServerTestHarness();
        var data = Enumerable.Range(0, 1000).Select(i => (byte)(i % 256)).ToArray();
        await File.WriteAllBytesAsync(Path.Combine(s.Root, "data.bin"), data);

        using var client = s.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/data.bin");
        req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(500, null);
        var resp = await client.SendAsync(req);

        Assert.Equal(HttpStatusCode.PartialContent, resp.StatusCode);
        var body = await resp.Content.ReadAsByteArrayAsync();
        Assert.Equal(500, body.Length);
        Assert.Equal(data[500..], body);
    }

    [Fact]
    public async Task Range_Suffix_ReturnsLastNBytes()
    {
        await using var s = new ServerTestHarness();
        var data = Enumerable.Range(0, 1000).Select(i => (byte)(i % 256)).ToArray();
        await File.WriteAllBytesAsync(Path.Combine(s.Root, "data.bin"), data);

        using var client = s.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/data.bin");
        // RangeHeaderValue 不支持 "-N" 后缀形式,手工构造 header
        req.Headers.TryAddWithoutValidation("Range", "bytes=-100");
        var resp = await client.SendAsync(req);

        Assert.Equal(HttpStatusCode.PartialContent, resp.StatusCode);
        var body = await resp.Content.ReadAsByteArrayAsync();
        Assert.Equal(data[900..], body);
    }

    [Fact]
    public async Task Range_BeyondLength_Returns416()
    {
        await using var s = new ServerTestHarness();
        await File.WriteAllBytesAsync(Path.Combine(s.Root, "data.bin"), new byte[100]);

        using var client = s.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/data.bin");
        req.Headers.TryAddWithoutValidation("Range", "bytes=1000-");
        var resp = await client.SendAsync(req);

        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, resp.StatusCode);
    }

    // ---------- 上传 ----------

    [Fact]
    public async Task Upload_Multipart_WritesFile()
    {
        await using var s = new ServerTestHarness();
        using var client = s.CreateClient();

        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("file-content")), "files", "up.txt");
        var resp = await client.PostAsync("/.httpfs-api/upload?dir=%2F&path=", form);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("file-content", await File.ReadAllTextAsync(Path.Combine(s.Root, "up.txt")));
    }

    [Fact]
    public async Task Upload_ToSubdirectory_WritesThere()
    {
        await using var s = new ServerTestHarness();
        Directory.CreateDirectory(Path.Combine(s.Root, "docs"));
        using var client = s.CreateClient();

        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("x")), "files", "f.txt");
        var resp = await client.PostAsync("/.httpfs-api/upload?dir=%2F&path=docs", form);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.True(File.Exists(Path.Combine(s.Root, "docs", "f.txt")));
    }

    [Fact]
    public async Task Upload_FilenameTraversal_IsStripped()
    {
        await using var s = new ServerTestHarness();
        using var client = s.CreateClient();

        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("x")), "files", "../evil.txt");
        var resp = await client.PostAsync("/.httpfs-api/upload?dir=%2F&path=", form);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.True(File.Exists(Path.Combine(s.Root, "evil.txt")));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(s.Root)!, "evil.txt")));
    }

    [Fact]
    public async Task Upload_LargeFile_ExceedsKestrelDefaultLimit()
    {
        // Kestrel 默认请求体上限 30MB;配置 MaxUploadBytes=1GB,31MB 文件应能上传成功
        await using var s = new ServerTestHarness();
        using var client = s.CreateClient();

        var big = new byte[31 * 1024 * 1024];
        new Random(42).NextBytes(big);

        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(big), "files", "big.bin");
        var resp = await client.PostAsync("/.httpfs-api/upload?dir=%2F&path=", form);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var written = new FileInfo(Path.Combine(s.Root, "big.bin"));
        Assert.Equal(big.Length, written.Length);
    }

    [Fact]
    public async Task Upload_Disabled_Returns403()
    {
        await using var s = new ServerTestHarness(cfg => cfg.AllowUpload = false);
        using var client = s.CreateClient();
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent([]), "files", "x.txt");
        var resp = await client.PostAsync("/.httpfs-api/upload?dir=%2F&path=", form);
        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
    }

    // ---------- 删除 / 重命名 ----------

    [Fact]
    public async Task Delete_RemovesFile()
    {
        await using var s = new ServerTestHarness();
        await File.WriteAllTextAsync(Path.Combine(s.Root, "del.txt"), "x");
        using var client = s.CreateClient();

        var resp = await client.PostAsJsonAsync("/.httpfs-api/delete?dir=%2F", new { path = "del.txt" });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.False(File.Exists(Path.Combine(s.Root, "del.txt")));
    }

    [Fact]
    public async Task Delete_VirtualRoot_Rejected()
    {
        await using var s = new ServerTestHarness();
        using var client = s.CreateClient();

        var resp = await client.PostAsJsonAsync("/.httpfs-api/delete?dir=%2F", new { path = "" });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Rename_ChangesName()
    {
        await using var s = new ServerTestHarness();
        await File.WriteAllTextAsync(Path.Combine(s.Root, "old.txt"), "x");
        using var client = s.CreateClient();

        var resp = await client.PostAsJsonAsync("/.httpfs-api/rename?dir=%2F", new { path = "old.txt", newName = "new.txt" });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.False(File.Exists(Path.Combine(s.Root, "old.txt")));
        Assert.True(File.Exists(Path.Combine(s.Root, "new.txt")));
    }

    [Fact]
    public async Task Rename_ToExisting_Returns409()
    {
        await using var s = new ServerTestHarness();
        await File.WriteAllTextAsync(Path.Combine(s.Root, "a.txt"), "x");
        await File.WriteAllTextAsync(Path.Combine(s.Root, "b.txt"), "x");
        using var client = s.CreateClient();

        var resp = await client.PostAsJsonAsync("/.httpfs-api/rename?dir=%2F", new { path = "a.txt", newName = "b.txt" });
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
    }

    // ---------- 路径穿越与保留路径 ----------

    [Fact]
    public async Task PathTraversal_EncodedDotDot_Rejected()
    {
        await using var s = new ServerTestHarness();
        using var client = s.CreateClient();

        var resp = await client.GetAsync("/%2e%2e/%2e%2e/escape.txt");
        Assert.True((int)resp.StatusCode >= 400 && (int)resp.StatusCode < 500, $"got {(int)resp.StatusCode}");
    }

    [Fact]
    public async Task ReservedPath_DotNameFile_StillServed()
    {
        // 真实文件名为 .httpfs-api(无动作路径)应仍可访问,不被管理端点遮蔽
        await using var s = new ServerTestHarness();
        await File.WriteAllTextAsync(Path.Combine(s.Root, ".httpfs-api"), "reserved-file");
        using var client = s.CreateClient();

        var resp = await client.GetAsync("/.httpfs-api");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("reserved-file", await resp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task UnmatchedPath_Returns404()
    {
        await using var s = new ServerTestHarness();
        using var client = s.CreateClient();
        var resp = await client.GetAsync("/no-such-vdir/x");
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    // ---------- 多虚拟目录 ----------

    [Fact]
    public async Task MultipleVirtualDirs_ResolveIndependently()
    {
        var dirA = Path.Combine(Path.GetTempPath(), "httpfs-a-" + Guid.NewGuid().ToString("N"));
        var dirB = Path.Combine(Path.GetTempPath(), "httpfs-b-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);
        await File.WriteAllTextAsync(Path.Combine(dirA, "fromA.txt"), "A");
        await File.WriteAllTextAsync(Path.Combine(dirB, "fromB.txt"), "B");

        try
        {
            await using var s = new ServerTestHarness(cfg =>
            {
                cfg.VirtualDirectories.Clear();
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig { VirtualPath = "/docs", PhysicalPath = dirA });
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig { VirtualPath = "/docs2", PhysicalPath = dirB });
            });

            using var client = s.CreateClient();
            var a = await client.GetFromJsonAsync<ListResponse>("/.httpfs-api/list?dir=" + Uri.EscapeDataString("/docs") + "&path=");
            Assert.Contains(a!.Entries!, e => e.Name == "fromA.txt");
            Assert.DoesNotContain(a.Entries!, e => e.Name == "fromB.txt");

            var b = await client.GetFromJsonAsync<ListResponse>("/.httpfs-api/list?dir=" + Uri.EscapeDataString("/docs2") + "&path=");
            Assert.Contains(b!.Entries!, e => e.Name == "fromB.txt");
            Assert.DoesNotContain(b.Entries!, e => e.Name == "fromA.txt");

            // 无根目录虚拟目录时,"/" 落地页由 /state 列出所有可访问虚拟目录
            var state = await client.GetFromJsonAsync<StateResponse>("/.httpfs-api/state");
            Assert.Contains(state!.Vdirs!, v => v.Path == "/docs");
            Assert.Contains(state.Vdirs!, v => v.Path == "/docs2");
        }
        finally
        {
            Directory.Delete(dirA, true);
            Directory.Delete(dirB, true);
        }
    }

    [Fact]
    public async Task Root_NoRootVdir_ShowsLandingPage()
    {
        var dirA = Path.Combine(Path.GetTempPath(), "httpfs-la-" + Guid.NewGuid().ToString("N"));
        var dirB = Path.Combine(Path.GetTempPath(), "httpfs-lb-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);

        try
        {
            await using var s = new ServerTestHarness(cfg =>
            {
                cfg.VirtualDirectories.Clear();
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig { VirtualPath = "/docs", PhysicalPath = dirA });
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig { VirtualPath = "/docs2", PhysicalPath = dirB });
            });

            using var client = s.CreateClient();
            var resp = await client.GetAsync("/");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.StartsWith("text/html", resp.Content.Headers.ContentType!.ToString());
            var html = await resp.Content.ReadAsStringAsync();
            Assert.Contains("id=\"app\"", html);   // 落地页同样返回 SPA 壳

            // 可访问目录由 /state JSON 提供(含 href 与物理路径)
            var state = await client.GetFromJsonAsync<StateResponse>("/.httpfs-api/state");
            Assert.Contains(state!.Vdirs!, v => v.Path == "/docs" && v.Href == "/docs/");
            Assert.Contains(state.Vdirs!, v => v.Path == "/docs2" && v.Href == "/docs2/");
            Assert.Contains(state.Vdirs!, v => v.PhysicalPath == dirA);
        }
        finally
        {
            Directory.Delete(dirA, true);
            Directory.Delete(dirB, true);
        }
    }

    [Fact]
    public async Task Root_NoEnabledVdirs_Returns404()
    {
        await using var s = new ServerTestHarness(cfg => cfg.VirtualDirectories.Clear());
        using var client = s.CreateClient();

        var resp = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    // ---------- 落地页 / 目录页:身份与权限过滤(经 /state、/list JSON) ----------

    [Fact]
    public async Task LandingPage_Anonymous_HidesProtectedDirectories()
    {
        var pub = TempDir();
        var priv = TempDir();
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

            using var client = s.CreateClient();
            var state = await client.GetFromJsonAsync<StateResponse>("/.httpfs-api/state");
            Assert.False(state!.Authenticated);
            Assert.Contains(state.Vdirs!, v => v.Path == "/public");
            Assert.DoesNotContain(state.Vdirs!, v => v.Path!.StartsWith("/private"));  // 受保护目录不列出
            Assert.DoesNotContain(state.Vdirs!, v => v.PhysicalPath == priv);          // 物理路径不泄露
        }
        finally
        {
            Directory.Delete(pub, true);
            Directory.Delete(priv, true);
        }
    }

    [Fact]
    public async Task LandingPage_AfterGlobalLogin_ShowsProtectedDirectories()
    {
        var pub = TempDir();
        var priv = TempDir();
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

            using var client = await LoginAsync(s, "admin", "secret");
            var state = await client.GetFromJsonAsync<StateResponse>("/.httpfs-api/state");
            Assert.True(state!.Authenticated);
            Assert.Contains(state.Vdirs!, v => v.Path == "/public");
            Assert.Contains(state.Vdirs!, v => v.Path == "/private");   // 登录后可见
        }
        finally
        {
            Directory.Delete(pub, true);
            Directory.Delete(priv, true);
        }
    }

    [Fact]
    public async Task LandingPage_AllProtected_AnonymousShowsEmptyAndLogin()
    {
        var dir = TempDir();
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
                    VirtualPath = "/docs",
                    PhysicalPath = dir,
                    AuthMode = AuthMode.Inherit,
                });
            });

            using var client = s.CreateClient();
            var state = await client.GetFromJsonAsync<StateResponse>("/.httpfs-api/state");
            Assert.False(state!.Authenticated);
            Assert.Empty(state.Vdirs!);   // 无可访问目录 → 前端渲染空提示 + 登录入口
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task LandingPage_AllAnonymous_ShowsLoginButton()
    {
        var dirA = TempDir();
        var dirB = TempDir();
        try
        {
            await using var s = new ServerTestHarness(cfg =>
            {
                cfg.VirtualDirectories.Clear();
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig { VirtualPath = "/docs", PhysicalPath = dirA, AuthMode = AuthMode.Anonymous });
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig { VirtualPath = "/docs2", PhysicalPath = dirB, AuthMode = AuthMode.Anonymous });
            });

            using var client = s.CreateClient();
            var state = await client.GetFromJsonAsync<StateResponse>("/.httpfs-api/state");
            Assert.False(state!.Authenticated);
            Assert.Contains(state.Vdirs!, v => v.Path == "/docs");
            Assert.Contains(state.Vdirs!, v => v.Path == "/docs2");
        }
        finally
        {
            Directory.Delete(dirA, true);
            Directory.Delete(dirB, true);
        }
    }

    [Fact]
    public async Task DirectoryListPage_Anonymous_ShowsLoginButton()
    {
        await using var s = new ServerTestHarness();   // 根 vdir,匿名可访问
        using var client = s.CreateClient();
        var state = await client.GetFromJsonAsync<StateResponse>("/.httpfs-api/state");
        Assert.False(state!.Authenticated);
    }

    [Fact]
    public async Task DirectoryListPage_AfterLogin_ShowsLogoutLink()
    {
        var dir = TempDir();
        try
        {
            await using var s = new ServerTestHarness(cfg =>
            {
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

            using var client = await LoginAsync(s, "bob", "pw");
            var state = await client.GetFromJsonAsync<StateResponse>("/.httpfs-api/state");
            Assert.True(state!.Authenticated);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task Logout_WithReturn_RedirectsBack()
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

        var resp = await client.GetAsync("/logout?return=%2Fdocs%2F");
        Assert.Equal(HttpStatusCode.Found, resp.StatusCode);
        Assert.Equal("/docs/", resp.Headers.Location!.ToString());

        var evil = await client.GetAsync("/logout?return=https%3A%2F%2Fevil.example%2F");
        Assert.Equal(HttpStatusCode.Found, evil.StatusCode);
        Assert.Equal("/", evil.Headers.Location!.ToString());   // 外部 URL 回退根路径
    }

    // ---------- 当前用户与虚拟目录导航 ----------

    [Fact]
    public async Task LandingPage_AfterLogin_ShowsUsername()
    {
        var dir = TempDir();
        try
        {
            await using var s = new ServerTestHarness(cfg =>
            {
                cfg.GlobalAuth.Enabled = true;
                cfg.GlobalAuth.Username = "admin";
                cfg.GlobalAuth.Password = "secret";
                cfg.VirtualDirectories.Clear();
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig { VirtualPath = "/docs", PhysicalPath = dir });
            });

            using var client = await LoginAsync(s, "admin", "secret");
            var state = await client.GetFromJsonAsync<StateResponse>("/.httpfs-api/state");
            Assert.True(state!.Authenticated);
            Assert.Equal("admin", state.Username);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task DirectoryListPage_AfterCustomLogin_ShowsUsernameAndAccessibleList()
    {
        var rootDir = TempDir();
        var lin = TempDir();
        var chu = TempDir();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(rootDir, "root.txt"), "r");
            await File.WriteAllTextAsync(Path.Combine(lin, "lin.txt"), "l");

            await using var s = new ServerTestHarness(cfg =>
            {
                cfg.VirtualDirectories.Clear();
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig
                { VirtualPath = "/data", PhysicalPath = lin, AuthMode = AuthMode.Custom, Username = "dd", Password = "dd" });
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig
                { VirtualPath = "/", PhysicalPath = rootDir, AuthMode = AuthMode.Anonymous });
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig
                { VirtualPath = "/images", PhysicalPath = chu, AuthMode = AuthMode.Custom, Username = "qq", Password = "qq" });
            });

            using var client = await LoginAsync(s, "dd", "dd");
            var state = await client.GetFromJsonAsync<StateResponse>("/.httpfs-api/state");
            Assert.True(state!.Authenticated);
            Assert.Equal("dd", state.Username);

            var list = await client.GetFromJsonAsync<ListResponse>("/.httpfs-api/list?dir=" + Uri.EscapeDataString("/") + "&path=");
            Assert.Contains(list!.Entries!, e => e.Name == "root.txt");                    // 根目录文件
            Assert.Contains(list.Vdirs!, v => v.Path == "/data");                          // dd 可访问目录
            Assert.DoesNotContain(list.Vdirs!, v => v.Path == "/");                         // 当前目录(根)排除
            Assert.DoesNotContain(list.Vdirs!, v => v.Path == "/images");              // qq 的目录不出现
        }
        finally
        {
            Directory.Delete(rootDir, true);
            Directory.Delete(lin, true);
            Directory.Delete(chu, true);
        }
    }

    [Fact]
    public async Task DirectoryListPage_VdirList_OnRootAndSubVdir()
    {
        var rootDir = TempDir();
        var lin = TempDir();
        try
        {
            await using var s = new ServerTestHarness(cfg =>
            {
                cfg.VirtualDirectories.Clear();
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig
                { VirtualPath = "/data", PhysicalPath = lin, AuthMode = AuthMode.Custom, Username = "dd", Password = "dd" });
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig
                { VirtualPath = "/", PhysicalPath = rootDir, AuthMode = AuthMode.Anonymous });
            });

            using var client = await LoginAsync(s, "dd", "dd");

            var rootList = await client.GetFromJsonAsync<ListResponse>("/.httpfs-api/list?dir=" + Uri.EscapeDataString("/") + "&path=");
            Assert.Contains(rootList!.Vdirs!, v => v.Path == "/data");                     // 根页携带 /data vdir
            Assert.DoesNotContain(rootList.Vdirs!, v => v.Path == "/");                     // 根目录(当前)排除

            var linList = await client.GetFromJsonAsync<ListResponse>("/.httpfs-api/list?dir=" + Uri.EscapeDataString("/data") + "&path=");
            Assert.Contains(linList!.Vdirs!, v => v.Path == "/");                           // data 目录页携带根 vdir
            Assert.DoesNotContain(linList.Vdirs!, v => v.Path == "/data");                   // 当前目录(/data)排除
        }
        finally
        {
            Directory.Delete(rootDir, true);
            Directory.Delete(lin, true);
        }
    }

    [Fact]
    public async Task DirectoryListPage_Anonymous_DoesNotShowUsername()
    {
        await using var s = new ServerTestHarness();   // 默认根 vdir 匿名
        using var client = s.CreateClient();
        var state = await client.GetFromJsonAsync<StateResponse>("/.httpfs-api/state");
        Assert.False(state!.Authenticated);
        Assert.Null(state.Username);
    }

    [Fact]
    public async Task DirectoryListPage_SingleAccessibleVdir_HidesList()
    {
        await using var s = new ServerTestHarness();   // 仅根 vdir
        using var client = s.CreateClient();
        var list = await client.GetFromJsonAsync<ListResponse>("/.httpfs-api/list?dir=%2F&path=");
        Assert.Empty(list!.Vdirs!);   // 仅当前目录可访问 → 排除后为空,前端不渲染 vdir 行
    }

    [Fact]
    public async Task DirectoryListPage_Username_IsHtmlEncoded()
    {
        var dir = TempDir();
        try
        {
            var evil = "dd<script>";
            await using var s = new ServerTestHarness(cfg =>
            {
                cfg.VirtualDirectories.Clear();
                cfg.VirtualDirectories.Add(new VirtualDirectoryConfig
                { VirtualPath = "/", PhysicalPath = dir, AuthMode = AuthMode.Custom, Username = evil, Password = "pw" });
            });

            using var client = await LoginAsync(s, evil, "pw");
            // 语义转移:服务端 JSON 返回原始串,HTML 转义由前端 esc() 负责
            var state = await client.GetFromJsonAsync<StateResponse>("/.httpfs-api/state");
            Assert.Equal("dd<script>", state!.Username);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    // ---------- 静态前端资源 ----------

    [Fact]
    public async Task WebStatic_AppJs_ServedBeforeAuth()
    {
        await using var s = new ServerTestHarness();
        using var client = s.CreateClient();
        var js = await client.GetStringAsync("/web/app.js");
        Assert.Contains("appMain", js);
        var strings = await client.GetStringAsync("/web/strings.json");
        Assert.Contains("zh-Hans", strings);

        // /web/* 保留前缀:未命中的资源走 404,不落入虚拟目录
        var miss = await client.GetAsync("/web/nonexistent.js");
        Assert.Equal(HttpStatusCode.NotFound, miss.StatusCode);
    }

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "httpfs-landing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static async Task<HttpClient> LoginAsync(ServerTestHarness s, string user, string pass)
    {
        var client = s.CreateClientNoRedirect();
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = user,
            ["password"] = pass,
        });
        var resp = await client.PostAsync("/login", form);
        Assert.Equal(HttpStatusCode.Found, resp.StatusCode);
        return client;  // 会话 cookie 由 handler 自动存储
    }

    // ---------- JSON 响应模型(供 GetFromJsonAsync 反序列化) ----------

    private sealed class StateResponse
    {
        public string? Language { get; set; }
        public bool Authenticated { get; set; }
        public string? Username { get; set; }
        public VdirInfo[]? Vdirs { get; set; }
        public CurrentInfo? Current { get; set; }
    }

    private sealed class ListResponse
    {
        public string? VirtualPath { get; set; }
        public string? Sub { get; set; }
        public VdirInfo[]? Vdirs { get; set; }
        public EntryInfo[]? Entries { get; set; }
    }

    private sealed class VdirInfo
    {
        public string? Path { get; set; }
        public string? Href { get; set; }
        public string? PhysicalPath { get; set; }
    }

    private sealed class EntryInfo
    {
        public string? Name { get; set; }
        public bool Directory { get; set; }
    }

    private sealed class CurrentInfo
    {
        public string? VirtualPath { get; set; }
        public string? Sub { get; set; }
    }
}
