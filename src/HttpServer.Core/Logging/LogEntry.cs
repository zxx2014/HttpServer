namespace HttpServer.Core.Logging;

/// <summary>日志级别(与 Microsoft.Extensions.Logging 解耦,便于 UI 显示)。</summary>
public enum Severity
{
    Debug,
    Info,
    Warning,
    Error,
    Critical,
}

/// <summary>一条日志。</summary>
public sealed record LogEntry(DateTimeOffset Timestamp, Severity Severity, string Message);
