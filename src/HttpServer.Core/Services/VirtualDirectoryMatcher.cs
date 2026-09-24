using HttpServer.Core.Configuration;

namespace HttpServer.Core.Services;

/// <summary>按路径段(非子串)做虚拟目录最长前缀匹配。根目录 "/" 为兜底。</summary>
public static class VirtualDirectoryMatcher
{
    /// <summary>
    /// 在启用的虚拟目录中查找与 requestPath 匹配的最长前缀。
    /// <paramref name="requestPath"/> 形如 "/docs/sub" 或 "/docs"(去掉查询串)。
    /// </summary>
    public static VirtualDirectoryConfig? Match(IEnumerable<VirtualDirectoryConfig> dirs, string requestPath)
    {
        VirtualDirectoryConfig? best = null;
        var bestSegments = -1;
        var reqSegments = Split(requestPath);

        foreach (var vd in dirs)
        {
            if (!vd.Enabled) continue;
            var vdSegments = Split(vd.VirtualPath);
            if (vdSegments.Length > reqSegments.Length) continue;

            var isMatch = true;
            for (var i = 0; i < vdSegments.Length; i++)
            {
                if (!string.Equals(vdSegments[i], reqSegments[i], StringComparison.OrdinalIgnoreCase))
                {
                    isMatch = false;
                    break;
                }
            }

            if (isMatch && vdSegments.Length > bestSegments)
            {
                best = vd;
                bestSegments = vdSegments.Length;
            }
        }

        return best;
    }

    private static string[] Split(string path)
    {
        path = path.Trim('/');
        return path.Length == 0 ? [] : path.Split('/', StringSplitOptions.RemoveEmptyEntries);
    }
}
