namespace HttpServer.Core.Services;

/// <summary>文件系统操作与路径穿越防护。</summary>
public static class FileOps
{
    /// <summary>
    /// 校验相对路径 rel 解析后落在 root 目录之内。成功返回规范化完整路径;越界返回 null。
    /// 大小写比较按平台(Windows 忽略大小写)。
    /// </summary>
    public static string? ResolveWithin(string root, string? rel)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var candidate = Path.GetFullPath(Path.Combine(fullRoot, rel ?? ""));

        var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (candidate.Equals(fullRoot, cmp)) return candidate;
        if (candidate.StartsWith(fullRoot + Path.DirectorySeparatorChar, cmp)) return candidate;
        if (candidate.StartsWith(fullRoot + Path.AltDirectorySeparatorChar, cmp)) return candidate;
        return null;
    }
}
