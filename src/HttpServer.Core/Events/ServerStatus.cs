namespace HttpServer.Core.Events;

/// <summary>服务运行状态。</summary>
public enum ServerStatus
{
    Stopped,
    Starting,
    Running,
    Stopping,
}
