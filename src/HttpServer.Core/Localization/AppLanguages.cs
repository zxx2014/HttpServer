namespace HttpServer.Core.Localization;

/// <summary>支持的界面语言代码(与 config.Language 一致)。</summary>
public static class AppLanguages
{
    public const string SimplifiedChinese = "zh-Hans";
    public const string TraditionalChinese = "zh-Hant";
    public const string English = "en";

    public static readonly string[] Supported = [SimplifiedChinese, TraditionalChinese, English];

    public static bool IsSupported(string code) => Supported.Contains(code);
}
