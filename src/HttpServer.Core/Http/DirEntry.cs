namespace HttpServer.Core.Http;

/// <summary>目录列表页的一个条目。</summary>
public sealed record DirEntry(string Name, bool IsDirectory, long? Size, DateTimeOffset LastWrite);
