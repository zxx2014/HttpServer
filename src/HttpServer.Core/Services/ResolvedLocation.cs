using HttpServer.Core.Configuration;

namespace HttpServer.Core.Services;

/// <summary>
/// 一次"虚拟目录 + 相对路径 + 防穿越"解析的结果:物理根目录、相对路径与校验后的全路径。
/// 由 <see cref="IVirtualDirectoryResolver"/> 产出;物理路径的存在性检查留给调用方(对应 404)。
/// </summary>
/// <param name="VirtualDirectory">命中的虚拟目录配置。</param>
/// <param name="Root">物理根目录全路径(<see cref="Path.GetFullPath"/> 规范化)。</param>
/// <param name="Relative">
/// 相对物理根目录的路径。请求路径场景为去掉虚拟前缀后的路径("" 或 "sub/file");
/// 管理端点场景为原始 <c>?path=</c> 查询值(未去前导斜杠,调用方按原逻辑自行 Trim)。
/// </param>
/// <param name="FullPath">防穿越校验后的完整物理路径。</param>
public sealed record ResolvedLocation(
    VirtualDirectoryConfig VirtualDirectory,
    string Root,
    string Relative,
    string FullPath)
{
    /// <summary>
    /// 解析目标是否恰为虚拟目录物理根目录(比较按平台:Windows 忽略大小写)。
    /// 对应管理端点"不能删除/重命名虚拟目录根"的判定。
    /// </summary>
    public bool IsVirtualRoot
    {
        get
        {
            var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return FullPath.Equals(Root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), cmp);
        }
    }
}
