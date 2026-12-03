using ORTools.Shared.Protocol;

namespace ORTools.Worker.IPC;

/// <summary>
/// Runs two background loops that push live game state to the UI:
///   - HP/SP every ~50ms via HpSpUpdate
///   - Character name, map, job, exp, weight every ~1s via CharacterUpdate
///
/// Starts when a client connects, stops when it disconnects or the app turns off.
/// Owned by WorkerCore.
/// </summary>
public sealed class StatePublisher : IDisposable
{
    private readonly Func<IIpcMessage, Task> _broadcastMsg;
    private readonly object _lock = new();
    private CancellationTokenSource? _cts;
    
    private HpSpUpdate? _lastHpSp;
    private CharacterUpdate? _lastCharacter;
    private CharacterInfoUpdate? _lastCharacterInfo;
    private int _lastEmblemPid;
    private uint _lastGuildId;
    private uint _lastEmblemId;
    private GuildEmblemUpdate? _lastGuildEmblem;

    // Preserves non-zero + bonus stats across brief teleport / map-load blanks (5s hold)
    private string _bonusCacheIdentity = string.Empty;
    private long _bonusCacheTick;
    private int[]? _cachedPrimaryBonuses;
    private (int atk, int matk, int def, int mdef, int flee, int aspd, int walk)? _cachedSecondaryBonuses;
    private const long BonusHoldMs = 5000;

    public event Action<string>? CharacterChanged;

    /// <param name="broadcast">
    /// Async delegate that sends one update; already wraps BroadcastAsync generically.
    /// </param>
    public StatePublisher(Func<IIpcMessage, Task> broadcast)
    {
        _broadcastMsg = broadcast;
    }

    public void Start()
    {
        lock (_lock)
        {
            var oldCts = _cts;
            oldCts?.Cancel();

            _cts = new CancellationTokenSource();
            var ct = _cts.Token;

            Task.Run(() => HpSpLoop(ct),      ct);
            Task.Run(() => CharacterLoop(ct), ct);

            oldCts?.Dispose();
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
        }
    }

    public void ClearCache()
    {
        _lastHpSp = null;
        _lastCharacter = null;
        _lastEmblemPid = 0;
        _lastGuildId = 0;
        _lastEmblemId = 0;
        _lastGuildEmblem = null;
    }

    public void Dispose() => Stop();

    // ── HP/SP loop — 50ms ─────────────────────────────────────────────────────

