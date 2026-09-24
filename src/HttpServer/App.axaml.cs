using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using HttpServer.Services;
using HttpServer.Views;

namespace HttpServer;

public partial class App : Application
{
    private AppServices? _services;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // 关窗隐藏到托盘,只有托盘"退出"才真正结束进程
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _services = new AppServices();
            var mainWindow = new MainWindow { DataContext = _services.Main };
            mainWindow.AttachServices(_services);
            _services.Dialogs.AttachOwner(mainWindow);
            _services.Dialogs.Loc = _services.Loc;
            _services.MainWindow = mainWindow;
            desktop.MainWindow = mainWindow;
            desktop.Exit += OnExit;

            SetupTray(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void SetupTray(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var loc = _services!.Loc;
        using var iconStream = AssetLoader.Open(new Uri("avares://HttpServer/Assets/tray.png"));
        var tray = new TrayIcon
        {
            Icon = new WindowIcon(iconStream),
            ToolTipText = loc["AppTitle"],
            Menu = BuildTrayMenu(desktop),
            IsVisible = true,
        };
        TrayIcon.SetIcons(this, [tray]);
    }

    private void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        // 进程退出前阻塞式停止服务并保存配置,确保端口及时释放
        if (_services is not null)
        {
            _services.ShutdownAsync().GetAwaiter().GetResult();
        }
    }

    private NativeMenu BuildTrayMenu(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var loc = _services!.Loc;

        var show = new NativeMenuItem(loc["TrayShow"]);
        show.Click += (_, _) =>
        {
            if (_services.MainWindow is { } w)
            {
                w.Show();
                w.Activate();
            }
        };

        var start = new NativeMenuItem(loc["TrayStart"]);
        start.Click += async (_, _) =>
        {
            try { await _services.Server.StartAsync(); }
            catch (Exception ex) { await _services.Dialogs.ShowMessageAsync(loc["ServerStartFailed"], ex.Message); }
        };

        var stop = new NativeMenuItem(loc["TrayStop"]);
        stop.Click += async (_, _) =>
        {
            try { await _services.Server.StopAsync(); }
            catch { /* 忽略 */ }
        };

        var exit = new NativeMenuItem(loc["TrayExit"]);
        exit.Click += (_, _) => desktop.Shutdown();

        var menu = new NativeMenu();
        menu.Items.Add(show);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(start);
        menu.Items.Add(stop);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exit);
        return menu;
    }
}
