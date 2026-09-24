using HttpServer.Core.Configuration;
using HttpServer.Core.Localization;

namespace HttpServer.Core.Tests;

public class ConfigStoreTests : IDisposable
{
    private readonly string _dir;
    private readonly ConfigStore _store;

    public ConfigStoreTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "httpfs-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _store = new ConfigStore(Path.Combine(_dir, "config.json"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        var cfg = _store.Load();
        Assert.Equal(8080, cfg.Port);
        Assert.Equal(BindMode.Localhost, cfg.Bind);
        Assert.Equal(AppLanguages.SimplifiedChinese, cfg.Language);
        Assert.False(cfg.GlobalAuth.Enabled);
        Assert.Empty(cfg.VirtualDirectories);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var cfg = _store.Load();
        cfg.Port = 0;
        cfg.Bind = BindMode.Lan;
        cfg.Language = AppLanguages.English;
        cfg.GlobalAuth.Enabled = true;
        cfg.GlobalAuth.Username = "admin";
        cfg.GlobalAuth.Password = "secret";
        cfg.VirtualDirectories.Add(new VirtualDirectoryConfig
        {
            VirtualPath = "docs",
            PhysicalPath = @"C:\data\docs",
            AuthMode = AuthMode.Custom,
            Username = "u",
            Password = "p",
        });

        _store.Save(cfg);

        var loaded = _store.Load();
        Assert.Equal(0, loaded.Port);
        Assert.Equal(BindMode.Lan, loaded.Bind);
        Assert.Equal(AppLanguages.English, loaded.Language);
        Assert.True(loaded.GlobalAuth.Enabled);
        Assert.Equal("admin", loaded.GlobalAuth.Username);
        Assert.Equal("secret", loaded.GlobalAuth.Password);
        var vd = Assert.Single(loaded.VirtualDirectories);
        Assert.Equal("/docs", vd.VirtualPath);          // 规范化:补前导斜杠
        Assert.Equal(AuthMode.Custom, vd.AuthMode);
        Assert.Equal("u", vd.Username);
    }

    [Fact]
    public void Load_CorruptedJson_FallsBackToDefaults()
    {
        File.WriteAllText(_store.ConfigPath, "{ this is not valid json {{{");
        var cfg = _store.Load();
        Assert.Equal(8080, cfg.Port);
    }

    [Fact]
    public void Normalize_PortOutOfRange_ResetsToDefault()
    {
        var cfg = new ServerConfig { Port = 99999, Language = "xx", MaxUploadBytes = -5 };
        cfg.Normalize();
        Assert.Equal(8080, cfg.Port);
        Assert.Equal(AppLanguages.SimplifiedChinese, cfg.Language);
        Assert.Null(cfg.MaxUploadBytes);
    }

    [Theory]
    [InlineData("/", "/")]
    [InlineData("/docs/", "/docs")]
    [InlineData("docs", "/docs")]
    [InlineData("/a/b/c/", "/a/b/c")]
    [InlineData("", "/")]
    [InlineData(null, "/")]
    [InlineData("/docs\\sub", "/docs/sub")]
    public void NormalizeVirtualPath_VariousInputs(string? input, string expected)
    {
        Assert.Equal(expected, ServerConfig.NormalizeVirtualPath(input));
    }

    [Fact]
    public void Save_WritesCamelCaseIndentedJson()
    {
        var cfg = _store.Load();
        _store.Save(cfg);
        var json = File.ReadAllText(_store.ConfigPath);
        Assert.Contains("\"port\"", json);
        Assert.Contains("\"virtualDirectories\"", json);
    }

    [Fact]
    public void AuthMode_SerializesAsString()
    {
        var cfg = new ServerConfig();
        cfg.VirtualDirectories.Add(new VirtualDirectoryConfig { AuthMode = AuthMode.Custom });
        _store.Save(cfg);
        var json = File.ReadAllText(_store.ConfigPath);
        Assert.Contains("\"Custom\"", json);
    }
}
