using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HttpServer.Core.Configuration;
using HttpServer.Core.Events;
using HttpServer.Core.Logging;
using HttpServer.Localization;
using HttpServer.Services;

namespace HttpServer.ViewModels;

/// <summary>主窗口视图模型:服务状态机、虚拟目录管理、日志,以及各命令。</summary>
public partial class MainViewModel : ObservableObject, IServerEventSink
{
    private const int MaxLogs = 2000;

    private readonly AppServices _services;

    public ObservableCollection<VirtualDirectoryItem> VirtualDirectories { get; } = [];

    public ObservableCollection<LogEntryItem> Logs { get; } = [];

    public Localizer Loc => _services.Loc;

    [ObservableProperty]
    private ServerStatus _currentStatus;

    [ObservableProperty]
    private string _url = "";

    [ObservableProperty]
    private VirtualDirectoryItem? _selectedVirtualDirectory;

    public bool IsRunning => CurrentStatus == ServerStatus.Running;

    public bool CanStart => CurrentStatus == ServerStatus.Stopped;

    public bool CanStop => CurrentStatus is not ServerStatus.Stopped;

    /// <summary>本地化的状态文案,随语言与状态刷新。</summary>
    public string StatusText => Loc[CurrentStatus switch
    {
        ServerStatus.Running => "StatusRunning",
        ServerStatus.Starting => "StatusStarting",
        ServerStatus.Stopping => "StatusStopping",
        _ => "StatusStopped",
    }];

    public MainViewModel(AppServices services)
    {
        _services = services;
        _services.Loc.CultureChanged += OnCultureChanged;
        ReloadVirtualDirectories();
    }

    private void OnCultureChanged()
    {
        OnPropertyChanged((string?)null);
        foreach (var item in VirtualDirectories) item.Refresh();
    }

    public void OnStatusChanged(ServerStatus status)
    {
        Dispatcher.UIThread.Post(() =>
        {
            CurrentStatus = status;
            OnPropertyChanged(nameof(IsRunning));
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(CanStop));
            OnPropertyChanged(nameof(StatusText));
            Url = status == ServerStatus.Running ? BuildUrl() : "";
        });
    }

    public void OnLog(LogEntry entry)
    {
        Dispatcher.UIThread.Post(() =>
        {
            Logs.Add(new LogEntryItem(entry));
            while (Logs.Count > MaxLogs) Logs.RemoveAt(0);
        });
    }

    private void ReloadVirtualDirectories()
    {
        VirtualDirectories.Clear();
        foreach (var vd in _services.Config.VirtualDirectories)
            VirtualDirectories.Add(new VirtualDirectoryItem(vd, Loc));
    }

    private string BuildUrl()
    {
        var host = _services.Config.Bind == BindMode.Lan ? GetLanAddress() : "localhost";
        return $"http://{host}:{_services.Server.ActualPort}";
    }

    private static string GetLanAddress()
    {
        try
        {
            foreach (var ip in Dns.GetHostAddresses(Dns.GetHostName()))
                if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                    return ip.ToString();
        }
        catch
        {
            // 忽略,回退 localhost
        }
        return "localhost";
    }

    [RelayCommand]
    private async Task StartServerAsync()
    {
        if (CurrentStatus != ServerStatus.Stopped) return;
        try
        {
            await _services.Server.StartAsync();
        }
        catch (Exception ex)
        {
            OnLog(new LogEntry(DateTimeOffset.Now, Severity.Error, ex.Message));
            await _services.Dialogs.ShowMessageAsync(Loc["ServerStartFailed"], ex.Message);
        }
    }

    [RelayCommand]
    private async Task StopServerAsync()
    {
        if (CurrentStatus == ServerStatus.Stopped) return;
        try
        {
            await _services.Server.StopAsync();
        }
        catch (Exception ex)
        {
            OnLog(new LogEntry(DateTimeOffset.Now, Severity.Error, ex.Message));
        }
    }

    [RelayCommand]
    private async Task AddVirtualDirectoryAsync()
    {
        var vm = new VirtualDirectoryDialogViewModel(Loc);
        if (!await _services.Dialogs.ShowVirtualDirectoryDialogAsync(vm)) return;
        if (string.IsNullOrWhiteSpace(vm.PhysicalPath)) return;

        var cfg = new VirtualDirectoryConfig();
        vm.ApplyTo(cfg);
        ServerConfig.NormalizeVirtualDirectory(cfg);

        _services.Config.VirtualDirectories.Add(cfg);
        VirtualDirectories.Add(new VirtualDirectoryItem(cfg, Loc));
        _services.Store.Save(_services.Config);
    }

    [RelayCommand]
    private async Task EditVirtualDirectoryAsync(VirtualDirectoryItem? item)
    {
        if (item is null) return;

        var vm = new VirtualDirectoryDialogViewModel(Loc, item.Config);
        if (!await _services.Dialogs.ShowVirtualDirectoryDialogAsync(vm)) return;

        vm.ApplyTo(item.Config);
        ServerConfig.NormalizeVirtualDirectory(item.Config);
        item.Refresh();
        _services.Store.Save(_services.Config);
    }

    [RelayCommand]
    private async Task DeleteVirtualDirectoryAsync(VirtualDirectoryItem? item)
    {
        if (item is null) return;
        if (!await _services.Dialogs.ConfirmAsync(Loc["AppTitle"], Loc["ConfirmDeleteVirtualDir"])) return;

        _services.Config.VirtualDirectories.Remove(item.Config);
        VirtualDirectories.Remove(item);
        _services.Store.Save(_services.Config);
    }

    [RelayCommand]
    private async Task OpenSettingsAsync()
    {
        var oldPort = _services.Config.Port;
        var oldBind = _services.Config.Bind;
        var oldLanguage = _services.Config.Language;

        var vm = new SettingsDialogViewModel(Loc, _services.Config);
        if (!await _services.Dialogs.ShowSettingsDialogAsync(vm)) return;
        if (!vm.Validate(out var port, out var maxUpload)) return;

        vm.ApplyTo(_services.Config, port, maxUpload);
        _services.Store.Save(_services.Config);

        if (_services.Config.Language != oldLanguage)
        {
            _services.Loc.SetCulture(_services.Config.Language);
        }

        if (CurrentStatus == ServerStatus.Running
            && (_services.Config.Port != oldPort || _services.Config.Bind != oldBind))
        {
            await _services.Dialogs.ShowMessageAsync(Loc["Settings"], Loc["NeedRestart"]);
        }
    }

    [RelayCommand]
    private void OpenBrowser()
    {
        if (string.IsNullOrEmpty(Url)) return;
        Process.Start(new ProcessStartInfo(Url) { UseShellExecute = true });
    }

    [RelayCommand]
    private async Task CopyUrlAsync()
    {
        if (string.IsNullOrEmpty(Url)) return;
        var clipboard = _services.Dialogs.Owner?.Clipboard;
        if (clipboard is not null) await clipboard.SetTextAsync(Url);
    }
}
