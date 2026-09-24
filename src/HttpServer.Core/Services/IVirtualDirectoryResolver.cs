using HttpServer.Core.Configuration;

namespace HttpServer.Core.Services;

/// <summary>解析失败原因,与各调用方原有 HTTP 状态语义一一对应。</summary>
public enum ResolveFailure
{
    /// <summary>解析成功(不作为失败值使用)。</summary>
    None = 0,

    /// <summary>虚拟目录参数缺省(?dir= 为空)→ 管理端点 400 "missing dir"。</summary>
    MissingDirectory,

    /// <summary>未匹配任何启用的虚拟目录 → 400 "invalid directory" / 路由 404。</summary>
    InvalidDirectory,

    /// <summary>防穿越校验拒绝(ResolveWithin 返回 null)→ 400 "invalid path"。</summary>
    InvalidPath,
}

/// <summary>
/// 解析结果:成功时携带 <see cref="Location"/>,失败时以 <see cref="Failure"/> 区分原因。
/// InvalidPath 时仍给出命中的 <see cref="VirtualDirectory"/>(如认证中间件需要按目录决定鉴权语义,
/// 而路径合法性由后续管道以 400 拒绝)。
/// </summary>
public sealed record ResolverResult(
    ResolveFailure Failure,
    VirtualDirectoryConfig? VirtualDirectory,
    ResolvedLocation? Location)
{
    public bool IsSuccess => Failure is ResolveFailure.None && Location is not null;

    public static ResolverResult Ok(ResolvedLocation location) =>
        new(ResolveFailure.None, location.VirtualDirectory, location);

    public static ResolverResult Fail(ResolveFailure failure, VirtualDirectoryConfig? virtualDirectory = null) =>
        new(failure, virtualDirectory, null);
}

/// <summary>
/// 把"虚拟目录匹配 + 相对路径计算 + 防穿越校验"收敛为一处,供管理端点、
/// 认证中间件与文件路由中间件复用。纯路径计算,无 I/O;物理路径存在性检查留给调用方(对应 404)。
/// </summary>
public interface IVirtualDirectoryResolver
{
    /// <summary>
    /// 管理端点场景:<c>?dir=</c> 指定虚拟路径,可选 <paramref name="sub"/> 为相对子路径。
    /// dir 缺省 → <see cref="ResolveFailure.MissingDirectory"/>;未匹配 → InvalidDirectory;越界 → InvalidPath。
    /// </summary>
    ResolverResult ResolveForManagement(ServerConfig config, string? dir, string? sub);

    /// <summary>
    /// 路由中间件场景:按请求路径匹配虚拟目录并计算相对路径。
    /// 未匹配 → InvalidDirectory;越界 → InvalidPath(仍携带命中的虚拟目录)。
    /// </summary>
    ResolverResult ResolveForRequestPath(ServerConfig config, string virtualPath);
}
