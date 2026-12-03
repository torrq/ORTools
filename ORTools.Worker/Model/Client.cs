

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms;

namespace ORTools.Worker
{
    public class ClientDTO
    {
        public int Index { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string HPAddress { get; set; }
        public string NameAddress { get; set; }
        public string MapAddress { get; set; }
        public string JobAdress { get; set; }
        public string OnlineAddress { get; set; }
        public int HPAddressPointer { get; set; }
        public int NameAddressPointer { get; set; }
        public int MapAddressPointer { get; set; }
        public int JobAddressPointer { get; set; }
        public int OnlineAddressPointer { get; set; }
        public int ServerMode { get; set; } = 1;

        public ClientDTO() { }

        public ClientDTO(string name, string description, string hpAddress, string nameAddress, string mapAddress, string jobAddress, string onlineAddress, int serverMode = 1)
        {
            this.Name = name;
            this.Description = description;
            this.HPAddress = hpAddress;
            this.NameAddress = nameAddress;
            this.MapAddress = mapAddress;
            this.JobAdress = jobAddress;
            this.OnlineAddress = onlineAddress;

            this.HPAddressPointer = Convert.ToInt32(hpAddress, 16);
            this.NameAddressPointer = Convert.ToInt32(nameAddress, 16);
            this.MapAddressPointer = Convert.ToInt32(mapAddress, 16);
            this.JobAddressPointer = Convert.ToInt32(jobAddress, 16);
            this.OnlineAddressPointer = Convert.ToInt32(onlineAddress, 16);
            this.ServerMode = serverMode;
        }
    }

    public sealed class ClientListSingleton
    {
        private static readonly List<Client> Clients = new List<Client>();
        private static readonly object _listLock = new();
        private static DateTime _lastCleanup = DateTime.MinValue;
        private static readonly TimeSpan _cleanupInterval = TimeSpan.FromSeconds(30);

        public static void AddClient(Client c)
        {
            lock (_listLock) { Clients.Add(c); }
        }

        public static void RemoveClient(Client c)
        {
            lock (_listLock) { Clients.Remove(c); }
        }

        public static List<Client> GetAll()
        {
            // Return a snapshot to prevent enumeration issues
            lock (_listLock) { return Clients.ToList(); }
        }

        private static CancellationTokenSource? _cleanupCts;

