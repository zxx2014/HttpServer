using System.Net;
using System.Net.Http.Json;
using System.Text;
using HttpServer.Core.Http;
using HttpServer.Core.Services;
using Microsoft.AspNetCore.Http;

namespace HttpServer.Core.Tests;

/// <summary>
/// FileService 单元测试:在临时目录上做真实文件 I/O,覆盖目录枚举、上传、删除与重命名。
/// 权限开关(403)与参数级校验(missing dir / invalid name / 物理目录不存在 404)落在端点层,
/// 不属 Service 单测范围;其中 rename 非法文件名(400 "invalid name")的端点行为由本文件
/// 底部的 <see cref="FileServiceEndpointTests"/> 集成测试覆盖。
/// </summary>
public sealed class FileServiceTests : IDisposable
{
    private readonly string _root;
    private readonly FileService _service = new();

    public FileServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "httpfs-fileservice-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static IFormFile FormFile(string fileName, string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        var ms = new MemoryStream(bytes);
        return new FormFile(ms, 0, bytes.Length, "files", fileName);
    }

    // ---- ListEntries ----

    [Fact]
    public void ListEntries_HideDotFiles_ExcludesDotFiles()
    {
        File.WriteAllText(Path.Combine(_root, ".hidden"), "x");
        File.WriteAllText(Path.Combine(_root, "visible.txt"), "x");
        Directory.CreateDirectory(Path.Combine(_root, ".secret"));
        Directory.CreateDirectory(Path.Combine(_root, "docs"));

        var entries = _service.ListEntries(_root, hideDotFiles: true);

        Assert.Contains(entries, e => e.Name == "visible.txt");
        Assert.Contains(entries, e => e.Name == "docs");
        Assert.DoesNotContain(entries, e => e.Name.StartsWith('.'));
    }

    [Fact]
    public void ListEntries_KeepDotFiles_WhenNotHidden()
    {
        File.WriteAllText(Path.Combine(_root, ".hidden"), "x");

        var entries = _service.ListEntries(_root, hideDotFiles: false);

        Assert.Contains(entries, e => e.Name == ".hidden");
    }

    [Fact]
    public void ListEntries_DirectoriesFirst_ThenFilesByNameIgnoringCase()
    {
        Directory.CreateDirectory(Path.Combine(_root, "zdir"));
        File.WriteAllText(Path.Combine(_root, "b.txt"), "x");
        File.WriteAllText(Path.Combine(_root, "a.txt"), "x");

        var entries = _service.ListEntries(_root, hideDotFiles: true);

        Assert.Equal(new[] { "zdir", "a.txt", "b.txt" }, entries.Select(e => e.Name));
        Assert.All(entries.Take(1), e => Assert.True(e.IsDirectory));
        Assert.All(entries.Skip(1), e => Assert.False(e.IsDirectory));
    }

    [Fact]
    public void ListEntries_FileEntry_CarriesSizeAndUtcWriteTime()
    {
        File.WriteAllText(Path.Combine(_root, "a.txt"), "hello");

        var entry = Assert.Single(_service.ListEntries(_root, hideDotFiles: true));

        Assert.False(entry.IsDirectory);
        Assert.Equal(Encoding.UTF8.GetByteCount("hello"), entry.Size);
        Assert.Equal(File.GetLastWriteTimeUtc(Path.Combine(_root, "a.txt")), entry.LastWrite);
    }

    // ---- Upload ----

    [Fact]
    public async Task Upload_WritesFilesAndCounts()
    {
        var result = await _service.Upload(_root, new[]
        {
            FormFile("one.txt", "first"),
            FormFile("two.txt", "second"),
        });

        Assert.Equal(2, result.Count);
        Assert.Equal("first", await File.ReadAllTextAsync(Path.Combine(_root, "one.txt")));
        Assert.Equal("second", await File.ReadAllTextAsync(Path.Combine(_root, "two.txt")));
    }

    [Fact]
    public async Task Upload_TraversalFilename_IsStrippedToNameInsideTarget()
    {
        var result = await _service.Upload(_root, new[] { FormFile("../evil.txt", "x") });

        Assert.Equal(1, result.Count);
        Assert.True(File.Exists(Path.Combine(_root, "evil.txt")));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(_root)!, "evil.txt")));
    }

    [Fact]
    public async Task Upload_EmptyFilename_Skipped()
    {
        var result = await _service.Upload(_root, new[] { FormFile("", "x") });

        Assert.Equal(0, result.Count);
        Assert.Empty(Directory.GetFiles(_root));
    }

    [Fact]
    public async Task Upload_ExistingName_Overwrites()
    {
        await File.WriteAllTextAsync(Path.Combine(_root, "dup.txt"), "old");

        var result = await _service.Upload(_root, new[] { FormFile("dup.txt", "new") });

        Assert.Equal(1, result.Count);
        Assert.Equal("new", await File.ReadAllTextAsync(Path.Combine(_root, "dup.txt")));
    }

    // ---- Delete ----

    [Fact]
    public async Task Delete_File_RemovesIt()
    {
        var path = Path.Combine(_root, "del.txt");
        await File.WriteAllTextAsync(path, "x");

        var result = _service.Delete(path);

        Assert.True(result.Deleted);
        Assert.False(result.NotFound);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Delete_Directory_RemovesRecursively()
    {
        var dir = Path.Combine(_root, "folder");
        Directory.CreateDirectory(Path.Combine(dir, "nested"));
        await File.WriteAllTextAsync(Path.Combine(dir, "nested", "f.txt"), "x");

        var result = _service.Delete(dir);

        Assert.True(result.Deleted);
        Assert.False(result.NotFound);
        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public void Delete_Missing_ReturnsNotFound()
    {
        var result = _service.Delete(Path.Combine(_root, "nope.txt"));

        Assert.False(result.Deleted);
        Assert.True(result.NotFound);
    }

    // ---- Rename ----

    [Fact]
    public async Task Rename_File_ChangesName()
    {
        var oldPath = Path.Combine(_root, "old.txt");
        var newPath = Path.Combine(_root, "new.txt");
        await File.WriteAllTextAsync(oldPath, "x");

        var result = _service.Rename(oldPath, "new.txt");

        Assert.True(result.Renamed);
        Assert.False(result.Conflict);
        Assert.False(result.NotFound);
        Assert.False(File.Exists(oldPath));
        Assert.True(File.Exists(newPath));
    }

    [Fact]
    public async Task Rename_Directory_ChangesName()
    {
        var dir = Path.Combine(_root, "olddir");
        Directory.CreateDirectory(dir);

        var result = _service.Rename(dir, "newdir");

        Assert.True(result.Renamed);
        Assert.False(Directory.Exists(dir));
        Assert.True(Directory.Exists(Path.Combine(_root, "newdir")));
    }

    [Fact]
    public async Task Rename_ToExistingName_ReturnsConflictAndKeepsBoth()
    {
        await File.WriteAllTextAsync(Path.Combine(_root, "a.txt"), "a");
        await File.WriteAllTextAsync(Path.Combine(_root, "b.txt"), "b");

        var result = _service.Rename(Path.Combine(_root, "a.txt"), "b.txt");

        Assert.False(result.Renamed);
        Assert.True(result.Conflict);
        Assert.False(result.NotFound);
        Assert.True(File.Exists(Path.Combine(_root, "a.txt")));
        Assert.Equal("b", await File.ReadAllTextAsync(Path.Combine(_root, "b.txt")));
    }

    [Fact]
    public void Rename_MissingSource_ReturnsNotFound()
    {
        var result = _service.Rename(Path.Combine(_root, "nope.txt"), "any.txt");

        Assert.False(result.Renamed);
        Assert.False(result.Conflict);
        Assert.True(result.NotFound);
    }
}

/// <summary>
/// 非法文件名校验的端点级集成测试:该检查("invalid name" 400)保留在 ManagementApi
/// (以保持原 400 判定顺序:先于目录解析),无法经 <see cref="FileService"/> 单测覆盖,
/// 故经真实 HTTP 端点验证。
/// </summary>
public sealed class FileServiceEndpointTests
{
    public static TheoryData<string> InvalidFileNames => new()
    {
        "bad|name",   // 竖线
        "bad:name",   // 冒号
        "bad*name",   // 星号
        "bad?name",   // 问号
        "bad\"name",  // 双引号
        "bad<name>",  // 尖括号
    };

    [Theory]
    [MemberData(nameof(InvalidFileNames))]
    public async Task Rename_InvalidName_Returns400InvalidName(string newName)
    {
        await using var s = new ServerTestHarness();
        await File.WriteAllTextAsync(Path.Combine(s.Root, "a.txt"), "x");
        using var client = s.CreateClient();

        var resp = await client.PostAsJsonAsync("/.httpfs-api/rename?dir=%2F", new { path = "a.txt", newName });

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("invalid name", await resp.Content.ReadAsStringAsync());
        // 校验失败不应改动任何文件
        Assert.True(File.Exists(Path.Combine(s.Root, "a.txt")));
    }

    [Fact]
    public async Task Rename_MissingNewName_Returns400MissingNewName()
    {
        await using var s = new ServerTestHarness();
        await File.WriteAllTextAsync(Path.Combine(s.Root, "a.txt"), "x");
        using var client = s.CreateClient();

        var resp = await client.PostAsJsonAsync("/.httpfs-api/rename?dir=%2F", new { path = "a.txt", newName = "" });

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.Contains("missing newName", await resp.Content.ReadAsStringAsync());
    }
}
