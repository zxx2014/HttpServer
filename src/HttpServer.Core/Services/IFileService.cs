using HttpServer.Core.Http;
using Microsoft.AspNetCore.Http;

namespace HttpServer.Core.Services;

/// <summary>上传结果:成功写入磁盘的文件个数(空名 / 防穿越校验拒绝的条目跳过不计数)。</summary>
public sealed record UploadResult(int Count);

/// <summary>删除结果:<see cref="Deleted"/> 表示已删除;<see cref="NotFound"/> 表示目标既非文件也非目录。</summary>
public sealed record DeleteResult(bool Deleted, bool NotFound);

/// <summary>重命名结果:三态互斥 —— 重命名成功 / 目标重名冲突 / 源不存在。</summary>
public sealed record RenameResult(bool Renamed, bool Conflict, bool NotFound);

/// <summary>
/// 文件操作服务:目录枚举、上传、删除、重命名的文件 I/O 收敛处。
/// 注意:Upload 直接接收 <see cref="IFormFile"/> 序列(Microsoft.AspNetCore.Http)——
/// Core 本就 <c>FrameworkReference Microsoft.AspNetCore.App</c>,这是有意选择,
/// 使调用方无需把 multipart 部件物化为中间缓冲即可流式写盘。
/// 权限开关(AllowUpload/AllowDelete/AllowRename → 403)与物理目录不存在(404)检查由
/// 端点层负责,本层不做;经 AddCoreServices 注册后构造注入。
/// </summary>
public interface IFileService
{
    /// <summary>
    /// 枚举目录条目:目录在前、文件在后,按名称忽略大小写排序;
    /// <paramref name="hideDotFiles"/> 时排除以 '.' 开头的名称。
    /// </summary>
    List<DirEntry> ListEntries(string dir, bool hideDotFiles);

    /// <summary>
    /// 把上传的文件序列写入 <paramref name="targetDir"/>:文件名取
    /// <see cref="IFormFile.FileName"/> 的最后一段(Path.GetFileName,剥离路径部分);
    /// 剥离后为空的条目跳过;防穿越校验(FileOps.ResolveWithin)拒绝的条目跳过;
    /// 重名直接覆盖(现状语义保持)。返回成功写入的个数。
    /// </summary>
    Task<UploadResult> Upload(string targetDir, IEnumerable<IFormFile> files);

    /// <summary>删除:先文件后目录(递归);目标不存在返回 <see cref="DeleteResult.NotFound"/>。</summary>
    DeleteResult Delete(string fullPath);

    /// <summary>
    /// 同目录内重命名(File/Directory.Move):目标已存在返回 <see cref="RenameResult.Conflict"/>,
    /// 源不存在返回 <see cref="RenameResult.NotFound"/>。
    /// 名称缺省/非法字符校验("missing newName"/"invalid name")留在端点层以保持原 400 判定顺序。
    /// </summary>
    RenameResult Rename(string fullPath, string newName);
}
