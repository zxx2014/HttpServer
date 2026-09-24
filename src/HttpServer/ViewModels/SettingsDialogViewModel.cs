using CommunityToolkit.Mvvm.ComponentModel;
using HttpServer.Core.Configuration;
using HttpServer.Core.Localization;
using HttpServer.Localization;

namespace HttpServer.ViewModels;

/// <summary>全局设置对话框:端口 / 监听地址 / 语言 / 全局认证 / 上传与管理开关。</summary>
public partial class SettingsDialogViewModel : ObservableObject
{
    private readonly Localizer _loc;

    [ObservableProperty] private string _portText;
    [ObservableProperty] private BindOption? _selectedBind;
    [ObservableProperty] private LanguageItem? _selectedLanguage;
    [ObservableProperty] private bool _globalAuthEnabled;
    [ObservableProperty] private string _username = "";
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private string _maxUploadText;
    [ObservableProperty] private bool _hideDotFiles;
    [ObservableProperty] private bool _allowUpload;
    [ObservableProperty] private bool _allowDelete;
    [ObservableProperty] private bool _allowRename;
    [ObservableProperty] private string _errorText = "";

    public IReadOnlyList<LanguageItem> Languages { get; }

    public IReadOnlyList<BindOption> BindOptions { get; }

    public Localizer Loc => _loc;

    public bool HasError => !string.IsNullOrEmpty(ErrorText);

    partial void OnErrorTextChanged(string value) => OnPropertyChanged(nameof(HasError));

    public SettingsDialogViewModel(Localizer loc, ServerConfig config)
    {
        _loc = loc;
        Languages = AppLanguages.Supported
            .Select(c => new LanguageItem(c, Localizer.LanguageDisplay(c)))
            .ToArray();
        BindOptions = [new BindOption(false, loc["BindLocalhost"]), new BindOption(true, loc["BindLan"])];
        _portText = config.Port.ToString();
        _selectedBind = config.Bind == BindMode.Lan ? BindOptions[1] : BindOptions[0];
        _selectedLanguage = Languages.FirstOrDefault(l => l.Code == config.Language) ?? Languages[0];
        _globalAuthEnabled = config.GlobalAuth.Enabled;
        _username = config.GlobalAuth.Username;
        _password = config.GlobalAuth.Password;
        _maxUploadText = config.MaxUploadBytes is { } b ? (b / (1024 * 1024)).ToString() : "0";
        _hideDotFiles = config.HideDotFiles;
        _allowUpload = config.AllowUpload;
        _allowDelete = config.AllowDelete;
        _allowRename = config.AllowRename;
    }

    /// <summary>校验表单;失败时置 ErrorText 并返回 false。</summary>
    public bool Validate(out int port, out long? maxUploadBytes)
    {
        port = 0;
        maxUploadBytes = null;

        if (!int.TryParse(PortText, out var p) || p is < 0 or > 65535)
        {
            ErrorText = Loc["InvalidPort"];
            return false;
        }
        port = p;

        if (!long.TryParse(MaxUploadText, out var mb) || mb < 0)
        {
            ErrorText = Loc["InvalidUpload"];
            return false;
        }
        maxUploadBytes = mb == 0 ? null : mb * 1024 * 1024;

        ErrorText = "";
        return true;
    }

    public void ApplyTo(ServerConfig config, int port, long? maxUploadBytes)
    {
        config.Port = port;
        config.Bind = SelectedBind?.IsLan == true ? BindMode.Lan : BindMode.Localhost;
        config.Language = SelectedLanguage?.Code ?? AppLanguages.SimplifiedChinese;
        config.GlobalAuth.Enabled = GlobalAuthEnabled;
        config.GlobalAuth.Username = Username;
        config.GlobalAuth.Password = Password;
        config.MaxUploadBytes = maxUploadBytes;
        config.HideDotFiles = HideDotFiles;
        config.AllowUpload = AllowUpload;
        config.AllowDelete = AllowDelete;
        config.AllowRename = AllowRename;
    }
}
