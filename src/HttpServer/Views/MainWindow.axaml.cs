using System.ComponentModel;
using Avalonia.Controls;
using HttpServer.Services;

namespace HttpServer.Views;

public partial class MainWindow : Window
{
    private AppServices? _services;

    public MainWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
    }

    /// <summary>由 App 注入组合根;用于关闭时判断是否隐藏到托盘。</summary>
    public void AttachServices(AppServices services)
    {
        _services = services;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        // 非显式退出时,点 X 只隐藏到托盘,服务继续运行
        if (_services is not null && !_services.IsShuttingDown)
        {
            e.Cancel = true;
            Hide();
        }
    }
}
