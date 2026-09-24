using System.ComponentModel;
using HttpServer.Core.Configuration;
using HttpServer.Localization;

namespace HttpServer.ViewModels;

/// <summary>DataGrid 中一行虚拟目录。包着配置对象,属性改动直接写回 config。</summary>
public sealed class VirtualDirectoryItem : INotifyPropertyChanged
{
    private readonly Localizer _loc;

    public VirtualDirectoryConfig Config { get; }

    public string VirtualPath => Config.VirtualPath;

    public string PhysicalPath => Config.PhysicalPath;

    public bool Enabled
    {
        get => Config.Enabled;
        set
        {
            if (Config.Enabled == value) return;
            Config.Enabled = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled)));
        }
    }

    public string AuthText => Config.AuthMode switch
    {
        AuthMode.Anonymous => _loc["AuthAnonymous"],
        AuthMode.Custom => _loc["AuthCustom"],
        _ => _loc["AuthInherit"],
    };

    public VirtualDirectoryItem(VirtualDirectoryConfig config, Localizer loc)
    {
        Config = config;
        _loc = loc;
    }

    /// <summary>语言切换后重新计算显示属性。</summary>
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

    public event PropertyChangedEventHandler? PropertyChanged;
}
