using System.Text.Json;
using HttpServer.Core.Configuration;

namespace HttpServer.Core.Storage;

/// <summary>
/// 配置位置解析:配置改存应用数据目录(%APPDATA%\HttpServer\config.json),
/// 首次启动时把 exe 旁的旧 config.json 迁移过去,老用户无感升级。
/// 迁移幂等:目标已存在即跳过,删除旧文件失败也不影响后续启动。
/// </summary>
public static class ConfigLocator
{
    public const string ConfigFileName = "config.json";
    public const string AppFolderName = "HttpServer";

    // 序列化选项与 ConfigStore 共用(见 ConfigStore.SharedJsonOptions);此处仅做反序列化校验,
    // WriteIndented 只影响写方向,不影响行为。

    /// <summary>生产入口:迁移 exe 旁旧配置,返回最终的 config.json 路径。任何异常都不让启动失败。</summary>
    public static string ResolveAndMigrate()
        => ResolveAndMigrate(AppContext.BaseDirectory, GetAppDataDir());

    /// <summary>仅解析路径,不执行迁移(供 ConfigStore 默认构造使用)。</summary>
    public static string Resolve()
        => BuildTargetPath(GetAppDataDir(), AppContext.BaseDirectory);

    /// <summary>核心入口:参数化目录以便测试注入临时目录。</summary>
    public static string ResolveAndMigrate(string legacyDir, string appDataDir)
    {
        var target = BuildTargetPath(appDataDir, legacyDir);
        try
        {
            Migrate(Path.Combine(legacyDir, ConfigFileName), target);
        }
        catch
        {
            // 迁移失败(只读目录/权限等)不影响启动:照常返回新路径,用默认配置运行。
        }

        return target;
    }

    private static string GetAppDataDir()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        // 平台返回空/相对路径时,Path.Combine 会产生相对 CWD 的路径,配置会写错位置;
        // 此时退回 exe 旁行为(与迁移前的旧路径一致)。
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root))
        {
            return AppContext.BaseDirectory;
        }

        return Path.Combine(root, AppFolderName);
    }

    private static string BuildTargetPath(string appDataDir, string fallbackDir)
        // 二级防线:注入的 appDataDir 为空白时退回 fallbackDir,避免产生相对 CWD 的路径。
        => string.IsNullOrWhiteSpace(appDataDir)
            ? Path.Combine(fallbackDir, ConfigFileName)
            : Path.Combine(appDataDir, ConfigFileName);

    private static void Migrate(string source, string target)
    {
        // 目标已存在 → 不覆盖;旧文件不存在 → 无需迁移。两者都保证幂等。
        if (File.Exists(target) || !File.Exists(source))
        {
            return;
        }

        var dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.Copy(source, target, overwrite: false);
        if (!TryDeserialize(target))
        {
            // 防半拷贝:目标不是合法配置 JSON,删除本次拷贝,旧文件保留待下次重试。
            try { File.Delete(target); } catch { }
            return;
        }

        try
        {
            File.Delete(source);
        }
        catch
        {
            // 删除旧文件失败(只读目录/权限)忽略:目标已存在,下次启动不会重复迁移。
        }
    }

    private static bool TryDeserialize(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<ServerConfig>(File.ReadAllText(path), ConfigStore.SharedJsonOptions) is not null;
        }
        catch
        {
            return false;
        }
    }
}
