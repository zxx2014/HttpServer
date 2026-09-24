using HttpServer.Core.Logging;

namespace HttpServer.ViewModels;

/// <summary>日志列表一行。</summary>
public sealed class LogEntryItem(LogEntry entry)
{
    public DateTimeOffset Timestamp { get; } = entry.Timestamp;

    public string Time => entry.Timestamp.ToLocalTime().ToString("HH:mm:ss");

    public Severity Severity { get; } = entry.Severity;

    public string SeverityText => entry.Severity.ToString();

    public string Message { get; } = entry.Message;
}
