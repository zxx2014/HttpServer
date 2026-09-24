using System.ComponentModel;
using System.Globalization;
using System.Resources;
using HttpServer.Core.Localization;

namespace HttpServer.Localization;

/// <summary>
/// 界面多语言:包装 resx 的 ResourceManager,提供索引器绑定(<c>{Binding Loc[Key]}</c>)。
/// 切换语言时抛 PropertyChanged("Item[]") 并触发 CultureChanged 事件,绑定即时刷新。
/// </summary>
public sealed class Localizer : INotifyPropertyChanged
{
    public const string ResourceBaseName = "HttpServer.Localization.Resources.AppResources";

    private readonly ResourceManager _resources = new(ResourceBaseName, typeof(Localizer).Assembly);

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>语言切换后,VM/View 借此刷新派生文案。</summary>
    public event Action? CultureChanged;

    public string this[string key] => _resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;

    public string Get(string key) => this[key];

    public void SetCulture(string code)
    {
        if (string.IsNullOrEmpty(code)) return;
        CultureInfo.CurrentCulture = new CultureInfo(code);
        CultureInfo.CurrentUICulture = new CultureInfo(code);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        CultureChanged?.Invoke();
    }

    public static string LanguageDisplay(string code) => code switch
    {
        AppLanguages.SimplifiedChinese => "简体中文",
        AppLanguages.TraditionalChinese => "繁體中文",
        AppLanguages.English => "English",
        _ => code,
    };
}
