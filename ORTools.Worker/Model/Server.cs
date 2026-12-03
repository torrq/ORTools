using System.IO;

namespace ORTools.Worker;

// ClientDTO is defined in Client.cs

internal static class Server
{
    private static readonly object _cityLock = new();
    private static HashSet<string>? _cityList;

    public static void Initialize()
    {
        try   { EnsureCitiesFileExists(); }
        catch (Exception ex) { DebugLogger.Error(ex, $"Failed to initialize {AppConfig.CitiesFile}"); }
    }

    private static void EnsureCitiesFileExists()
    {
        string path = AppConfig.CitiesFile;
        string dir  = System.IO.Path.GetDirectoryName(path)!;
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        if (!File.Exists(path) || string.IsNullOrWhiteSpace(File.ReadAllText(path)))
        {
            File.WriteAllText(path, JsonConvert.SerializeObject(AppConfig.DefaultCities, Formatting.Indented));
            DebugLogger.Info($"Created {path} with defaults");
        }
    }

        public static List<ClientDTO> GetLocalClients()
        {
            try
            {
                var clients = new List<ClientDTO>();

                void AddServer(Model.MemoryAddresses mem, string serverName, string serverDesc, int serverMode)
                {
                    clients.Add(new ClientDTO(
                        serverName,
                        serverDesc,
                        mem.HPBaseAddress.ToString("X8"),
                        mem.NameAddress.ToString("X8"),
                        mem.MapAddress.ToString("X8"),
                        mem.JobAddress.ToString("X8"),
                        mem.OnlineAddress.ToString("X8"),
                        serverMode
                    ));
                }

                AddServer(Model.MemoryAddresses.HighRate, "OSRO", "OsRO Highrate", 1);
                AddServer(Model.MemoryAddresses.MidRate, "OsRO Midrate", "OsRO Midrate", 0);
                return clients;
            }
        catch (Exception ex)
        {
            DebugLogger.Error(ex, "GetLocalClients failed");
            return new List<ClientDTO>();
        }
    }

    public static HashSet<string> GetCityList()
    {
        lock (_cityLock)
        {
            if (_cityList == null)
            {
                try
                {
                    string raw = File.Exists(AppConfig.CitiesFile)
                        ? File.ReadAllText(AppConfig.CitiesFile) : "";
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        _cityList = new HashSet<string>(AppConfig.DefaultCities, StringComparer.OrdinalIgnoreCase);
                    }
                    else
                    {
                        var list = JsonConvert.DeserializeObject<List<string>>(raw) ?? new List<string>();
                        _cityList = new HashSet<string>(list.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()), StringComparer.OrdinalIgnoreCase);
                    }
                }
                catch (Exception ex)
                {
                    DebugLogger.Error(ex, "GetCityList failed");
                    return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                }
            }
            return _cityList;
        }
    }

    public static List<string> GetCityListSorted()
    {
        return GetCityList().OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static void SaveCityList(IEnumerable<string> cities)
    {
        var cleaned = cities
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
            .ToList();

        lock (_cityLock)
        {
            string path = AppConfig.CitiesFile;
            string dir = System.IO.Path.GetDirectoryName(path)!;
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(cleaned, Formatting.Indented));
            File.Move(tmp, path, overwrite: true);
            _cityList = new HashSet<string>(cleaned, StringComparer.OrdinalIgnoreCase);
        }
    }

    public static void ResetCityListToDefault()
    {
        SaveCityList(AppConfig.DefaultCities);
    }
}
