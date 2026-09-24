using HttpServer.Core.Configuration;

namespace HttpServer.Core.Services;

/// <summary>
/// <see cref="IVirtualDirectoryResolver"/> 默认实现:无状态纯计算,
/// 经 AddCoreServices 注册后构造注入。每次调用传入 <see cref="ServerConfig"/>,
/// 因此虚拟目录可热增删。
/// </summary>
public sealed class VirtualDirectoryResolver : IVirtualDirectoryResolver
{
    public ResolverResult ResolveForManagement(ServerConfig config, string? dir, string? sub)
    {
        if (string.IsNullOrEmpty(dir)) return ResolverResult.Fail(ResolveFailure.MissingDirectory);

        var vd = VirtualDirectoryMatcher.Match(config.VirtualDirectories, dir);
        if (vd is null) return ResolverResult.Fail(ResolveFailure.InvalidDirectory);

        return Resolve(vd, sub);
    }

    public ResolverResult ResolveForRequestPath(ServerConfig config, string virtualPath)
    {
        var vd = VirtualDirectoryMatcher.Match(config.VirtualDirectories, virtualPath);
        if (vd is null) return ResolverResult.Fail(ResolveFailure.InvalidDirectory);

        return Resolve(vd, GetRelativePath(vd.VirtualPath, virtualPath));
    }

    private static ResolverResult Resolve(VirtualDirectoryConfig vd, string? relative)
    {
        var root = Path.GetFullPath(vd.PhysicalPath);
        var full = FileOps.ResolveWithin(root, relative);
        if (full is null) return ResolverResult.Fail(ResolveFailure.InvalidPath, vd);
        return ResolverResult.Ok(new ResolvedLocation(vd, root, relative ?? "", full));
    }

    /// <summary>把请求路径去掉虚拟目录前缀,得到相对物理根目录的路径("" 或 "sub/file")。</summary>
    private static string GetRelativePath(string virtualPath, string requestPath)
    {
        var vp = virtualPath.Trim('/');
        var rp = requestPath.Trim('/');
        if (vp.Length == 0) return rp;
        if (rp.Equals(vp, StringComparison.OrdinalIgnoreCase)) return "";
        if (rp.Length > vp.Length && rp.StartsWith(vp + "/", StringComparison.OrdinalIgnoreCase))
            return rp[(vp.Length + 1)..];
        return rp;
    }
}
