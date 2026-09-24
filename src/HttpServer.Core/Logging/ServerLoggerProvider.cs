using Microsoft.Extensions.Logging;

namespace HttpServer.Core.Logging;

/// <summary>把 ASP.NET Core 日志转发给回调(供 UI 显示),不落盘。</summary>
public sealed class ServerLoggerProvider : ILoggerProvider
{
    private readonly Action<LogEntry> _sink;

    public ServerLoggerProvider(Action<LogEntry> sink) => _sink = sink;

    public ILogger CreateLogger(string categoryName) => new ServerLogger(_sink);

    public void Dispose() { }

    private sealed class ServerLogger(Action<LogEntry> sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(
            Microsoft.Extensions.Logging.LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            if (exception is not null) message += " — " + exception.Message;
            sink(new LogEntry(DateTimeOffset.Now, Map(logLevel), message));
        }

        private static Severity Map(Microsoft.Extensions.Logging.LogLevel level) => level switch
        {
            Microsoft.Extensions.Logging.LogLevel.Critical => Severity.Critical,
            Microsoft.Extensions.Logging.LogLevel.Error => Severity.Error,
            Microsoft.Extensions.Logging.LogLevel.Warning => Severity.Warning,
            Microsoft.Extensions.Logging.LogLevel.Debug => Severity.Debug,
            Microsoft.Extensions.Logging.LogLevel.Trace => Severity.Debug,
            _ => Severity.Info,
        };
    }
}
