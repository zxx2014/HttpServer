using Avalonia.Controls;
using Avalonia.Headless;
using HttpServer.Core.Configuration;
using HttpServer.Services;
using HttpServer.Views;

namespace HttpServer.Core.Tests.Headless;

/// <summary>通过 Avalonia 无头平台验证 UI 绑定(XAML → Localizer 索引器 → resx)。</summary>
public class UiBindingTests
{
    private static string NewConfigPath()
    {
        var dir = Path.Combine(Path.GetTempPath(), "httpfs-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "config.json");
    }

    [Fact]
    public void MainWindow_Title_BindsToLocalizedAppTitle()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        session.Dispatch(() =>
        {
            var services = new AppServices(NewConfigPath());
            var window = new MainWindow { DataContext = services.Main };
            window.Show();

            Assert.Equal("文件服务器", window.Title);
        }, CancellationToken.None);
    }

    [Fact]
    public void MainWindow_StatusText_ShowsStopped()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        session.Dispatch(() =>
        {
            var services = new AppServices(NewConfigPath());
            var window = new MainWindow { DataContext = services.Main };
            window.Show();

            var status = window.FindControl<TextBlock>("StatusTextBlock");
            Assert.NotNull(status);
            Assert.Equal("已停止", status!.Text);
        }, CancellationToken.None);
    }

    [Fact]
    public void MainWindow_SwitchCulture_UpdatesBindings()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        session.Dispatch(() =>
        {
            var services = new AppServices(NewConfigPath());
            var window = new MainWindow { DataContext = services.Main };
            window.Show();
            Assert.Equal("文件服务器", window.Title);

            services.Loc.SetCulture("en");

            Assert.Equal("File Server", window.Title);
            var status = window.FindControl<TextBlock>("StatusTextBlock");
            Assert.Equal("Stopped", status!.Text);
        }, CancellationToken.None);
    }

    [Fact]
    public void MainWindow_VirtualDirectoryGrid_HasLocalizedHeaders()
    {
        var path = NewConfigPath();
        var store = new ConfigStore(path);
        var cfg = store.Load();
        cfg.VirtualDirectories.Add(new VirtualDirectoryConfig
        {
            VirtualPath = "/docs",
            PhysicalPath = Path.GetTempPath(),
        });
        store.Save(cfg);

        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        session.Dispatch(() =>
        {
            var services = new AppServices(path);
            Assert.Single(services.Main.VirtualDirectories);

            var window = new MainWindow { DataContext = services.Main };
            window.Show();

            var grid = window.FindControl<DataGrid>("VdirGrid");
            Assert.NotNull(grid);
            Assert.Equal(4, grid!.Columns.Count);
            Assert.Equal("虚拟路径", grid.Columns[0].Header);
            Assert.Equal("物理路径", grid.Columns[1].Header);
            Assert.Equal("认证", grid.Columns[2].Header);
            Assert.Equal("启用", grid.Columns[3].Header);
        }, CancellationToken.None);
    }
}
