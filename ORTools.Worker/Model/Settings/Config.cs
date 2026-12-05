using System.IO;

namespace ORTools.Worker;

public class Config
{
    public bool   DebugMode                    { get; set; } = false;
    public bool   DebugView                    { get; set; } = false;
    public double DebugViewHeight              { get; set; } = AppConfig.DefaultDebugViewHeight;
    public double DebugViewFontSize            { get; set; } = AppConfig.DefaultDebugViewFontSize;
    public bool   DebugClientLog               { get; set; } = false;
    public bool   DisableSystray               { get; set; } = false;
    public bool   MinimizeToSystray            { get; set; } = false;
    public bool   CloseToSystray               { get; set; } = false;
    public string LastUsedProfile              { get; set; } = "Default";
    public bool   MiniMode                     { get; set; } = false;
    public int    SongRows                     { get; set; } = 4;
    public int    MacroSwitchRows              { get; set; } = 4;
    public int    AtkDefRows                   { get; set; } = 2;
    public string DefaultToggleStateKey        { get; set; } = "None";
    public bool   PauseWhenChatting            { get; set; } = true;
    public bool   PauseWhenDead                { get; set; } = false;
    public bool   ExitWithRo                   { get; set; } = false;
    public bool   AlwaysOnTop                  { get; set; } = false;
    public bool   AllowResizingWindow          { get; set; } = false;
    public bool   ShowExpPerHour               { get; set; } = false;
    public bool   ShowGuildEmblem              { get; set; } = true;
    public bool   CheckForUpdatesOnStartup     { get; set; } = true;
    [Newtonsoft.Json.JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    public Shared.Protocol.UpdateChannel UpdateChannel { get; set; } = AppConfig.preRelease
        ? Shared.Protocol.UpdateChannel.Beta
        : Shared.Protocol.UpdateChannel.Stable;
    public string SkippedUpdateVersion         { get; set; } = "";
    public Shared.Protocol.ThemeMode Theme     { get; set; } = Shared.Protocol.ThemeMode.BlueLight;
    public bool   CustomThemeIsLight           { get; set; } = AppConfig.DefaultCustomThemeIsLight;
    public string CustomThemeColor             { get; set; } = AppConfig.DefaultCustomThemeColor;
    [Newtonsoft.Json.JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    public Shared.Protocol.HoldMultiKeyMode HoldMultiKeyMode { get; set; } = Shared.Protocol.HoldMultiKeyMode.RoundRobinAll;
    [Newtonsoft.Json.JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    public Shared.Protocol.AutopotPriorityMode AutopotPriorityMode { get; set; } = Shared.Protocol.AutopotPriorityMode.LowestThresholdFirst;
    [Newtonsoft.Json.JsonConverter(typeof(TolerantSkillSpammerModeConverter))]
    public Shared.Protocol.SkillSpammerMode SkillSpammerMode { get; set; } = Shared.Protocol.SkillSpammerMode.Default;

    public bool AutoSwitchProfileByChar { get; set; } = true;
    public bool ProfilesHrCollapsed       { get; set; } = false;
    public bool ProfilesMrCollapsed       { get; set; } = false;
    public bool ProfilesUnsortedCollapsed { get; set; } = false;
    public bool SuppressBulkTagPrompt     { get; set; } = false;
    [Newtonsoft.Json.JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    public Shared.Protocol.ProfileServerTag LastCreatedProfileTag { get; set; } = Shared.Protocol.ProfileServerTag.HR;

    private Dictionary<string, string> _characterProfileMap = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> CharacterProfileMap
    {
        get => _characterProfileMap;
        set => _characterProfileMap = value != null
            ? new Dictionary<string, string>(value, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    private Dictionary<string, string> _profileHotkeys = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> ProfileHotkeys
    {
        get => _profileHotkeys;
        set => _profileHotkeys = value != null
            ? new Dictionary<string, string>(value, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    private Dictionary<string, Shared.Protocol.ProfileMeta> _profileMeta = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Shared.Protocol.ProfileMeta> ProfileMeta
    {
        get => _profileMeta;
        set => _profileMeta = value != null
            ? new Dictionary<string, Shared.Protocol.ProfileMeta>(value, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, Shared.Protocol.ProfileMeta>(StringComparer.OrdinalIgnoreCase);
    }
    
    public StatusLoggerConfig StatusLogger { get; set; } = new();
}

public class StatusLoggerConfig
{
    public bool LogToFile { get; set; } = false;
    public int LogFrequency { get; set; } = 10;
    
    public bool LogName { get; set; } = true;
    public bool LogLevel { get; set; } = true;
    public bool LogJobLevel { get; set; } = true;
    public bool LogExp { get; set; } = true;
    public bool LogHp { get; set; } = true;
    public bool LogMaxHp { get; set; } = true;
    public bool LogSp { get; set; } = true;
    public bool LogMaxSp { get; set; } = true;
    public bool LogWeight { get; set; } = true;
    public bool LogMaxWeight { get; set; } = true;
    public bool LogMap { get; set; } = true;
    public bool LogStatuses { get; set; } = true;
}

public static class ConfigGlobal
{
    private static readonly string ConfigFile = AppConfig.ConfigFile;
    private static Config? _config;

    /// <summary>True once Initialize() has completed at least once.</summary>
    public static bool IsLoaded => _config != null;

    public static void Initialize()
    {
        try
        {
            EnsureConfigFolderExists();
            EnsureConfigFileExists();
            LoadConfig();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ConfigGlobal] Failed to initialize: {ex.Message}");
        }
        finally
        {
            if (_config == null) _config = new Config();
        }
    }

    public static void EnsureConfigFolderExists()
    {
        if (!Directory.Exists(AppConfig.ConfigFolder))
            Directory.CreateDirectory(AppConfig.ConfigFolder);
    }

    private static void EnsureConfigFileExists()
    {
        if (!File.Exists(ConfigFile) || string.IsNullOrWhiteSpace(File.ReadAllText(ConfigFile)))
        {
            File.WriteAllText(ConfigFile,
                JsonConvert.SerializeObject(new Config(), Formatting.Indented));
        }
    }

    private static void LoadConfig()
    {
        try
        {
            string json = File.ReadAllText(ConfigFile);
            _config = JsonConvert.DeserializeObject<Config>(json) ?? new Config();
        }
        catch
        {
            _config = new Config();
        }
    }

    public static Config GetConfig()
    {
        if (_config == null) Initialize();
        return _config!;
    }

    public static void SaveConfig()
    {
        try
        {
            if (_config != null)
                File.WriteAllText(ConfigFile,
                    JsonConvert.SerializeObject(_config, Formatting.Indented));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ConfigGlobal] Save failed: {ex.Message}");
        }
    }
}

public class TolerantSkillSpammerModeConverter : Newtonsoft.Json.JsonConverter
{
    public override bool CanConvert(Type objectType) =>
        objectType == typeof(Shared.Protocol.SkillSpammerMode) || objectType == typeof(Shared.Protocol.SkillSpammerMode?);

    public override void WriteJson(Newtonsoft.Json.JsonWriter writer, object? value, Newtonsoft.Json.JsonSerializer serializer)
    {
        if (value is Shared.Protocol.SkillSpammerMode mode)
            writer.WriteValue(mode.ToString());
        else
            writer.WriteValue(Shared.Protocol.SkillSpammerMode.Default.ToString());
    }

    public override object? ReadJson(Newtonsoft.Json.JsonReader reader, Type objectType, object? existingValue, Newtonsoft.Json.JsonSerializer serializer)
    {
        if (reader.TokenType == Newtonsoft.Json.JsonToken.String)
        {
            var str = reader.Value?.ToString();
            if (string.Equals(str, "MouseBoost", StringComparison.OrdinalIgnoreCase))
                return Shared.Protocol.SkillSpammerMode.SpeedBoost;
            if (!string.IsNullOrWhiteSpace(str) && Enum.TryParse<Shared.Protocol.SkillSpammerMode>(str, ignoreCase: true, out var result))
                return result;
        }
        else if (reader.TokenType == Newtonsoft.Json.JsonToken.Integer && reader.Value != null)
        {
            int intVal = Convert.ToInt32(reader.Value);
            if (Enum.IsDefined(typeof(Shared.Protocol.SkillSpammerMode), intVal))
                return (Shared.Protocol.SkillSpammerMode)intVal;
        }
        return Shared.Protocol.SkillSpammerMode.Default;
    }
}
