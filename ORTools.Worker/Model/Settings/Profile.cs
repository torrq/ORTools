using System.IO;
using Newtonsoft.Json.Linq;
using ORTools.Shared.Protocol;
using ORTools.Worker.Model.Tabs;

namespace ORTools.Worker;

public class Profile
{
    public string         Name            { get; set; } = "";
    public ConfigProfile  UserPreferences { get; set; } = new();
    public SkillSpammer   SkillSpammer    { get; set; } = new();
    public AutopotHP      AutopotHP       { get; set; } = new AutopotHP(AutopotHP.ACTION_NAME_AUTOPOT_HP);
    public AutopotSP      AutopotSP       { get; set; } = new AutopotSP(AutopotSP.ACTION_NAME_AUTOPOT_SP);
    public SkillTimer     SkillTimer      { get; set; } = new();
    public AutoBuffSkill  AutobuffSkill   { get; set; } = new AutoBuffSkill(AutoBuffSkill.ACTION_NAME_AUTOBUFFSKILL);
    public AutoBuffItem   AutobuffItem    { get; set; } = new AutoBuffItem(AutoBuffItem.ACTION_NAME_AUTOBUFFITEM);
    public StatusRecovery StatusRecovery  { get; set; } = new();
    public DebuffRecovery DebuffsRecovery { get; set; } = new DebuffRecovery("DebuffsRecovery");
    public MacroSong      SongMacro       { get; set; } = new();
    public MacroSwitch    MacroSwitch     { get; set; } = new MacroSwitch(MacroSwitch.ACTION_NAME_MACRO_SWITCH, MacroSwitchKey.TOTAL_MACRO_LANES);
    public TransferHelper TransferHelper  { get; set; } = new();
    public AtkDef         ATKDEFMode      { get; set; } = new AtkDef();
    public List<string>   UnifiedAutobuffOrder { get; set; } = new();

    public Profile() { }

    public Profile(string name)
    {
        Name = name;
        UserPreferences         = new ConfigProfile();
        UserPreferences.ConfigVersion = AppConfig.ConfigVersion;
        SkillSpammer            = new SkillSpammer();
        AutopotHP               = new AutopotHP(AutopotHP.ACTION_NAME_AUTOPOT_HP);
        AutopotSP               = new AutopotSP(AutopotSP.ACTION_NAME_AUTOPOT_SP);
        SkillTimer              = new SkillTimer();
        AutobuffSkill           = new AutoBuffSkill(AutoBuffSkill.ACTION_NAME_AUTOBUFFSKILL);
        AutobuffItem            = new AutoBuffItem(AutoBuffItem.ACTION_NAME_AUTOBUFFITEM);
        StatusRecovery          = new StatusRecovery();
        SongMacro               = new MacroSong();
        MacroSwitch             = new MacroSwitch(MacroSwitch.ACTION_NAME_MACRO_SWITCH, MacroSwitchKey.TOTAL_MACRO_LANES);
        ATKDEFMode              = new AtkDef();
        DebuffsRecovery         = new DebuffRecovery("DebuffsRecovery");
        TransferHelper          = new TransferHelper();
    }

    public void StartAll()
    {
        AutopotHP.Start(); AutopotSP.Start();
        SkillTimer.Start(); SkillSpammer.Start();
        StatusRecovery.Start(); AutobuffSkill.Start();
        AutobuffItem.Start(); DebuffsRecovery.Start();
        MacroSwitch.Start(); SongMacro.Start();
        TransferHelper.Start(); ATKDEFMode.Start();
    }

    public void StopAll()
    {
        AutopotHP.Stop(); AutopotSP.Stop();
        SkillTimer.Stop(); SkillSpammer.Stop();
        StatusRecovery.Stop(); AutobuffSkill.Stop();
        AutobuffItem.Stop(); DebuffsRecovery.Stop();
        MacroSwitch.Stop(); SongMacro.Stop();
        TransferHelper.Stop(); ATKDEFMode.Stop();
    }

    public static object GetByAction(dynamic obj, IAction action)
    {
        if (obj != null && obj[action.GetActionName()] != null)
            return obj[action.GetActionName()].ToString();
        return action.GetConfiguration();
    }

