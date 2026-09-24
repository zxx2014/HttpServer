using HttpServer.Core.Http;
using Microsoft.AspNetCore.Http;

namespace HttpServer.Core.Services;

/// <summary><see cref="IFileService"/> 默认实现:每次调用传入目标路径,无状态,可单例。</summary>
public sealed class FileService : IFileService
{
    public List<DirEntry> ListEntries(string dir, bool hideDotFiles)
    {
        var entries = new List<DirEntry>();
        foreach (var d in Directory.EnumerateDirectories(dir))
        {
            var name = Path.GetFileName(d);
            if (hideDotFiles && name.StartsWith('.')) continue;
            entries.Add(new DirEntry(name, true, null, Directory.GetLastWriteTimeUtc(d)));
        }
        foreach (var f in Directory.EnumerateFiles(dir))
        {
            var name = Path.GetFileName(f);
            if (hideDotFiles && name.StartsWith('.')) continue;
            entries.Add(new DirEntry(name, false, new FileInfo(f).Length, File.GetLastWriteTimeUtc(f)));
        }
        return entries
            .OrderByDescending(e => e.IsDirectory)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<UploadResult> Upload(string targetDir, IEnumerable<IFormFile> files)
    {
        var count = 0;
        foreach (var file in files)
        {
            var name = Path.GetFileName(file.FileName);
            if (string.IsNullOrEmpty(name)) continue;

            var dest = FileOps.ResolveWithin(targetDir, name);
            if (dest is null) continue;

            await using var fs = new FileStream(
                dest, FileMode.Create, FileAccess.Write, FileShare.None,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await file.CopyToAsync(fs);
            count++;
        }

        return new UploadResult(count);
    }

    public DeleteResult Delete(string fullPath)
    {
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
            return new DeleteResult(Deleted: true, NotFound: false);
        }

        if (Directory.Exists(fullPath))
        {
            Directory.Delete(fullPath, recursive: true);
            return new DeleteResult(Deleted: true, NotFound: false);
        }

        return new DeleteResult(Deleted: false, NotFound: true);
    }

    public RenameResult Rename(string fullPath, string newName)
    {
        if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
            return new RenameResult(Renamed: false, Conflict: false, NotFound: true);

        var newPath = Path.Combine(Path.GetDirectoryName(fullPath)!, newName);
        if (File.Exists(newPath) || Directory.Exists(newPath))
            return new RenameResult(Renamed: false, Conflict: true, NotFound: false);

        if (File.Exists(fullPath)) File.Move(fullPath, newPath);
        else Directory.Move(fullPath, newPath);

        return new RenameResult(Renamed: true, Conflict: false, NotFound: false);
    }
}
