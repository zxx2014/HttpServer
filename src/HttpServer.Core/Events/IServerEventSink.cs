namespace HttpServer.Core.Events;

/// <summary>UI 订阅服务生命周期事件。</summary>
public interface IServerEventSink
{
    void OnStatusChanged(ServerStatus status);

    void OnLog(HttpServer.Core.Logging.LogEntry entry);
}
