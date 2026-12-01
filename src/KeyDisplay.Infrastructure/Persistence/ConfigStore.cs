using System.IO;
using System.Text.Json;
using System.Text.Encodings.Web;
using KeyDisplay.Core.Config;
using KeyDisplay.Infrastructure.Diagnostics;

namespace KeyDisplay.Infrastructure.Persistence;

/// <summary>
/// JSON 配置持久化：损坏文件自动备份（不静默重置）；原子写（temp+replace）防半截文件。
/// </summary>
public sealed class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }, // 枚举按名读写，坏值走异常→备份路径
    };

    private readonly string _dir;
    private readonly string _filePath;

    public string FilePath => _filePath;

    public ConfigStore(bool portable = false)
    {
        if (portable)
        {
            _dir = Path.Combine(AppContext.BaseDirectory, "data");
        }
        else
        {
            _dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeyDisplay");
        }
        _filePath = Path.Combine(_dir, "settings.json");
    }

    /// <summary>读配置；文件不存在→默认；解析失败→备份坏文件并用默认（坏文件保留取证）。</summary>
    public AppSettings Load()
    {
        if (!File.Exists(_filePath))
        {
            var def = AppSettings.CreateDefault();
            def.ClampValues();
            return def;
        }
        try
        {
            string json = File.ReadAllText(_filePath);
            AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (loaded is null)
                throw new InvalidDataException("反序列化结果为空");
            Migrate(loaded);
            loaded.ClampValues();
            return loaded;
        }
        catch (Exception ex)
        {
            SelfLog.Error("ConfigStore", "配置读取失败，已备份坏文件", ex);
            try
            {
                string bad = _filePath + ".bad-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                File.Move(_filePath, bad, overwrite: true);
            }
            catch (Exception moveEx)
            {
                SelfLog.Error("ConfigStore", "坏文件备份失败", moveEx);
            }
            return AppSettings.CreateDefault();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(_dir);
        string tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOptions));
        if (File.Exists(_filePath))
        {
            File.Replace(tmp, _filePath, destinationBackupFileName: null, ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(tmp, _filePath);
        }
    }

    /// <summary>版本迁移钩子：新版 schema 变更在此逐版升。</summary>
    private static void Migrate(AppSettings s)
    {
        if (s.SchemaVersion < 1)
            s.SchemaVersion = 1;
        // v1.0.9：旧版 ShowMouseWheel=false 表示「滚轮整体关闭」。拆成动画/徽章两个开关后，
        // 升级时同步关掉动画，保持升级前后表现一致；新配置默认 SchemaVersion=2 不受影响。
        if (s.SchemaVersion < 2)
        {
            if (!s.Behavior.ShowMouseWheel)
                s.Behavior.ShowWheelAnimation = false;
            s.SchemaVersion = 2;
        }
    }
}
