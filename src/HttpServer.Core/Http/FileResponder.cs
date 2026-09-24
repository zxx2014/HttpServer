using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;

namespace HttpServer.Core.Http;

/// <summary>
/// 单文件 HTTP 响应:支持 GET/HEAD、MIME、If-Modified-Since(304)、单段 Range(206/416)。
/// 为保持"配置热更新 + 虚拟目录随时增删"而自实现(而非 StaticFileMiddleware)。
/// </summary>
public static class FileResponder
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();
    private const int BufferSize = 64 * 1024;

    public static async Task SendAsync(HttpContext context, string fullPath)
    {
        var fi = new FileInfo(fullPath);
        if (!fi.Exists)
        {
            context.Response.StatusCode = 404;
            return;
        }

        var request = context.Request;
        var response = context.Response;
        var lastWriteUtc = new DateTimeOffset(fi.LastWriteTimeUtc).ToUniversalTime();

        response.Headers["Accept-Ranges"] = "bytes";
        response.Headers["Last-Modified"] = lastWriteUtc.ToString("R", CultureInfo.InvariantCulture);
        response.ContentType = ContentTypes.TryGetContentType(fullPath, out var ct) ? ct : "application/octet-stream";

        if (request.Headers.IfModifiedSince.Count > 0 &&
            DateTimeOffset.TryParse(
                request.Headers.IfModifiedSince.ToString(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var since))
        {
            // 秒级比较
            var truncated = lastWriteUtc.AddTicks(-(lastWriteUtc.Ticks % TimeSpan.TicksPerSecond));
            if (truncated <= since)
            {
                response.StatusCode = 304;
                return;
            }
        }

        var length = fi.Length;
        var range = ParseSingleRange(request.Headers.Range.ToString(), length);

        if (range is null)
        {
            // 无 Range 或非法/多段 Range → 200 全量
            response.ContentLength = length;
            if (HttpMethods.IsHead(request.Method)) return;
            await using var full = Open(fullPath);
            await full.CopyToAsync(response.Body);
            return;
        }

        var (start, end) = range.Value;
        if (start >= length || start > end)
        {
            response.StatusCode = 416;
            response.Headers["Content-Range"] = $"bytes */{length}";
            return;
        }

        // 206 部分
        response.StatusCode = 206;
        response.Headers["Content-Range"] = $"bytes {start}-{end}/{length}";
        response.ContentLength = end - start + 1;
        if (HttpMethods.IsHead(request.Method)) return;
        await using var partial = Open(fullPath);
        partial.Seek(start, SeekOrigin.Begin);
        await CopyExactlyAsync(partial, response.Body, end - start + 1);
    }

    private static FileStream Open(string path) => new(
        path,
        FileMode.Open,
        FileAccess.Read,
        FileShare.ReadWrite | FileShare.Delete,
        BufferSize,
        FileOptions.Asynchronous | FileOptions.SequentialScan);

    private static async Task CopyExactlyAsync(Stream source, Stream destination, long count)
    {
        var buffer = new byte[BufferSize];
        var remaining = count;
        while (remaining > 0)
        {
            var toRead = (int)Math.Min(buffer.Length, remaining);
            var read = await source.ReadAsync(buffer.AsMemory(0, toRead));
            if (read == 0) break;
            await destination.WriteAsync(buffer.AsMemory(0, read));
            remaining -= read;
        }
    }

    /// <summary>解析单段 Range("bytes=start-end" / "start-" / "-suffix");多段或非法返回 null(整文件)。</summary>
    public static (long Start, long End)? ParseSingleRange(string? rangeHeader, long length)
    {
        if (string.IsNullOrEmpty(rangeHeader) ||
            !rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var spec = rangeHeader["bytes=".Length..].Trim();
        if (spec.Contains(',')) return null; // 多段 range 退化为整文件

        var dash = spec.IndexOf('-');
        if (dash < 0) return null;

        var startPart = spec[..dash].Trim();
        var endPart = spec[(dash + 1)..].Trim();

        if (startPart.Length == 0)
        {
            // 后缀:bytes=-N → 末尾 N 字节
            if (!long.TryParse(endPart, out var n) || n <= 0) return null;
            var s = Math.Max(0, length - n);
            return (s, length - 1);
        }

        if (!long.TryParse(startPart, out var s2)) return null;
        if (endPart.Length == 0) return (s2, length - 1);
        if (!long.TryParse(endPart, out var e)) return null;
        return (s2, e);
    }
}
