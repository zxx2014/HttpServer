namespace HttpServer.ViewModels;

/// <summary>设置界面里一种可选语言。</summary>
public sealed record LanguageItem(string Code, string Display);

/// <summary>虚拟目录对话框里一种认证方式。</summary>
public sealed record AuthOption(HttpServer.Core.Configuration.AuthMode Mode, string Display);

/// <summary>设置界面里一种监听地址。</summary>
public sealed record BindOption(bool IsLan, string Display);
