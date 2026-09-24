using Avalonia;
using Avalonia.Headless;

namespace HttpServer.Core.Tests.Headless;

/// <summary>Avalonia 无头测试入口:使用真实 App(加载 Fluent + DataGrid 主题)。</summary>
public class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<HttpServer.App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