    private async Task HpSpLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var client = ClientSingleton.GetClient();
                if (client?.Process != null && !client.Process.HasExited && client.IsLoggedIn)
                {
                    var snap = client.ReadHpSp();
                    var newHpSp = new HpSpUpdate(
                        snap.CurrentHp, snap.MaxHp,
                        snap.CurrentSp, snap.MaxSp);
                    
                    if (_lastHpSp != newHpSp)
                    {
                        _lastHpSp = newHpSp;
                        await _broadcastMsg(newHpSp);
                    }
                }
            }
            catch (Exception ex) { DebugLogger.Debug($"[StatePublisher.HpSp] {ex.Message}"); }

            try { await Task.Delay(50, ct).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
        }
    }

    // ── Character loop — 1000ms ───────────────────────────────────────────────

    private async Task CharacterLoop(CancellationToken ct)
    {
        string lastReportedName = string.Empty;
        long lastStatsVersion = -1;
        long lastStatsSeconds = -1;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                long curStatsVersion = SessionStats.Version;
                long curStatsSeconds = SessionStats.GetActiveSeconds();
                if (curStatsVersion != lastStatsVersion || (SessionStats.IsActive && curStatsSeconds != lastStatsSeconds))
                {
                    lastStatsVersion = curStatsVersion;
                    lastStatsSeconds = curStatsSeconds;
                    await _broadcastMsg(SessionStats.BuildUpdate());
                }

                var client = ClientSingleton.GetClient();
                if (client?.Process != null && !client.Process.HasExited && client.IsLoggedIn)
                {
                    string name = client.ReadCharacterName() ?? "";

                    if (!string.IsNullOrEmpty(name) && name != lastReportedName)
                    {
                        lastReportedName = name;
                        byte slot = client.ReadCharacterSlot();
                        DebugLogger.Info($"[StatePublisher] Character Loaded: {name} (Slot: {slot + 1})");
                        CharacterChanged?.Invoke(name);
                    }

                    string map  = client.ReadCurrentMap()    ?? "";
                    var    job  = client.ReadJobBlock();
                    var (wCur, wMax) = client.ReadWeight();

                    if (job.HasValue)
                    {
                        var j      = job.Value;
                        string exp = j.ExpToLevel > 0
                            ? $"{(double)j.Exp / j.ExpToLevel * 100:0.00}%"
                            : "100%";

                        var statusesBuffer = client.ReadStatusBuffer();
                        var activeStatusesList = new List<string>();
                        if (statusesBuffer != null)
                        {
                            for (int i = 1; i < statusesBuffer.Length; i++)
                            {
                                if (StatusUtils.IsValidStatus(statusesBuffer[i]) && statusesBuffer[i] != 0)
                                {
                                    string statusName = Enum.GetName(typeof(EffectStatusIDs), statusesBuffer[i]) ?? $"UNKNOWN{statusesBuffer[i]}";
                                    activeStatusesList.Add(statusName);
                                }
                            }
                        }
                        string activeStatusesStr = string.Join(" ", activeStatusesList.Distinct());

                        var newChar = new CharacterUpdate(
                            Name: name, Map: map,
                            Level: j.Level, JobLevel: j.JobLevel,
                            JobId: j.JobId,
                            Exp: j.Exp, ExpToLevel: j.ExpToLevel,
                            WeightCur: wCur, WeightMax: wMax,
                            ActiveStatuses: activeStatusesStr);
                            
                        if (_lastCharacter != newChar)
                        {
                            _lastCharacter = newChar;
                            await _broadcastMsg(newChar);
                        }

                        uint zeny = client.ReadZeny();
                        string identity = $"{client.Process.Id}:{name}";
                        var newInfo = BuildStabilizedInfo(identity, j, zeny);

                        if (_lastCharacterInfo != newInfo)
                        {
                            _lastCharacterInfo = newInfo;
                            await _broadcastMsg(newInfo);
                        }
                    }

                    await UpdateGuildEmblemAsync(client);
                }
                else
                {
                    lastReportedName = string.Empty;
                    ClearBonusCache();
                    await ClearGuildEmblemAsync();
                    if (_lastCharacterInfo is { IsConnected: true })
                    {
                        _lastCharacterInfo = new CharacterInfoUpdate(
                            false,
                            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                            0, 0, 0, 0, 0, 0, 0, 0,
                            0, 0, 0, 0, 0, 0, 0, 0, 0);
                        await _broadcastMsg(_lastCharacterInfo);
                    }
                }
            }
            catch (Exception ex) { DebugLogger.Debug($"[StatePublisher.Character] {ex.Message}"); }

            try { await Task.Delay(1000, ct).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
        }
    }

    private void ClearBonusCache()
    {
        _bonusCacheIdentity = string.Empty;
        _cachedPrimaryBonuses = null;
        _cachedSecondaryBonuses = null;
    }

    private async Task UpdateGuildEmblemAsync(Client client)
    {
        var (guildId, emblemId) = client.ReadGuildEmblemIds();
        int pid = client.Process!.Id;

        if (guildId == 0 || emblemId == 0)
        {
            await ClearGuildEmblemAsync();
            return;
        }

        if (pid == _lastEmblemPid && guildId == _lastGuildId && emblemId == _lastEmblemId)
            return;

        var decoded = client.ReadGuildEmblem(guildId, emblemId);
        if (decoded == null)
            return;

        _lastEmblemPid = pid;
        _lastGuildId = guildId;
        _lastEmblemId = emblemId;
        _lastGuildEmblem = new GuildEmblemUpdate(guildId, emblemId, decoded.Width, decoded.Height, decoded.BgraPixels);
        await _broadcastMsg(_lastGuildEmblem);
    }

    private async Task ClearGuildEmblemAsync()
    {
        _lastEmblemPid = 0;
        _lastGuildId = 0;
        _lastEmblemId = 0;
        if (_lastGuildEmblem is { GuildId: > 0 } or { EmblemId: > 0 })
        {
            _lastGuildEmblem = new GuildEmblemUpdate(0, 0, 0, 0, null);
            await _broadcastMsg(_lastGuildEmblem);
        }
    }

    private CharacterInfoUpdate BuildStabilizedInfo(string identity, Client.JobSnapshot j, uint zeny)
    {
        if (_bonusCacheIdentity != identity)
        {
            _bonusCacheIdentity = identity;
            _cachedPrimaryBonuses = null;
            _cachedSecondaryBonuses = null;
        }

        long now = Environment.TickCount64;
        bool cacheValid = now - _bonusCacheTick <= BonusHoldMs;

        int strB = j.StrBonus, agiB = j.AgiBonus, vitB = j.VitBonus,
            intB = j.IntBonus, dexB = j.DexBonus, lukB = j.LukBonus;
        int atkB = j.AtkBonus, matkB = j.MatkBonus, defB = j.DefBonus,
            mdefB = j.MdefBonus, fleeB = j.FleeBonus;
        int aspd = j.Aspd, walk = j.WalkSpeed;

        bool primaryBlank = strB == 0 && agiB == 0 && vitB == 0 && intB == 0 && dexB == 0 && lukB == 0;
        bool secondaryBlank = atkB == 0 && matkB == 0 && defB == 0 && mdefB == 0 && fleeB == 0;

        if (primaryBlank && cacheValid && _cachedPrimaryBonuses is { Length: 6 } p)
        {
            strB = p[0]; agiB = p[1]; vitB = p[2]; intB = p[3]; dexB = p[4]; lukB = p[5];
        }
        else if (!primaryBlank)
        {
            _cachedPrimaryBonuses = new[] { strB, agiB, vitB, intB, dexB, lukB };
            _bonusCacheTick = now;
        }

        if (secondaryBlank && cacheValid && _cachedSecondaryBonuses is { } s)
        {
            atkB = s.atk; matkB = s.matk; defB = s.def; mdefB = s.mdef; fleeB = s.flee;
            if (aspd <= 0 && s.aspd > 0) aspd = s.aspd;
            if (walk <= 0 && s.walk > 0) walk = s.walk;
        }
        else if (!secondaryBlank)
        {
            _cachedSecondaryBonuses = (atkB, matkB, defB, mdefB, fleeB, aspd, walk);
            _bonusCacheTick = now;
        }

        return new CharacterInfoUpdate(
            IsConnected: true,
            StrBase: j.StrBase, StrBonus: strB,
            AgiBase: j.AgiBase, AgiBonus: agiB,
            VitBase: j.VitBase, VitBonus: vitB,
            IntBase: j.IntBase, IntBonus: intB,
            DexBase: j.DexBase, DexBonus: dexB,
            LukBase: j.LukBase, LukBonus: lukB,
            AtkBase: j.AtkBase, AtkBonus: atkB,
            MatkBase: j.MatkBase, MatkBonus: matkB,
            DefBase: j.DefBase, DefBonus: defB,
            MdefBase: j.MdefBase, MdefBonus: mdefB,
            Hit: j.Hit, Critical: j.Critical,
            FleeBase: j.FleeBase, FleeBonus: fleeB,
            Aspd: aspd, WalkSpeed: walk,
            StatusPoints: j.StatusPoints, SkillPoints: j.SkillPoints,
            Zeny: zeny);
    }
}
