using HttpServer.Core.Configuration;
using HttpServer.Core.Localization;
using HttpServer.Core.Storage;

namespace HttpServer.Core.Tests;

/// <summary>
/// ConfigLocator 迁移状态机测试。全部使用临时目录注入,
/// 不触碰真实 %APPDATA%。
/// </summary>
public class ConfigLocatorTests : IDisposable
{
    private readonly string _legacyDir;
    private readonly string _appDataDir;
    private readonly string _root;

    public ConfigLocatorTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "httpfs-locator-tests-" + Guid.NewGuid().ToString("N"));
        _legacyDir = Path.Combine(_root, "legacy");
        _appDataDir = Path.Combine(_root, "appdata", "HttpServer"); // 故意多级且不存在,验证自动建目录
        Directory.CreateDirectory(_legacyDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string LegacyConfigPath => Path.Combine(_legacyDir, ConfigLocator.ConfigFileName);

    private string TargetConfigPath => Path.Combine(_appDataDir, ConfigLocator.ConfigFileName);

    private string WriteValidLegacyConfig()
    {
        var cfg = ServerConfig.CreateDefault();
        cfg.Port = 9001;
        var store = new ConfigStore(LegacyConfigPath);
        store.Save(cfg);
        return File.ReadAllText(LegacyConfigPath);
    }

    [Fact]
    public void Migrate_LegacyExistsTargetMissing_CopiesContentAndDeletesLegacy()
    {
        var legacyJson = WriteValidLegacyConfig();

        var resolved = ConfigLocator.ResolveAndMigrate(_legacyDir, _appDataDir);

        Assert.Equal(TargetConfigPath, resolved);
        Assert.True(File.Exists(TargetConfigPath));
        Assert.Equal(legacyJson, File.ReadAllText(TargetConfigPath)); // 内容一致
        Assert.False(File.Exists(LegacyConfigPath));                   // 旧文件已删

        var loaded = new ConfigStore(resolved).Load();
        Assert.Equal(9001, loaded.Port);
    }

    [Fact]
    public void Migrate_TargetExists_DoesNotOverwriteAndKeepsLegacy()
    {
        Directory.CreateDirectory(_appDataDir);
        File.WriteAllText(TargetConfigPath, "{\"port\":7000}");
        var legacyJson = WriteValidLegacyConfig();

        var resolved = ConfigLocator.ResolveAndMigrate(_legacyDir, _appDataDir);

        Assert.Equal("{\"port\":7000}", File.ReadAllText(TargetConfigPath)); // 不覆盖
        Assert.Equal(legacyJson, File.ReadAllText(LegacyConfigPath));        // 旧文件保留

        Assert.Equal(7000, new ConfigStore(resolved).Load().Port);
    }

    [Fact]
    public void Migrate_CorruptedLegacyJson_StartupDoesNotFailAndLoadFallsBackToDefaults()
    {
        File.WriteAllText(LegacyConfigPath, "{ this is not valid json {{{");

        var resolved = ConfigLocator.ResolveAndMigrate(_legacyDir, _appDataDir);

        var cfg = new ConfigStore(resolved).Load();
        Assert.Equal(8080, cfg.Port);
        Assert.Equal(BindMode.Localhost, cfg.Bind);
        Assert.Equal(AppLanguages.SimplifiedChinese, cfg.Language);
    }

    [Fact]
    public void Migrate_NoLegacyFile_ReturnsNewPathWithDefaults()
    {
        var resolved = ConfigLocator.ResolveAndMigrate(_legacyDir, _appDataDir);

        Assert.Equal(TargetConfigPath, resolved);
        Assert.False(File.Exists(TargetConfigPath)); // 无旧文件时不凭空生成
        var cfg = new ConfigStore(resolved).Load();
        Assert.Equal(8080, cfg.Port);
    }

    [Fact]
    public void ExplicitPath_DoesNotTriggerMigration()
    {
        var legacyJson = WriteValidLegacyConfig();
        var explicitPath = Path.Combine(_legacyDir, "custom.json");

        var store = new ConfigStore(explicitPath);
        store.Save(ServerConfig.CreateDefault());

        Assert.False(File.Exists(TargetConfigPath)); // 目标目录都未被创建
        Assert.Equal(legacyJson, File.ReadAllText(LegacyConfigPath)); // 旧文件原样保留
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Migrate_InvalidAppDataDir_FallsBackToLegacyPathInsteadOfRelativeCwdPath(string appDataDir)
    {
        var legacyJson = WriteValidLegacyConfig();

        var resolved = ConfigLocator.ResolveAndMigrate(_legacyDir, appDataDir);

        // 空白 appDataDir 不可靠:不得产生相对 CWD 的 "HttpServer\config.json",退回 legacy 路径
        Assert.Equal(LegacyConfigPath, resolved);
        Assert.True(File.Exists(LegacyConfigPath)); // source == target → 幂等 no-op,原样保留
        Assert.Equal(legacyJson, File.ReadAllText(LegacyConfigPath));
        Assert.False(Directory.Exists(Path.Combine(Directory.GetCurrentDirectory(), ConfigLocator.AppFolderName)));
    }
}
