using Avalonia.Controls;
using HttpServer.Core.Configuration;
using HttpServer.Core.Http;
using HttpServer.Core.Storage;
using HttpServer.Localization;
using HttpServer.ViewModels;

namespace HttpServer.Services;

/// <summary>组合根:加载配置 → 建立 Localizer → 构造服务与主 VM,并负责退出时的收尾。</summary>
public sealed class AppServices
{
    public ConfigStore Store { get; }

    public ServerConfig Config { get; }

    public Localizer Loc { get; }

    public DialogService Dialogs { get; } = new();

    public EmbeddedServer Server { get; }

    public MainViewModel Main { get; }

    /// <summary>主窗口引用,供托盘显示/隐藏与对话框 Owner。</summary>
    public Window? MainWindow { get; set; }

    public bool IsShuttingDown { get; set; }

    public AppServices()
        : this(null)
    {
    }

    public AppServices(string? configPath)
    {
        // 显式路径 = 测试/外部注入,直接按该路径读写,不做迁移;
        // 默认路径 = 先把 exe 旁旧 config.json 迁移到应用数据目录,再按新路径读写。
        Store = configPath is not null ? new ConfigStore(configPath) : new ConfigStore(ConfigLocator.ResolveAndMigrate());
        Config = Store.Load();
        Loc = new Localizer();
        Loc.SetCulture(Config.Language);
        Main = new MainViewModel(this);
        Server = new EmbeddedServer(Config, Main);
    }

    /// <summary>退出时停止服务并保存配置。</summary>
    public async Task ShutdownAsync()
    {
        IsShuttingDown = true;
        try
        {
            await Server.StopAsync();
        }
        finally
        {
            Store.Save(Config);
        }
    }
}