    public static List<(string Name, ProfileServerTag Tag)> ListAllTagged()
    {
        var result = new List<(string Name, ProfileServerTag Tag)>();
        void ScanDir(string dir, ProfileServerTag tag)
        {
            if (!Directory.Exists(dir)) return;
            var seenInDir = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.GetFiles(dir, "*.json"))
            {
                string fileName = Path.GetFileNameWithoutExtension(file);
                if (!string.IsNullOrWhiteSpace(fileName) && seenInDir.Add(fileName))
                {
                    result.Add((fileName, tag));
                }
            }
        }

        try
        {
            ScanDir(AppConfig.ProfileHrFolder, ProfileServerTag.HR);
            ScanDir(AppConfig.ProfileMrFolder, ProfileServerTag.MR);
            ScanDir(AppConfig.ProfileFolder, ProfileServerTag.Unsorted);
        }
        catch (Exception ex)
        {
            DebugLogger.Warning($"Profile.ListAllTagged: {ex.Message}");
        }
        return result;
    }

    public static Dictionary<string, ProfileServerTag> ListAllWithTags()
    {
        var result = new Dictionary<string, ProfileServerTag>(StringComparer.OrdinalIgnoreCase);
        void ScanDir(string dir, ProfileServerTag tag)
        {
            if (!Directory.Exists(dir)) return;
            foreach (string file in Directory.GetFiles(dir, "*.json"))
            {
                string fileName = Path.GetFileNameWithoutExtension(file);
                if (!string.IsNullOrWhiteSpace(fileName) && !result.ContainsKey(fileName))
                {
                    result[fileName] = tag;
                }
            }
        }

        try
        {
            if (AppConfig.IsHighRate)
            {
                ScanDir(AppConfig.ProfileHrFolder, ProfileServerTag.HR);
                ScanDir(AppConfig.ProfileMrFolder, ProfileServerTag.MR);
            }
            else
            {
                ScanDir(AppConfig.ProfileMrFolder, ProfileServerTag.MR);
                ScanDir(AppConfig.ProfileHrFolder, ProfileServerTag.HR);
            }
            ScanDir(AppConfig.ProfileFolder, ProfileServerTag.Unsorted);
        }
        catch (Exception ex)
        {
            DebugLogger.Warning($"Profile.ListAllWithTags: {ex.Message}");
        }
        return result;
    }

    public static List<string> ListInFolder(ProfileServerTag tag)
    {
        string dir = tag switch
        {
            ProfileServerTag.HR => AppConfig.ProfileHrFolder,
            ProfileServerTag.MR => AppConfig.ProfileMrFolder,
            _ => AppConfig.ProfileFolder
        };
        var result = new List<string>();
        try
        {
            if (!Directory.Exists(dir)) return result;
            foreach (string file in Directory.GetFiles(dir, "*.json"))
            {
                string fileName = Path.GetFileNameWithoutExtension(file);
                if (!string.IsNullOrWhiteSpace(fileName))
                    result.Add(fileName);
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Warning($"Profile.ListInFolder({tag}): {ex.Message}");
        }
        return result;
    }

    public static List<string> ListAll()
    {
        return ListAllWithTags().Keys
            .OrderBy(p => p == "Default" ? 0 : 1)
            .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

public static class ProfileSingleton
{
    private static volatile Profile _profile = new("Default");
    private static readonly object  _lock    = new();

    /// <summary>
    /// Sanitizes a user-supplied profile name by removing invalid filename characters
    /// and path traversal sequences.
    /// </summary>
    public static string SanitizeProfileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Default";

        var invalidChars = Path.GetInvalidFileNameChars();
        string sanitized = new string(name.Where(c => !invalidChars.Contains(c)).ToArray());

        sanitized = sanitized.Replace("..", "").Replace("/", "").Replace("\\", "").Trim('.', ' ');

        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "CON", "PRN", "AUX", "NUL",
          "COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9",
          "LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9" };
        if (reserved.Contains(sanitized)) return "Default";

        return string.IsNullOrWhiteSpace(sanitized) ? "Default" : sanitized;
    }

    public static void EnsureProfileFoldersExist()
    {
        if (!Directory.Exists(AppConfig.ProfileFolder))
            Directory.CreateDirectory(AppConfig.ProfileFolder);
        if (!Directory.Exists(AppConfig.ProfileHrFolder))
            Directory.CreateDirectory(AppConfig.ProfileHrFolder);
        if (!Directory.Exists(AppConfig.ProfileMrFolder))
            Directory.CreateDirectory(AppConfig.ProfileMrFolder);
    }

    public static string GetFolderForTag(ProfileServerTag tag) => tag switch
    {
        ProfileServerTag.HR => AppConfig.ProfileHrFolder,
        ProfileServerTag.MR => AppConfig.ProfileMrFolder,
        _                   => AppConfig.ProfileFolder
    };

    public static ProfileServerTag GetProfileTag(string profileName)
    {
        string safeName = SanitizeProfileName(profileName);
        var (first, second) = AppConfig.IsHighRate
            ? (ProfileServerTag.HR, ProfileServerTag.MR)
            : (ProfileServerTag.MR, ProfileServerTag.HR);
        if (File.Exists(GetProfileFilePath(safeName, first))) return first;
        if (File.Exists(GetProfileFilePath(safeName, second))) return second;
        return ProfileServerTag.Unsorted;
    }

    public static string GetProfileFilePath(string profileName, ProfileServerTag tag)
    {
        string safeName = SanitizeProfileName(profileName);
        string baseFolder = Path.GetFullPath(AppConfig.ProfileFolder);
        string targetFolder = Path.GetFullPath(GetFolderForTag(tag));
        string fullPath = Path.GetFullPath(Path.Combine(targetFolder, safeName + ".json"));

        if (!fullPath.StartsWith(baseFolder, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Security error: Invalid profile path attempted for name: '{profileName}'");
        }

        return fullPath;
    }

    /// <summary>
    /// Resolves the absolute JSON file path for a profile across HR, MR, and Unsorted folders,
    /// defaulting to the active ServerMode folder if it does not yet exist.
    /// </summary>
    public static string GetProfileFilePath(string profileName)
    {
        string safeName = SanitizeProfileName(profileName);
        var (first, second) = AppConfig.IsHighRate
            ? (ProfileServerTag.HR, ProfileServerTag.MR)
            : (ProfileServerTag.MR, ProfileServerTag.HR);

        string firstPath = GetProfileFilePath(safeName, first);
        if (File.Exists(firstPath)) return firstPath;

        string secondPath = GetProfileFilePath(safeName, second);
        if (File.Exists(secondPath)) return secondPath;

        string unsortedPath = GetProfileFilePath(safeName, ProfileServerTag.Unsorted);
        if (File.Exists(unsortedPath)) return unsortedPath;

        return firstPath;
    }

    public static void TagProfile(string profileName, ProfileServerTag targetTag, ProfileServerTag? sourceTag = null)
    {
        lock (_lock)
        {
            EnsureProfileFoldersExist();
            string safeName = SanitizeProfileName(profileName);
            string currentPath = sourceTag.HasValue
                ? GetProfileFilePath(safeName, sourceTag.Value)
                : GetProfileFilePath(safeName);
            string targetPath = GetProfileFilePath(safeName, targetTag);

            if (!File.Exists(currentPath))
                throw new Exception($"Profile '{safeName}' does not exist.");

            if (!string.Equals(currentPath, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                File.Move(currentPath, targetPath, overwrite: true);
            }
        }
    }

    public static int TagAllUnsorted(ProfileServerTag targetTag)
    {
        if (targetTag == ProfileServerTag.Unsorted) return 0;
        lock (_lock)
        {
            EnsureProfileFoldersExist();
            int moved = 0;
            foreach (string file in Directory.GetFiles(AppConfig.ProfileFolder, "*.json"))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (string.IsNullOrWhiteSpace(name)) continue;
                string safeName = SanitizeProfileName(name);
                string targetPath = GetProfileFilePath(safeName, targetTag);
                if (!string.Equals(file, targetPath, StringComparison.OrdinalIgnoreCase))
                {
                    File.Move(file, targetPath, overwrite: true);
                    moved++;
                }
            }
            return moved;
        }
    }

    private static T TryDeserialize<T>(dynamic rawObject, IAction action, T defaultValue)
    {
        try
        {
            string src = Profile.GetByAction(rawObject, action).ToString();
            return JsonConvert.DeserializeObject<T>(src) ?? defaultValue;
        }
        catch (Exception ex)
        {
            DebugLogger.Error(ex, $"Failed to deserialize {action.GetActionName()}");
            return defaultValue;
        }
    }

    public static void Load(string profileName, ProfileServerTag? tag = null)
    {
        lock (_lock)
        {
            try
            {
            string safeName = SanitizeProfileName(profileName);
            string filePath = tag.HasValue ? GetProfileFilePath(safeName, tag.Value) : GetProfileFilePath(safeName);
            if (!File.Exists(filePath))
            {
                if (tag.HasValue) Create(safeName, tag.Value);
                else Create(safeName);
                return;
            }

            // CRITICAL (Gotcha #8): Ensure we don't bleed state from the previously loaded profile.
            // Build into a local variable first so worker threads never see a half-loaded profile.
            // If missing sections in JSON fall back to defaults, they pull from this clean slate
            // instead of inheriting the ghost data of the last loaded profile.
            var loaded = new Profile(safeName);
            bool migrated = false;

            string  json      = File.ReadAllText(filePath);
            dynamic rawObject = JsonConvert.DeserializeObject(json)!;

            if (rawObject != null)
            {
                loaded.Name            = safeName;
                if (rawObject["UnifiedAutobuffOrder"] != null)
                {
                    loaded.UnifiedAutobuffOrder = rawObject["UnifiedAutobuffOrder"].ToObject<List<string>>();
                }
                loaded.UserPreferences = TryDeserialize(rawObject, loaded.UserPreferences, loaded.UserPreferences);
                loaded.SkillSpammer    = TryDeserialize(rawObject, loaded.SkillSpammer, loaded.SkillSpammer);
                loaded.AutopotHP       = TryDeserialize(rawObject, loaded.AutopotHP, loaded.AutopotHP);
                loaded.AutopotSP       = TryDeserialize(rawObject, loaded.AutopotSP, loaded.AutopotSP);

                try
                {
                    string src = Profile.GetByAction(rawObject, loaded.StatusRecovery).ToString();
                    loaded.StatusRecovery = new StatusRecovery();
                    loaded.StatusRecovery.LoadConfiguration(src);
                }
                catch (Exception ex)
                {
                    DebugLogger.Error(ex, "Failed to load StatusRecovery");
                    loaded.StatusRecovery = new StatusRecovery();
                }

                loaded.SkillTimer     = TryDeserialize(rawObject, loaded.SkillTimer, loaded.SkillTimer);
                try
                {
                    string absConfig = Profile.GetByAction(rawObject, loaded.AutobuffSkill).ToString();
                    if (!string.IsNullOrEmpty(absConfig)) loaded.AutobuffSkill.LoadConfiguration(absConfig);
                }
                catch (Exception ex)
                {
                    DebugLogger.Error(ex, "Failed to load AutobuffSkill");
                }
                if (loaded.AutobuffSkill.Delay < 0) loaded.AutobuffSkill.Delay = AppConfig.AutoBuffSkillsDefaultDelay;

                try
                {
                    string abiConfig = Profile.GetByAction(rawObject, loaded.AutobuffItem).ToString();
                    if (!string.IsNullOrEmpty(abiConfig)) loaded.AutobuffItem.LoadConfiguration(abiConfig);
                }
                catch (Exception ex)
                {
                    DebugLogger.Error(ex, "Failed to load AutobuffItem");
                }
                if (loaded.AutobuffItem.Delay < 0) loaded.AutobuffItem.Delay = AppConfig.AutoBuffItemsDefaultDelay;

                loaded.SongMacro      = TryDeserialize(rawObject, loaded.SongMacro, loaded.SongMacro);
                loaded.ATKDEFMode     = TryDeserialize(rawObject, loaded.ATKDEFMode, loaded.ATKDEFMode);
                loaded.MacroSwitch    = TryDeserialize(rawObject, loaded.MacroSwitch, loaded.MacroSwitch);
                loaded.TransferHelper = TryDeserialize(rawObject, loaded.TransferHelper, loaded.TransferHelper);
                try
                {
                    string drConfig = Profile.GetByAction(rawObject, loaded.DebuffsRecovery).ToString();
                    if (!string.IsNullOrEmpty(drConfig)) loaded.DebuffsRecovery.LoadConfiguration(drConfig);
                }
                catch (Exception ex)
                {
                    DebugLogger.Error(ex, "Failed to load DebuffsRecovery");
                }

                // Run legacy profile migrations
                migrated = ProfileMigrator.Migrate(loaded);

                // Ensure row counts match global config
                var config = ConfigGlobal.GetConfig();
                loaded.ATKDEFMode.EnsureCorrectRowCount(config.AtkDefRows);
                loaded.SongMacro.EnsureCorrectRowCount(config.SongRows);
                loaded.MacroSwitch.EnsureCorrectRowCount(config.MacroSwitchRows);
            }

            // Atomic swap — worker threads always see either the old or the fully-loaded profile
            _profile = loaded;

            if (migrated)
            {
                try
                {
                    SetConfiguration(_profile.ATKDEFMode);
                    SetConfiguration(_profile.UserPreferences);
                    SetConfiguration(_profile.SkillSpammer);
                    SetConfiguration(_profile.MacroSwitch);
                    SetConfiguration(_profile.StatusRecovery);
                    SetConfiguration(_profile.DebuffsRecovery);
                }
                catch (Exception ex)
                {
                    DebugLogger.Error(ex, $"Failed to persist migrated profile '{safeName}'");
                }
            }
        }
            catch (Exception ex)
            {
                DebugLogger.Error(ex, $"Failed to load profile '{profileName}'");
            }
        }
    }

    public static void ClearProfile(string profileName)
    {
        string safeName = SanitizeProfileName(profileName);
        if (safeName != _profile.Name)
            _profile = new Profile(safeName);
    }

    public static void Create(string profileName)
    {
        var defaultTag = AppConfig.IsHighRate ? ProfileServerTag.HR : ProfileServerTag.MR;
        Create(profileName, defaultTag);
    }

    public static void Create(string profileName, ProfileServerTag tag)
    {
        lock (_lock)
        {
            string safeName = SanitizeProfileName(profileName);
            string jsonFile = tag == ProfileServerTag.Unsorted
                ? GetProfileFilePath(safeName, ProfileServerTag.Unsorted)
                : GetProfileFilePath(safeName, tag);
            if (File.Exists(jsonFile)) return;
            try
            {
                EnsureProfileFoldersExist();
                ClearProfile(safeName);
                
                var config = ConfigGlobal.GetConfig();
                _profile.ATKDEFMode.EnsureCorrectRowCount(config.AtkDefRows);
                _profile.SongMacro.EnsureCorrectRowCount(config.SongRows);
                _profile.MacroSwitch.EnsureCorrectRowCount(config.MacroSwitchRows);

                File.WriteAllText(jsonFile,
                    JsonConvert.SerializeObject(_profile, Formatting.Indented));
            }
            catch (Exception ex) { DebugLogger.Error(ex, $"Failed to create profile '{safeName}'"); }
        }
    }

    public static void Delete(string profileName, ProfileServerTag? tag = null)
    {
        lock (_lock)
        {
            try 
            { 
                string safeName = SanitizeProfileName(profileName);
                if (safeName != "Default")
                {
                    string path = tag.HasValue ? GetProfileFilePath(safeName, tag.Value) : GetProfileFilePath(safeName);
                    if (File.Exists(path)) File.Delete(path);
                }
            }
            catch (Exception ex) { DebugLogger.Error(ex, $"Failed to delete '{profileName}'"); }
        }
    }

    public static void Rename(string oldName, string newName, ProfileServerTag? tagOverride = null)
    {
        lock (_lock)
        {
            string safeOld = SanitizeProfileName(oldName);
            string safeNew = SanitizeProfileName(newName);
            var tag = tagOverride ?? GetProfileTag(safeOld);
            string oldPath = tagOverride.HasValue ? GetProfileFilePath(safeOld, tag) : GetProfileFilePath(safeOld);
            string newPath = GetProfileFilePath(safeNew, tag);

            if (safeOld == "Default") throw new Exception("Cannot rename the Default profile.");
            if (!File.Exists(oldPath))  throw new Exception("Profile file does not exist.");
            if (File.Exists(newPath))   throw new Exception("A profile with that name already exists.");
            File.Move(oldPath, newPath);
            if (_profile.Name == safeOld) _profile.Name = safeNew;
        }
    }

    public static void Copy(string sourceProfile, string newProfileName, ProfileServerTag targetTag = ProfileServerTag.Unsorted, ProfileServerTag? sourceTag = null)
    {
        lock (_lock)
        {
            string safeSource = SanitizeProfileName(sourceProfile);
            string safeTarget = SanitizeProfileName(newProfileName);
            string sourcePath = sourceTag.HasValue ? GetProfileFilePath(safeSource, sourceTag.Value) : GetProfileFilePath(safeSource);
            var tag = targetTag != ProfileServerTag.Unsorted ? targetTag : (sourceTag ?? GetProfileTag(safeSource));
            string targetPath = GetProfileFilePath(safeTarget, tag);

            if (!File.Exists(sourcePath)) throw new Exception("Source profile does not exist.");
            if (File.Exists(targetPath))  throw new Exception("A profile with that name already exists.");
            File.Copy(sourcePath, targetPath);
        }
    }

    public static string Import(string sourceFilePath)
    {
        if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
            throw new Exception("Selected file does not exist.");

        var fi = new FileInfo(sourceFilePath);
        if (fi.Length > 5 * 1024 * 1024)
            throw new Exception("Profile file is too large (max 5 MB).");

        string content = File.ReadAllText(sourceFilePath);
        var parsed = JObject.Parse(content); // Validates JSON object structure
        if (parsed == null)
            throw new Exception("File is not a valid JSON profile.");

        lock (_lock)
        {
            EnsureProfileFoldersExist();

            string rawName = Path.GetFileNameWithoutExtension(sourceFilePath);
            string baseName = SanitizeProfileName(rawName);
            if (string.Equals(baseName, "Default", StringComparison.OrdinalIgnoreCase))
                baseName = "Imported";

            string candidate = baseName;
            int suffix = 1;
            while (File.Exists(GetProfileFilePath(candidate)))
            {
                candidate = SanitizeProfileName($"{baseName} ({suffix++})");
            }

            string targetPath = GetProfileFilePath(candidate);
            string tmpPath = targetPath + ".tmp";
            File.WriteAllText(tmpPath, parsed.ToString(Formatting.Indented));
            File.Move(tmpPath, targetPath, overwrite: true);
            return candidate;
        }
    }

    public static void Export(string profileName, string destinationPath, ProfileServerTag? tag = null)
    {
        if (string.IsNullOrWhiteSpace(destinationPath))
            throw new Exception("Invalid destination path.");

        lock (_lock)
        {
            string safeName = SanitizeProfileName(profileName);
            string sourcePath = tag.HasValue ? GetProfileFilePath(safeName, tag.Value) : GetProfileFilePath(safeName);
            if (!File.Exists(sourcePath))
                throw new Exception($"Profile '{safeName}' does not exist.");

            string? destDir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(destDir) && !Directory.Exists(destDir))
                Directory.CreateDirectory(destDir);

            File.Copy(sourcePath, destinationPath, overwrite: true);
        }
    }

    public static void SetConfiguration(IAction action)
    {
        if (_profile == null) return;
        string filePath = GetProfileFilePath(_profile.Name);
        lock (_lock)
        {
            try
            {
                if (!File.Exists(filePath)) Create(_profile.Name);
                string   json    = File.ReadAllText(filePath);
                var      jObj    = !string.IsNullOrEmpty(json)
                                    ? JsonConvert.DeserializeObject<JObject>(json)!
                                    : new JObject();
                jObj[action.GetActionName()] = JToken.Parse(action.GetConfiguration());
                
                string serializedJson = JsonConvert.SerializeObject(jObj, Formatting.Indented);
                string tmpPath = filePath + ".tmp";
                File.WriteAllText(tmpPath, serializedJson);
                File.Move(tmpPath, filePath, overwrite: true);
            }
            catch (Exception ex) { DebugLogger.Error(ex, $"SetConfiguration failed for '{action.GetActionName()}'"); }
        }
    }

    public static void SaveUnifiedAutobuffOrder()
    {
        if (_profile == null) return;
        string filePath = GetProfileFilePath(_profile.Name);
        lock (_lock)
        {
            try
            {
                if (!File.Exists(filePath)) Create(_profile.Name);
                string json = File.ReadAllText(filePath);
                var jObj = !string.IsNullOrEmpty(json)
                            ? JsonConvert.DeserializeObject<JObject>(json)!
                            : new JObject();
                jObj["UnifiedAutobuffOrder"] = Newtonsoft.Json.Linq.JArray.FromObject(_profile.UnifiedAutobuffOrder);
                
                string serializedJson = JsonConvert.SerializeObject(jObj, Formatting.Indented);
                string tmpPath = filePath + ".tmp";
                File.WriteAllText(tmpPath, serializedJson);
                File.Move(tmpPath, filePath, overwrite: true);
            }
            catch (Exception ex) { DebugLogger.Error(ex, "SaveUnifiedAutobuffOrder failed"); }
        }
    }

    public static Profile GetCurrent()
    {
        if (_profile == null) { Create("Default"); Load("Default"); }
        return _profile!;
    }
}
