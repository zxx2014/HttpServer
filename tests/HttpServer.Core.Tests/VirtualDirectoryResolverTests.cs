using HttpServer.Core.Configuration;
using HttpServer.Core.Services;

namespace HttpServer.Core.Tests;

/// <summary>
/// VirtualDirectoryResolver 纯单元测试:虚拟目录匹配、相对路径计算与防穿越校验,
/// 不启动服务器。物理路径不存在(404)检查由调用方负责,不在本测试范围。
/// </summary>
public sealed class VirtualDirectoryResolverTests
{
    private static readonly VirtualDirectoryResolver Resolver = new();

    private static string TempRoot(string name) =>
        Path.Combine(Path.GetTempPath(), "httpfs-resolver-tests", name);

    private static ServerConfig CreateConfig(Action<List<VirtualDirectoryConfig>>? setup = null)
    {
        var config = new ServerConfig();
        setup?.Invoke(config.VirtualDirectories);
        return config;
    }

    private static VirtualDirectoryConfig Vdir(string virtualPath, string physicalPath, bool enabled = true) =>
        new() { VirtualPath = virtualPath, PhysicalPath = physicalPath, Enabled = enabled };

    // ---- ResolveForManagement:成功解析 ----

    [Fact]
    public void ResolveForManagement_Root_ReturnsPhysicalRoot()
    {
        var root = TempRoot("docs");
        var config = CreateConfig(d => d.Add(Vdir("/docs", root)));

        var result = Resolver.ResolveForManagement(config, "/docs", sub: null);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Location);
        var location = result.Location!;
        Assert.Equal("/docs", location.VirtualDirectory.VirtualPath);
        Assert.Equal(Path.GetFullPath(root), location.Root);
        Assert.Equal("", location.Relative);
        Assert.Equal(Path.GetFullPath(root), location.FullPath);
        Assert.True(location.IsVirtualRoot);
    }

    [Fact]
    public void ResolveForManagement_Subdirectory_CombinesUnderRoot()
    {
        var root = TempRoot("docs");
        var config = CreateConfig(d => d.Add(Vdir("/docs", root)));

        var result = Resolver.ResolveForManagement(config, "/docs", "sub/file.txt");

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Location);
        Assert.Equal("sub/file.txt", result.Location!.Relative);
        Assert.Equal(Path.GetFullPath(Path.Combine(root, "sub", "file.txt")), result.Location.FullPath);
        Assert.False(result.Location.IsVirtualRoot);
    }

    [Fact]
    public void ResolveForManagement_KeepsRawRelative_TralingSlashNotNormalized()
    {
        // 管理端点场景:?path= 原样保留(不规范化),由调用方按原逻辑 Trim —— 不得被 resolver 改写。
        // (注:前导斜杠的 ?path= 因 Path.Combine 对根路径参数的语义,原实现即被拒为 invalid path,行为不变。)
        var root = TempRoot("docs");
        var config = CreateConfig(d => d.Add(Vdir("/docs", root)));

        var raw = Resolver.ResolveForManagement(config, "/docs", "sub/");

        Assert.True(raw.IsSuccess);
        Assert.Equal("sub/", raw.Location!.Relative);
        // Path.GetFullPath 保留尾部目录分隔符 —— 原实现即如此,FullPath 不做额外规范化。
        Assert.Equal(Path.GetFullPath(Path.Combine(root, "sub")) + Path.DirectorySeparatorChar, raw.Location.FullPath);

        var rooted = Resolver.ResolveForManagement(config, "/docs", "/sub");

        Assert.Equal(ResolveFailure.InvalidPath, rooted.Failure);
    }

    [Fact]
    public void ResolveForManagement_RootVirtualDirectory_MatchesFallback()
    {
        // 根虚拟目录 "/" 是兜底:任意 dir 都命中它,相对路径即 ?path= 本身。
        var root = TempRoot("site");
        var config = CreateConfig(d => d.Add(Vdir("/", root)));

        var result = Resolver.ResolveForManagement(config, "/", "sub/file");

        Assert.True(result.IsSuccess);
        Assert.Equal("/", result.Location!.VirtualDirectory.VirtualPath);
        Assert.Equal("sub/file", result.Location.Relative);
        Assert.Equal(Path.GetFullPath(Path.Combine(root, "sub", "file")), result.Location.FullPath);
    }

    [Fact]
    public void ResolveForManagement_VirtualPathCaseInsensitive()
    {
        // VirtualDirectoryMatcher 按段忽略大小写匹配(全平台一致)。
        var root = TempRoot("docs");
        var config = CreateConfig(d => d.Add(Vdir("/docs", root)));

        var result = Resolver.ResolveForManagement(config, "/DOCS", sub: null);

        Assert.True(result.IsSuccess);
        Assert.Equal(Path.GetFullPath(root), result.Location!.FullPath);
    }

    [Fact]
    public void ResolveForManagement_LongestPrefixMatch_ResolvesIndependently()
    {
        var docsRoot = TempRoot("docs");
        var subRoot = TempRoot("docs-sub");
        var config = CreateConfig(d =>
        {
            d.Add(Vdir("/docs", docsRoot));
            d.Add(Vdir("/docs/sub", subRoot));
        });

        var toSub = Resolver.ResolveForManagement(config, "/docs/sub", "a");
        var toDocs = Resolver.ResolveForManagement(config, "/docs", "b");

        Assert.True(toSub.IsSuccess);
        Assert.Equal("/docs/sub", toSub.Location!.VirtualDirectory.VirtualPath);
        Assert.Equal(Path.GetFullPath(Path.Combine(subRoot, "a")), toSub.Location.FullPath);
        Assert.True(toDocs.IsSuccess);
        Assert.Equal("/docs", toDocs.Location!.VirtualDirectory.VirtualPath);
        Assert.Equal(Path.GetFullPath(Path.Combine(docsRoot, "b")), toDocs.Location.FullPath);
    }

    // ---- ResolveForManagement:失败原因区分 ----

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void ResolveForManagement_EmptyDir_IsMissingDirectory(string? dir)
    {
        var config = CreateConfig(d => d.Add(Vdir("/docs", TempRoot("docs"))));

        var result = Resolver.ResolveForManagement(config, dir, "x");

        Assert.Equal(ResolveFailure.MissingDirectory, result.Failure);
        Assert.Null(result.Location);
    }

    [Fact]
    public void ResolveForManagement_UnknownDir_IsInvalidDirectory()
    {
        var config = CreateConfig(d => d.Add(Vdir("/docs", TempRoot("docs"))));

        var result = Resolver.ResolveForManagement(config, "/nope", "x");

        Assert.Equal(ResolveFailure.InvalidDirectory, result.Failure);
        Assert.Null(result.Location);
        Assert.Null(result.VirtualDirectory);
    }

    [Fact]
    public void ResolveForManagement_DisabledVirtualDirectory_IsInvalidDirectory()
    {
        var config = CreateConfig(d => d.Add(Vdir("/docs", TempRoot("docs"), enabled: false)));

        var result = Resolver.ResolveForManagement(config, "/docs", "x");

        Assert.Equal(ResolveFailure.InvalidDirectory, result.Failure);
    }

    [Fact]
    public void ResolveForManagement_UnmatchedBySegment_IsInvalidDirectory()
    {
        // 按段匹配而非子串:"/docsx" 不命中 "/docs"。
        var config = CreateConfig(d => d.Add(Vdir("/docs", TempRoot("docs"))));

        var result = Resolver.ResolveForManagement(config, "/docsx", "x");

        Assert.Equal(ResolveFailure.InvalidDirectory, result.Failure);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../..")]
    [InlineData("sub/../../..")]
    [InlineData("..\\..\\windows")]
    public void ResolveForManagement_PathTraversal_IsInvalidPath(string sub)
    {
        var root = TempRoot("docs");
        var config = CreateConfig(d => d.Add(Vdir("/docs", root)));

        var result = Resolver.ResolveForManagement(config, "/docs", sub);

        Assert.Equal(ResolveFailure.InvalidPath, result.Failure);
        Assert.Null(result.Location);
        // 越界时仍携带命中目录:认证中间件需按目录决定鉴权语义,路径合法性由后续管道 400 拒绝。
        Assert.NotNull(result.VirtualDirectory);
        Assert.Equal("/docs", result.VirtualDirectory!.VirtualPath);
    }

    [Fact]
    public void ResolveForManagement_LiteralEncodedDotDot_IsOrdinaryName()
    {
        // URL 编码的 %2e%2e 由调用方(ASP.NET 请求管道)解码后才到达 resolver,
        // 因此字面 "%2e%2e" 只是普通目录名,落在根内;真正的穿越由解码后的 ".." 用例覆盖。
        var root = TempRoot("docs");
        var config = CreateConfig(d => d.Add(Vdir("/docs", root)));

        var result = Resolver.ResolveForManagement(config, "/docs", "%2e%2e");

        Assert.True(result.IsSuccess);
        Assert.Equal(Path.GetFullPath(Path.Combine(root, "%2e%2e")), result.Location!.FullPath);
    }

    [Fact]
    public void ResolveForManagement_CaseEscapedRoot_PlatformDependent()
    {
        // FileOps.ResolveWithin 的大小写语义按平台:rel 经 ".." 逃出物理根,
        // 再用大小写不同的根末段重新进入 —— Windows(忽略大小写)放行,POSIX(区分大小写)拒绝。
        var root = TempRoot("Physical");
        var config = CreateConfig(d => d.Add(Vdir("/docs", root)));

        var result = Resolver.ResolveForManagement(config, "/docs", "x/../../PHYSICAL/sub");

        if (OperatingSystem.IsWindows())
        {
            Assert.True(result.IsSuccess);
            Assert.Equal(Path.GetFullPath(Path.Combine(root, "..", "PHYSICAL", "sub")), result.Location!.FullPath);
        }
        else
        {
            Assert.Equal(ResolveFailure.InvalidPath, result.Failure);
        }
    }

    // ---- ResolveForRequestPath:路由中间件场景 ----

    [Fact]
    public void ResolveForRequestPath_VirtualRoot_HasEmptyRelative()
    {
        var root = TempRoot("docs");
        var config = CreateConfig(d => d.Add(Vdir("/docs", root)));

        var result = Resolver.ResolveForRequestPath(config, "/docs");

        Assert.True(result.IsSuccess);
        Assert.Equal("", result.Location!.Relative);
        Assert.Equal(Path.GetFullPath(root), result.Location.FullPath);
    }

    [Fact]
    public void ResolveForRequestPath_SubPath_StripsPrefix()
    {
        var root = TempRoot("docs");
        var config = CreateConfig(d => d.Add(Vdir("/docs", root)));

        var result = Resolver.ResolveForRequestPath(config, "/docs/sub/file.txt");

        Assert.True(result.IsSuccess);
        Assert.Equal("sub/file.txt", result.Location!.Relative);
        Assert.Equal(Path.GetFullPath(Path.Combine(root, "sub", "file.txt")), result.Location.FullPath);
    }

    [Fact]
    public void ResolveForRequestPath_RequestPathCaseInsensitive()
    {
        var root = TempRoot("docs");
        var config = CreateConfig(d => d.Add(Vdir("/docs", root)));

        var result = Resolver.ResolveForRequestPath(config, "/DOCS");

        Assert.True(result.IsSuccess);
        Assert.Equal(Path.GetFullPath(root), result.Location!.FullPath);
    }

    [Fact]
    public void ResolveForRequestPath_NoMatch_IsInvalidDirectory()
    {
        var config = CreateConfig(d => d.Add(Vdir("/docs", TempRoot("docs"))));

        var result = Resolver.ResolveForRequestPath(config, "/other/sub");

        Assert.Equal(ResolveFailure.InvalidDirectory, result.Failure);
        Assert.Null(result.Location);
    }

    [Fact]
    public void ResolveForRequestPath_Traversal_IsInvalidPath_CarryingMatchedDirectory()
    {
        // "/docs/.." 相对路径为 "..",ResolveWithin 拒绝;命中目录仍保留供认证中间件使用。
        var config = CreateConfig(d => d.Add(Vdir("/docs", TempRoot("docs"))));

        var result = Resolver.ResolveForRequestPath(config, "/docs/..");

        Assert.Equal(ResolveFailure.InvalidPath, result.Failure);
        Assert.Null(result.Location);
        Assert.NotNull(result.VirtualDirectory);
        Assert.Equal("/docs", result.VirtualDirectory!.VirtualPath);
    }

    [Fact]
    public void ResolveForRequestPath_SegmentedPrefix_DoesNotMatchPartialSegment()
    {
        var config = CreateConfig(d => d.Add(Vdir("/docs", TempRoot("docs"))));

        var result = Resolver.ResolveForRequestPath(config, "/docsx");

        Assert.Equal(ResolveFailure.InvalidDirectory, result.Failure);
    }
}
