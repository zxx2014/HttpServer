using CommunityToolkit.Mvvm.ComponentModel;
using HttpServer.Core.Configuration;
using HttpServer.Localization;

namespace HttpServer.ViewModels;

/// <summary>添加 / 编辑虚拟目录对话框。</summary>
public partial class VirtualDirectoryDialogViewModel : ObservableObject
{
    private readonly Localizer _loc;

    [ObservableProperty] private string _virtualPath;
    [ObservableProperty] private string _physicalPath;
    [ObservableProperty] private AuthOption? _selectedAuth;
    [ObservableProperty] private string _username = "";
    [ObservableProperty] private string _password = "";

    public IReadOnlyList<AuthOption> AuthOptions { get; }

    public Localizer Loc => _loc;

    public bool IsEdit { get; }

    /// <summary>选择了"自定义账号"时显示用户名/密码输入。</summary>
    public bool IsCustomAuth => SelectedAuth?.Mode == AuthMode.Custom;

    partial void OnSelectedAuthChanged(AuthOption? value) => OnPropertyChanged(nameof(IsCustomAuth));

    public VirtualDirectoryDialogViewModel(Localizer loc, VirtualDirectoryConfig? existing = null)
    {
        _loc = loc;
        IsEdit = existing is not null;
        AuthOptions =
        [
            new(AuthMode.Inherit, loc["AuthInherit"]),
            new(AuthMode.Anonymous, loc["AuthAnonymous"]),
            new(AuthMode.Custom, loc["AuthCustom"]),
        ];

        if (existing is null)
        {
            VirtualPath = "/";
            PhysicalPath = "";
            SelectedAuth = AuthOptions[0];
        }
        else
        {
            VirtualPath = existing.VirtualPath;
            PhysicalPath = existing.PhysicalPath;
            SelectedAuth = AuthOptions.FirstOrDefault(o => o.Mode == existing.AuthMode) ?? AuthOptions[0];
            Username = existing.Username ?? "";
            Password = existing.Password ?? "";
        }
    }

    /// <summary>把表单值写回配置对象。</summary>
    public void ApplyTo(VirtualDirectoryConfig config)
    {
        config.VirtualPath = ServerConfig.NormalizeVirtualPath(VirtualPath);
        config.PhysicalPath = PhysicalPath;
        config.AuthMode = SelectedAuth?.Mode ?? AuthMode.Inherit;
        config.Username = config.AuthMode == AuthMode.Custom ? Username : null;
        config.Password = config.AuthMode == AuthMode.Custom ? Password : null;
    }
}
