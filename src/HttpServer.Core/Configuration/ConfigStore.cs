using System.Text.Json;
using System.Text.Json.Serialization;
using HttpServer.Core.Storage;

namespace HttpServer.Core.Configuration;

/// <summary>
/// 配置存取:默认读写应用数据目录(%APPDATA%\HttpServer\config.json),
/// 显式路径时按指定路径读写(测试注入,不做迁移),损坏时回退默认值,原子写入。
/// </summary>
public sealed class ConfigStore
{
    private readonly string _path;

    /// <summary>
    /// 配置 JSON 的共享序列化选项:ConfigLocator 迁移校验与 ConfigStore 读写共用,
    /// 避免两份手工同步。WriteIndented 只影响写方向,反序列化行为不受影响。
    /// </summary>
    internal static readonly JsonSerializerOptions SharedJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public ConfigStore(string? path = null)
    {
        _path = path ?? ConfigLocator.Resolve();
    }

    public string ConfigPath => _path;

    public ServerConfig Load()
    {
        ServerConfig? config = null;
        try
        {
            if (File.Exists(_path))
            {
                config = JsonSerializer.Deserialize<ServerConfig>(File.ReadAllText(_path), SharedJsonOptions);
            }
        }
        catch
        {
            // 损坏 JSON → 回退默认;下次保存会覆盖。
        }

        config ??= ServerConfig.CreateDefault();
        config.Normalize();
        return config;
    }

    public void Save(ServerConfig config)
    {
        config.Normalize();
        var dir = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, SharedJsonOptions));
        File.Move(tmp, _path, overwrite: true);
    }
}