        public static void StartCleanupMonitor()
        {
            if (_cleanupCts != null) return;
            _cleanupCts = new CancellationTokenSource();
            var token = _cleanupCts.Token;
            Task.Run(async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        RemoveDeadClients();
                    }
                    catch (Exception ex)
                    {
                        DebugLogger.Debug($"[CleanupMonitor] error: {ex.Message}");
                    }
                    try { await Task.Delay(5000, token); }
                    catch (OperationCanceledException) { break; }
                }
            }, token);
        }

        public static void StopCleanupMonitor()
        {
            _cleanupCts?.Cancel();
            _cleanupCts?.Dispose();
            _cleanupCts = null;
        }

        public static event Action<Client>? OnClientRemoved;

        /// <summary>
        /// Removes clients whose processes have actually exited (not just having memory read issues).
        /// </summary>
        private static void RemoveDeadClients()
        {
            var deadClients = new List<Client>();

            lock (_listLock)
            {
                foreach (var client in Clients)
                {
                    try
                    {
                        // Only remove if process is truly null or has actually exited
                        if (client.Process == null)
                        {
                            deadClients.Add(client);
                            continue;
                        }

                        // Double check - only remove if process has actually exited
                        if (client.Process.HasExited)
                        {
                            deadClients.Add(client);
                        }
                    }
                    catch (Exception ex)
                    {
                        // If we can't check the process state, assume it's dead
                        DebugLogger.Debug($"Exception checking process state for {client.ProcessName}: {ex.Message}");
                        deadClients.Add(client);
                    }
                }

                foreach (var deadClient in deadClients)
                {
                    DebugLogger.Debug($"Removing dead client: {deadClient.ProcessName}");
                    Clients.Remove(deadClient);
                }
            }

            // Fire events and dispose outside the lock to avoid deadlocks
            foreach (var deadClient in deadClients)
            {
                OnClientRemoved?.Invoke(deadClient);
                deadClient.Dispose();
            }
        }

        public static bool ExistsByProcessName(string processName)
        {
            lock (_listLock) { return Clients.Exists(client => client.ProcessName == processName); }
        }

        // Check if any client is logged in
        public static bool IsLoggedIn()
        {
            lock (_listLock) { return Clients.Any(client => client.IsLoggedIn); }
        }

        // Check if a specific client is logged in by process name
        public static bool IsLoggedIn(string processName)
        {
            lock (_listLock)
            {
                Client? client = Clients.FirstOrDefault(c => c.ProcessName == processName);
                return client?.IsLoggedIn ?? false;
            }
        }

        // Get all logged in clients
        public static List<Client> GetLoggedInClients()
        {
            lock (_listLock) { return Clients.Where(client => client.IsLoggedIn).ToList(); }
        }

        // Force refresh login status cache for all clients
        public static void RefreshAllLoginStatus()
        {
            lock (_listLock)
            {
                foreach (Client client in Clients)
                {
                    client.RefreshLoginStatus();
                }
            }
        }
    }

    public sealed class ClientSingleton
    {
        private static volatile Client? client;
        private ClientSingleton(Client? client)
        {
            ClientSingleton.client = client;
        }

        public static ClientSingleton Instance(Client? client)
        {
            return new ClientSingleton(client);
        }

        public static void SetClient(Client? c)
        {
            client = c;
        }

        public static Client? GetClient()
        {
            return client;
        }

        public static bool IsForegroundWindowRelevant()
        {
            IntPtr fgWindow = Win32Interop.GetForegroundWindow();
            if (fgWindow == IntPtr.Zero) return false;

            Win32Interop.GetWindowThreadProcessId(fgWindow, out uint fgPid);
            
            // Check if the foreground window is our own UI process
            if (fgPid == (uint)Environment.ProcessId) return true;

            // Check if the foreground window is the game client we are attached to
            if (client?.Process != null)
            {
                if (fgPid == (uint)client.Process.Id) return true;
            }

            return false;
        }
    }

    public class Client : IDisposable
    {
        internal static readonly Encoding GameEncoding;

        static Client()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            try
            {
                GameEncoding = Encoding.GetEncoding(1252);
            }
            catch
            {
                try
                {
                    GameEncoding = Encoding.GetEncoding(0);
                }
                catch
                {
                    GameEncoding = Encoding.Latin1;
                }
            }
        }

        public Process Process { get; }

        public string ProcessName { get; private set; }
        private ProcessMemoryReader PMR { get; set; }
        public int CurrentNameAddress { get; set; }
        public int CurrentHPBaseAddress { get; set; }
        public int CurrentMapAddress { get; set; }
        public int CurrentJobAddress { get; set; }
        public int CurrentOnlineAddress { get; set; }
        public int ClientServerMode { get; private set; } = 1;
        public Model.MemoryAddresses Addresses => ClientServerMode == 1 ? Model.MemoryAddresses.HighRate : Model.MemoryAddresses.MidRate;
        private int StatusBufferAddress { get; set; }

        private readonly MapCache _mapCache = new();

        // Caching for login status
        private bool? _cachedLoginStatus = null;
        private DateTime _lastLoginStatusCheck = DateTime.MinValue;
        private readonly TimeSpan _loginStatusCacheTimeout = TimeSpan.FromMilliseconds(500); // Cache for 500ms

        // Process validity caching
        private bool? _cachedProcessValid = null;
        private DateTime _lastProcessValidCheck = DateTime.MinValue;
        private readonly TimeSpan _processValidCacheTimeout = TimeSpan.FromMilliseconds(1000); // Cache for 1 second

        private bool _disposed = false;

        private IntPtr _cachedMainWindowHandle = IntPtr.Zero;
        
        /// <summary>
        /// Cached access to the MainWindowHandle. Avoids slow Process queries on every tick.
        /// </summary>
        public IntPtr MainWindowHandle
        {
            get
            {
                if ((_cachedMainWindowHandle == IntPtr.Zero || !Win32Interop.IsWindow(_cachedMainWindowHandle)) && Process != null)
                {
                    try
                    {
                        Process.Refresh();
                        _cachedMainWindowHandle = Process.MainWindowHandle;
                    }
                    catch { }

                    if (_cachedMainWindowHandle == IntPtr.Zero || !Win32Interop.IsWindow(_cachedMainWindowHandle))
                    {
                        try
                        {
                            int targetPid = Process.Id;
                            IntPtr foundHwnd = IntPtr.Zero;
                            Win32Interop.EnumWindows((h, lParam) =>
                            {
                                Win32Interop.GetWindowThreadProcessId(h, out uint pid);
                                if (pid == targetPid && Win32Interop.IsWindow(h))
                                {
                                    if (Win32Interop.GetClientRect(h, out var rect))
                                    {
                                        int w = rect.Right - rect.Left;
                                        int hSize = rect.Bottom - rect.Top;
                                        if (w > 200 && hSize > 200)
                                        {
                                            foundHwnd = h;
                                            return false; // Stop enumeration
                                        }
                                    }
                                }
                                return true;
                            }, IntPtr.Zero);

                            if (foundHwnd != IntPtr.Zero)
                            {
                                _cachedMainWindowHandle = foundHwnd;
                            }
                        }
                        catch { }
                    }
                }
                return _cachedMainWindowHandle;
            }
        }

        /// <summary>
        /// Checks if the process is valid and accessible for memory operations.
        /// Only checks basic process state, not memory accessibility.
        /// </summary>
        public bool IsProcessRunning()
        {
            // Check if we have a valid cached value
            if (_cachedProcessValid.HasValue &&
                DateTime.Now - _lastProcessValidCheck < _processValidCacheTimeout)
            {
                return _cachedProcessValid.Value;
            }

            // Perform basic process validity check only
            bool isValid = false;
            try
            {
                if (Process != null && !Process.HasExited)
                {
                    isValid = true;
                }
            }
            catch (Exception ex)
            {
                DebugLogger.Debug($"IsProcessValid check failed for {ProcessName}: {ex.Message}");
                isValid = false;
            }
            
            if (!isValid)
            {
                _cachedMainWindowHandle = IntPtr.Zero;
            }

            // Update cache
            _cachedProcessValid = isValid;
            _lastProcessValidCheck = DateTime.Now;

            return isValid;
        }

        /// <summary>
        /// Safely reads a 4-byte unsigned integer from memory with error handling.
        /// This is an alternative to ReadMemory() for cases where you want graceful failure.
        /// </summary>
        private uint ReadMemorySafe(int address)
        {
            try
            {
                if (!IsProcessRunning() || address == 0)
                    return 0;

                // Use non-throwing version
                byte[] bytes = PMR.ReadProcessMemory((IntPtr)address, 4u, throwOnError: false);
                if (bytes == null || bytes.Length < 4)
                {
                    return 0;
                }
                return BitConverter.ToUInt32(bytes, 0);
            }
            catch (Exception ex)
            {
                DebugLogger.Debug($"ReadMemorySafe failed for {ProcessName}: {ex.Message}");
                _cachedProcessValid = false;
                return 0;
            }
        }

        private bool _forceOffline = false;

        public bool IsLoggedIn
        {
            get
            {
                if (_forceOffline) return false;

                if (Process == null || Process.HasExited)
                {
                    DebugLogger.Debug($"IsLoggedIn: Process is null or has exited for {ProcessName}.");
                    _cachedLoginStatus = false;
                    return _cachedLoginStatus.Value;
                }

                // Check if we have a valid cached value
                if (_cachedLoginStatus.HasValue &&
                    DateTime.Now - _lastLoginStatusCheck < _loginStatusCacheTimeout)
                {
                    return _cachedLoginStatus.Value;
                }

                // Read the login status from memory
                bool loginStatus = ReadLoginStatus();

                // Update cache
                _cachedLoginStatus = loginStatus;
                _lastLoginStatusCheck = DateTime.Now;

                return loginStatus;
            }
            set
            {
                if (value == false) _forceOffline = true;
                else _forceOffline = false;
            }
        }

        // Method to force refresh the login status cache
        public void RefreshLoginStatus()
        {
            _cachedLoginStatus = null;
            _lastLoginStatusCheck = DateTime.MinValue;
            _cachedProcessValid = null;
            _lastProcessValidCheck = DateTime.MinValue;
        }

        private bool ReadLoginStatus()
        {
            bool isLoggedIn = false;
            try
            {
                // HR
                if (ClientServerMode == 1)
                {
                    uint loginValue = ReadMemory(CurrentOnlineAddress);
                    isLoggedIn = loginValue > 0;
                    if (AppConfig.DebugMode && AppConfig.DebugClientLog) System.IO.File.AppendAllText("debug_client.txt", $"[{DateTime.Now:HH:mm:ss}] HR ReadLoginStatus: address=0x{CurrentOnlineAddress:X}, value={loginValue}, isLoggedIn={isLoggedIn}, hpBase=0x{CurrentHPBaseAddress:X}\n");
                    return isLoggedIn;
                }
                // MR
                else
                {
                    uint loginValue = ReadMemory(CurrentOnlineAddress);
                    isLoggedIn = loginValue == 3571961;
                    if (AppConfig.DebugMode && AppConfig.DebugClientLog) System.IO.File.AppendAllText("debug_client.txt", $"[{DateTime.Now:HH:mm:ss}] MR ReadLoginStatus: address=0x{CurrentOnlineAddress:X}, value={loginValue}, isLoggedIn={isLoggedIn}\n");
                    return isLoggedIn;
                }

            }
            catch (Exception ex)
            {
                if (AppConfig.DebugMode && AppConfig.DebugClientLog) System.IO.File.AppendAllText("debug_client.txt", $"[{DateTime.Now:HH:mm:ss}] Error ReadLoginStatus: {ex.Message}\n");
                DebugLogger.Debug($"Error reading login status for {ProcessName}: {ex.Message}");
                return false; // Assume not logged in if we can't read the value
            }
        }

        public Client(string processName, int currentHPBaseAddress, int currentNameAddress, int currentMapAddress, int currentJobAddress, int currentOnlineAddress)
        {
            this.CurrentNameAddress = currentNameAddress;
            this.CurrentHPBaseAddress = currentHPBaseAddress;
            this.CurrentMapAddress = currentMapAddress;
            this.CurrentJobAddress = currentJobAddress;
            this.CurrentOnlineAddress = currentOnlineAddress;
            this.ProcessName = processName;

            this.StatusBufferAddress = this.Addresses.GetStatusBufferAddress(this.CurrentHPBaseAddress);

            //CurrentJobAddress = currentJobAddress;
        }

        public Client(ClientDTO dto)
        {
            this.ProcessName = dto.Name;
            this.CurrentHPBaseAddress = Convert.ToInt32(dto.HPAddress, 16);
            this.CurrentNameAddress = Convert.ToInt32(dto.NameAddress, 16);
            this.CurrentMapAddress = Convert.ToInt32(dto.MapAddress, 16);
            this.CurrentJobAddress = Convert.ToInt32(dto.JobAdress, 16);
            this.CurrentOnlineAddress = Convert.ToInt32(dto.OnlineAddress, 16);
            this.ClientServerMode = dto.ServerMode;

            this.StatusBufferAddress = this.Addresses.GetStatusBufferAddress(this.CurrentHPBaseAddress);
        }

        public Client(string processName)
        {
            PMR = new ProcessMemoryReader();
            string rawProcessName = processName.Split(new string[] { ".exe - " }, StringSplitOptions.None)[0];
            string pidStr = processName.Split(new string[] { ".exe - " }, StringSplitOptions.None)[1].Split(' ')[0];
            int choosenPID = int.Parse(pidStr);

            foreach (Process process in Process.GetProcessesByName(rawProcessName))
            {
                if (choosenPID == process.Id)
                {
                    this.Process = process;
                    // OPEN handle with the process ID
                    PMR.OpenProcess(process.Id);

                    try
                    {
                        var dto = Server.GetLocalClients().FirstOrDefault(s => s.Name == rawProcessName) ?? throw new Exception();
                        this.CurrentHPBaseAddress = dto.HPAddressPointer;
                        this.CurrentNameAddress = dto.NameAddressPointer;
                        this.CurrentMapAddress = dto.MapAddressPointer;
                        this.CurrentJobAddress = dto.JobAddressPointer;
                        this.CurrentOnlineAddress = dto.OnlineAddressPointer;
                        this.ClientServerMode = dto.ServerMode;
                        
                        this.StatusBufferAddress = this.Addresses.GetStatusBufferAddress(this.CurrentHPBaseAddress);
                    }
                    catch
                    {
                        this.CurrentHPBaseAddress = 0;
                        this.CurrentNameAddress = 0;
                        this.CurrentMapAddress = 0;
                        this.CurrentJobAddress = 0;
                        this.CurrentOnlineAddress = 0;
                        this.StatusBufferAddress = 0;
                    }
                }
            }
        }

        // ── Bulk read helpers ─────────────────────────────────────────────────────

        /// <summary>
        /// HP/SP values captured in a single 16-byte read.
        /// Offsets: CurrentHp+0, MaxHp+4, CurrentSp+8, MaxSp+12.
        /// </summary>
        public struct HpSpSnapshot
        {
            public uint CurrentHp;
            public uint MaxHp;
            public uint CurrentSp;
            public uint MaxSp;

            /// <summary>Returns true when HP is below <paramref name="percent"/>% of max.</summary>
            public bool IsHpBelow(int percent) =>
                CurrentHp * 100 < (uint)percent * MaxHp;

            /// <summary>Returns true when SP is below <paramref name="percent"/>% of max.</summary>
            public bool IsSpBelow(int percent) =>
                CurrentSp * 100 < (uint)percent * MaxSp;
        }

        /// <summary>
        /// Reads CurrentHp, MaxHp, CurrentSp, MaxSp in a single 16-byte
        /// ReadProcessMemory call instead of four separate 4-byte calls.
        /// Returns a zeroed snapshot on failure.
        /// Also pushes the result into HpSpCache for the character info panel.
        /// </summary>
        public HpSpSnapshot ReadHpSp()
        {
            if (CurrentHPBaseAddress == 0) return default;
            byte[] bytes = PMR.ReadProcessMemory((IntPtr)CurrentHPBaseAddress, 16u, throwOnError: false);
            if (bytes == null || bytes.Length < 16) 
            {
                if (AppConfig.DebugMode && AppConfig.DebugClientLog) System.IO.File.AppendAllText("debug_client.txt", $"[{DateTime.Now:HH:mm:ss}] ReadHpSp FAILED: bytes is null or length < 16. CurrentHPBaseAddress=0x{CurrentHPBaseAddress:X}\n");
                return default;
            }
            var snap = new HpSpSnapshot
            {
                CurrentHp = BitConverter.ToUInt32(bytes, 0),
                MaxHp     = BitConverter.ToUInt32(bytes, 4),
                CurrentSp = BitConverter.ToUInt32(bytes, 8),
                MaxSp     = BitConverter.ToUInt32(bytes, 12),
            };
            if (AppConfig.DebugMode && AppConfig.DebugClientLog) System.IO.File.AppendAllText("debug_client.txt", $"[{DateTime.Now:HH:mm:ss}] ReadHpSp SUCCESS: HP={snap.CurrentHp}/{snap.MaxHp}, SP={snap.CurrentSp}/{snap.MaxSp}\n");
            HpSpCache.Push(snap);
            return snap;
        }

        /// <summary>
        /// Job/level/exp values captured in a single read spanning
        /// CurrentJobAddress+0 through CurrentJobAddress+(12*4)=+48 bytes (13 uint slots).
        /// Slot layout differs by ServerMode — see ReadCurrentLevel/Exp for offsets.
        /// </summary>
        public struct JobSnapshot
        {
            private readonly uint[] _slots;
            private readonly int _mode;

            public JobSnapshot(uint[] slots, int mode) { _slots = slots; _mode = mode; }

            private int Shift => _mode == 1 ? 0 : -1;
            private uint U(int hrSlot) => _slots[hrSlot + Shift];
            private int S(int hrSlot) => unchecked((int)_slots[hrSlot + Shift]);

            public uint JobId        => _slots[0];
            public uint Exp          => U(2);
            public uint ExpToLevel   => U(4);
            public uint Level        => U(10);
            public uint StatusPoints => U(11);
            public uint JobLevel     => U(12);
            public uint SkillPoints  => U(13);

            public int StrBonus => S(17);
            public int AgiBonus => S(18);
            public int VitBonus => S(19);
            public int IntBonus => S(20);
            public int DexBonus => S(21);
            public int LukBonus => S(22);

            public int StrBase => S(23);
            public int AgiBase => S(24);
            public int VitBase => S(25);
            public int IntBase => S(26);
            public int DexBase => S(27);
            public int LukBase => S(28);

            public int AspdRaw   => S(35);
            public int Aspd      => (2000 - AspdRaw) / 10;
            public int AtkBase   => S(36);
            public int AtkBonus  => S(37);
            public int DefBase   => S(39);
            public int DefBonus  => S(40);
            public int MdefBase  => S(41);
            public int MatkBonus => S(42);
            public int MatkBase  => S(43);
            public int MdefBonus => S(44);
            public int Hit       => S(45);
            public int FleeBase  => S(46);
            public int Critical  => S(47);
            public int FleeBonus => S(48);
            public int WalkSpeed => S(51);
        }

        /// <summary>
        /// Reads job/level/exp and Alt+A stats in a single 224-byte ReadProcessMemory call.
        /// Returns null on failure.
        /// </summary>
        public JobSnapshot? ReadJobBlock()
        {
            if (CurrentJobAddress == 0) return null;
            const int slotCount = 56;
            byte[] bytes = PMR.ReadProcessMemory((IntPtr)CurrentJobAddress, (uint)(slotCount * 4), throwOnError: false);
            if (bytes == null || bytes.Length < slotCount * 4)
            {
                if (AppConfig.DebugMode && AppConfig.DebugClientLog) System.IO.File.AppendAllText("debug_client.txt", $"[{DateTime.Now:HH:mm:ss}] ReadJobBlock FAILED: bytes is null or length < {slotCount * 4}. CurrentJobAddress=0x{CurrentJobAddress:X}\n");
                return null;
            }
            var slots = new uint[slotCount];
            for (int i = 0; i < slotCount; i++)
                slots[i] = BitConverter.ToUInt32(bytes, i * 4);
            var snap = new JobSnapshot(slots, ClientServerMode);
            if (AppConfig.DebugMode && AppConfig.DebugClientLog) System.IO.File.AppendAllText("debug_client.txt", $"[{DateTime.Now:HH:mm:ss}] ReadJobBlock SUCCESS: Level={snap.Level}, JobLevel={snap.JobLevel}, Exp={snap.Exp}/{snap.ExpToLevel}\n");
            return snap;
        }

        public uint ReadZeny()
        {
            int addr = this.Addresses.ZenyAddress;
            if (addr == 0) return 0;
            return ReadMemorySafe(addr);
        }


        /// (MAX_BUFF_LIST_INDEX_SIZE × 4 bytes) instead of one call per index.
        /// Returns null on failure; otherwise an array of length MAX_BUFF_LIST_INDEX_SIZE.
        /// </summary>
        // ── Status buffer ─────────────────────────────────────────────────────
        public uint[] ReadStatusBuffer()
        {
            var cached = StatusBufferCache.Latest;
            if (cached != null) return cached;

            if (StatusBufferAddress == 0) return null;
            int count = Constants.MAX_BUFF_LIST_INDEX_SIZE;
            byte[] bytes = PMR.ReadProcessMemory((IntPtr)StatusBufferAddress, (uint)(count * 4), throwOnError: false);
            if (bytes == null || bytes.Length < count * 4) return null;
            var result = new uint[count];
            for (int i = 0; i < count; i++)
                result[i] = BitConverter.ToUInt32(bytes, i * 4);
            StatusBufferCache.Push(result);
            return result;
        }

        // ── Individual reads (kept for single-value use-cases) ────────────────
        private string ReadMemoryAsString(int address)
        {
            // use the convenience overload (no out param)
            byte[] bytes = PMR.ReadProcessMemory((IntPtr)address, 40u, throwOnError: false);
            if (bytes == null) 
            {
                if (AppConfig.DebugMode && AppConfig.DebugClientLog) System.IO.File.AppendAllText("debug_client.txt", $"[{DateTime.Now:HH:mm:ss}] ReadMemoryAsString FAILED: bytes is null. address=0x{address:X}\n");
                return "";
            }
            int len = Array.IndexOf(bytes, (byte)0);
            if (len < 0) len = bytes.Length;
            string val = GameEncoding.GetString(bytes, 0, len);
            if (AppConfig.DebugMode && AppConfig.DebugClientLog) System.IO.File.AppendAllText("debug_client.txt", $"[{DateTime.Now:HH:mm:ss}] ReadMemoryAsString SUCCESS: address=0x{address:X}, val='{val}'\n");
            return val;
        }

        private uint ReadMemory(int address)
        {
            // use the convenience overload
            byte[] bytes = PMR.ReadProcessMemory((IntPtr)address, 4u);
            return BitConverter.ToUInt32(bytes, 0);
        }

        public bool IsHpBelow(int percent)
        {
            return ReadCurrentHp() * 100 < percent * ReadMaxHp();
        }

        public bool IsSpBelow(int percent)
        {
            return ReadCurrentSp() * 100 < percent * ReadMaxSp();
        }

        public uint ReadCurrentHp()
        {
            return ReadMemory(this.CurrentHPBaseAddress);
        }

        public uint ReadCurrentSp()
        {
            return ReadMemory(this.CurrentHPBaseAddress + 8);
        }

        public uint ReadMaxHp()
        {
            return ReadMemory(this.CurrentHPBaseAddress + 4);
        }

        public string ReadCharacterName()
        {
            return ReadMemoryAsString(this.CurrentNameAddress);
        }

        public byte ReadCharacterSlot()
        {
            return (byte)ReadMemory(this.Addresses.CharacterSlotAddress);
        }

        public (uint guildId, uint emblemId) ReadGuildEmblemIds()
        {
            int addr = this.Addresses.GuildIdAddress;
            if (addr == 0) return (0, 0);
            byte[] bytes = PMR.ReadProcessMemory((IntPtr)addr, 8u, throwOnError: false);
            if (bytes == null || bytes.Length < 8) return (0, 0);
            uint guildId = BitConverter.ToUInt32(bytes, 0);
            uint emblemId = BitConverter.ToUInt32(bytes, 4);
            return (guildId, emblemId);
        }

        internal Model.GuildEmblemReader.DecodedEmblem? ReadGuildEmblem(uint guildId, uint emblemId)
        {
            string? exePath = null;
            try { exePath = Process?.MainModule?.FileName; } catch { }
            return Model.GuildEmblemReader.ReadEmblem(PMR, this.Addresses.TexMgrAddress, exePath, guildId, emblemId);
        }

        public string ReadCurrentMap()
        {
            return ReadMemoryAsString(this.CurrentMapAddress);
        }

        // Shared 1-second map cache — all macro threads call this instead of ReadCurrentMap()
        // so at most one RPM read per second regardless of how many macros are running.
        public string ReadCurrentMapCached()
        {
            return _mapCache.GetCachedMap(ReadCurrentMap);
        }

        /// <summary>
        /// Returns true if a text input box (chat, search, etc.) is currently active.
        /// When true, macros should not send keys to avoid interrupting typing.
        /// Returns false on HR (address unknown) so behaviour is unchanged there.
        /// Logs a debug message when the state changes (0→1 or 1→0) to aid address verification.
        /// </summary>
        /// <summary>
        /// Reads current and max weight in a single 8-byte RPM call.
        /// MaxWeight is at WeightAddress-4 (E8BB24), current at WeightAddress (E8BB28).
        /// Returns (0, 0) on HR where addresses are unknown.
        /// </summary>
        public (uint current, uint max) ReadWeight()
        {
            int addr = this.Addresses.MaxWeightAddress;
            if (addr == 0) return (0, 0);
            byte[] bytes = PMR.ReadProcessMemory((IntPtr)addr, 8u, throwOnError: false);
            if (bytes == null || bytes.Length < 8) 
            {
                if (AppConfig.DebugMode && AppConfig.DebugClientLog) System.IO.File.AppendAllText("debug_client.txt", $"[{DateTime.Now:HH:mm:ss}] ReadWeight FAILED: bytes is null or length < 8. addr=0x{addr:X}\n");
                return (0, 0);
            }
            uint max     = BitConverter.ToUInt32(bytes, 0);
            uint current = BitConverter.ToUInt32(bytes, 4);
            if (AppConfig.DebugMode && AppConfig.DebugClientLog) System.IO.File.AppendAllText("debug_client.txt", $"[{DateTime.Now:HH:mm:ss}] ReadWeight SUCCESS: weight={current}/{max}\n");
            return (current, max);
        }

        /// <summary>
        /// Returns true when the player has a text input box focused (chat, search, etc.).
        /// Only byte 0 at TextInputActiveAddress is checked — b0=0x01 means active.
        /// Returns false on HR where the address is unknown.
        /// </summary>
        /// <summary>
        /// Returns true when the character is dead (HP == 1 in RO).
        /// Uses HpSpCache so no extra RPM call is needed.
        /// </summary>
        public bool IsDead()
        {
            if (!ConfigGlobal.GetConfig().PauseWhenDead) return false;
            var snap = HpSpCache.Latest;
            if (!snap.IsValid || snap.Snapshot.MaxHp == 0) return false;
            return snap.Snapshot.CurrentHp == 1;
        }

        private bool _cachedTextInputActive;
        private long _lastTextInputCheckTick;
        private readonly byte[] _textInputBuffer = new byte[4];
        private readonly object _textInputLock = new();

        public bool IsTextInputActive()
        {
            if (!ConfigGlobal.GetConfig().PauseWhenChatting) return false;
            int addr = this.Addresses.TextInputActiveAddress;
            if (addr == 0) return false;
            long now = Environment.TickCount64;
            if (now - Volatile.Read(ref _lastTextInputCheckTick) < 15)
            {
                return Volatile.Read(ref _cachedTextInputActive);
            }

            lock (_textInputLock)
            {
                now = Environment.TickCount64;
                if (now - _lastTextInputCheckTick < 15)
                {
                    return _cachedTextInputActive;
                }

                PMR.ReadProcessMemory((IntPtr)addr, 4u, _textInputBuffer, out int bytesRead);
                bool active = bytesRead >= 1 && _textInputBuffer[0] != 0;

                // Fallback: check g_windowMgr.focusWnd for a focused UIEditCtrl (e.g. login User ID / Password)
                if (!active)
                {
                    int focusPtrAddr = this.Addresses.FocusWndPtr;
                    uint editVtable = this.Addresses.EditCtrlVtable;
                    if (focusPtrAddr != 0 && editVtable != 0)
                    {
                        PMR.ReadProcessMemory((IntPtr)focusPtrAddr, 4u, _textInputBuffer, out int fRead);
                        if (fRead >= 4)
                        {
                            uint focusWnd = BitConverter.ToUInt32(_textInputBuffer, 0);
                            if (focusWnd >= 0x10000)
                            {
                                PMR.ReadProcessMemory((IntPtr)focusWnd, 4u, _textInputBuffer, out int vRead);
                                if (vRead >= 4 && BitConverter.ToUInt32(_textInputBuffer, 0) == editVtable)
                                {
                                    active = true;
                                }
                            }
                        }
                    }
                }

                Volatile.Write(ref _cachedTextInputActive, active);
                Volatile.Write(ref _lastTextInputCheckTick, now);
                return active;
            }

        }

        // Fixed coordinates addresses (MR only — HR unknown)

        public uint ReadMaxSp()
        {
            return ReadMemory(this.Addresses.GetMaxSpAddress(this.CurrentHPBaseAddress));
        }

        public uint ReadCurrentJob()
        {
            return ReadMemory(this.CurrentJobAddress);
        }

        public uint ReadCurrentExp()
        {
            return ReadMemory(this.Addresses.GetExpAddress(this.CurrentJobAddress));
        }

        public uint ReadCurrentExpToLevel()
        {
            return ReadMemory(this.Addresses.GetExpToLevelAddress(this.CurrentJobAddress));
        }

        public uint ReadCurrentLevel()
        {
            return ReadMemory(this.Addresses.GetLevelAddress(this.CurrentJobAddress));
        }

        public uint ReadCurrentJobLevel()
        {
            return ReadMemory(this.Addresses.GetJobLevelAddress(this.CurrentJobAddress));
        }

        public uint CurrentBuffStatusCode(int effectStatusIndex)
        {
            return ReadMemory(this.Addresses.GetBuffStatusAddress(this.StatusBufferAddress, effectStatusIndex));
        }

        public Client GetClientByProcess(string processName)
        {
            foreach (Client c in ClientListSingleton.GetAll())
            {
                if (c.ProcessName == processName)
                {
                    uint hpBaseValue = ReadMemory(c.CurrentHPBaseAddress);
                    if (hpBaseValue > 0) return c;
                }
            }
            return null;
        }

        public bool Matches(ClientDTO dto)
        {
            if (dto == null) return false;
            return ProcessName == dto.Name &&
                   CurrentHPBaseAddress == dto.HPAddressPointer &&
                   CurrentNameAddress == dto.NameAddressPointer &&
                   CurrentJobAddress == dto.JobAddressPointer &&
                   CurrentOnlineAddress == dto.OnlineAddressPointer;
        }

        public static Client FromDTO(ClientDTO dto)
        {
            return ClientListSingleton.GetAll().FirstOrDefault(c => c.Matches(dto));
        }



        public void Kill()
        {
            try
            {
                if (this.Process != null && !this.Process.HasExited)
                {
                    this.Process.Kill();
                    DebugLogger.Info($"Successfully killed client process: {this.Process.ProcessName} (PID: {this.Process.Id})");
                }
                else
                {
                    DebugLogger.Info("Process was already exited or null.");
                }
            }
            catch (Exception ex)
            {
                DebugLogger.Info($"Failed to kill client process: {ex.Message}");
            }
        }

        /// <summary>
        /// Disposes the client and releases all resources.
        /// </summary>
        public void Dispose()
        {
            if (!_disposed)
            {
                try
                {
                    PMR?.Dispose();
                    Process?.Dispose();
                }
                catch (Exception ex)
                {
                    DebugLogger.Debug($"Error disposing client {ProcessName}: {ex.Message}");
                }
                finally
                {
                    _disposed = true;
                }
            }
        }
    }

    /// <summary>
    /// Shared, lock-free cache for the most recent HP/SP snapshot.
    /// Written on every ReadHpSp() call (macro threads); read by CharacterInfo timer.
    /// </summary>
    /// <summary>
    /// Shared status buffer cache. Threads share one RPM read per TTL window.
    /// Call Invalidate() after casting to force a fresh read next cycle.
    /// </summary>
    public static class StatusBufferCache
    {
        private const long TTL_TICKS = 500_000; // 50ms

        private static volatile uint[] _buffer = null;
        private static long _timestamp = 0;

        public static void Push(uint[] buffer)
        {
            _buffer = buffer;
            System.Threading.Interlocked.Exchange(ref _timestamp, DateTime.UtcNow.Ticks);
        }

        public static uint[] Latest
        {
            get
            {
                long age = DateTime.UtcNow.Ticks - System.Threading.Interlocked.Read(ref _timestamp);
                return age < TTL_TICKS ? _buffer : null;
            }
        }

        public static void Invalidate()
        {
            System.Threading.Interlocked.Exchange(ref _timestamp, 0);
        }
    }

    public static class HpSpCache
    {
        private static volatile HpSpCacheEntry _entry = new HpSpCacheEntry();

        public static void Push(Client.HpSpSnapshot snap)
        {
            _entry = new HpSpCacheEntry { Snapshot = snap, Timestamp = DateTime.UtcNow };
        }

        /// <summary>Returns the cached snapshot and its age. Returns null if never populated.</summary>
        public static HpSpCacheEntry Latest => _entry;

        public class HpSpCacheEntry
        {
            public Client.HpSpSnapshot Snapshot;
            public DateTime Timestamp;
            public bool IsValid => Timestamp != default;
        }
    }
}