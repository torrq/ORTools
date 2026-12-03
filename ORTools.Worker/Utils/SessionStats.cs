using ORTools.Shared.Protocol;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace ORTools.Worker;

/// <summary>
/// Thread-safe, in-memory session activity counters (reset on restart or user Reset).
/// Never persisted to profile JSON files.
/// </summary>
public static class SessionStats
{
    private static readonly ConcurrentDictionary<string, long> _hpPots = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, long> _spPots = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, long> _buffsCast = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, long> _debuffsCured = new(StringComparer.OrdinalIgnoreCase);

    private static long _totalHpPots;
    private static long _totalSpPots;
    private static long _totalBuffsCast;
    private static long _totalDebuffsCured;
    private static long _version;

    private static readonly object _timeLock = new();
    private static bool _isActive;
    private static long _accumulatedTicks;
    private static long _activeStartTimestamp;

    public static long Version => Interlocked.Read(ref _version);

    public static bool IsActive
    {
        get { lock (_timeLock) return _isActive; }
    }

    public static void NotifyTurnOn()
    {
        lock (_timeLock)
        {
            if (!_isActive)
            {
                _isActive = true;
                _activeStartTimestamp = Stopwatch.GetTimestamp();
            }
        }
        Interlocked.Increment(ref _version);
    }

    public static void NotifyTurnOff()
    {
        lock (_timeLock)
        {
            if (_isActive)
            {
                _accumulatedTicks += Stopwatch.GetTimestamp() - _activeStartTimestamp;
                _isActive = false;
            }
        }
        Interlocked.Increment(ref _version);
    }

    public static long GetActiveSeconds()
    {
        long ticks;
        lock (_timeLock)
        {
            ticks = _accumulatedTicks;
            if (_isActive)
                ticks += Stopwatch.GetTimestamp() - _activeStartTimestamp;
        }
        return (long)(ticks / (double)Stopwatch.Frequency);
    }

    public static void RecordHpPot(Keys key)
    {
        if (key == Keys.None) return;
        _hpPots.AddOrUpdate(key.ToString(), 1, (_, c) => c + 1);
        Interlocked.Increment(ref _totalHpPots);
        Interlocked.Increment(ref _version);
    }

    public static void RecordSpPot(Keys key)
    {
        if (key == Keys.None) return;
        _spPots.AddOrUpdate(key.ToString(), 1, (_, c) => c + 1);
        Interlocked.Increment(ref _totalSpPots);
        Interlocked.Increment(ref _version);
    }

    public static void RecordBuffCast(EffectStatusIDs status)
    {
        string name = BuffService.GetBuff(status)?.Name ?? status.ToString();
        _buffsCast.AddOrUpdate(name, 1, (_, c) => c + 1);
        Interlocked.Increment(ref _totalBuffsCast);
        Interlocked.Increment(ref _version);
    }

    public static void RecordDebuffCured(EffectStatusIDs status)
    {
        string name = BuffService.GetDebuffs().FirstOrDefault(b => b.EffectStatusID == status)?.Name
                      ?? status.ToString();
        RecordDebuffCured(name);
    }

    public static void RecordDebuffCured(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        _debuffsCured.AddOrUpdate(name, 1, (_, c) => c + 1);
        Interlocked.Increment(ref _totalDebuffsCured);
        Interlocked.Increment(ref _version);
    }

    public static void Reset()
    {
        _hpPots.Clear();
        _spPots.Clear();
        _buffsCast.Clear();
        _debuffsCured.Clear();
        Interlocked.Exchange(ref _totalHpPots, 0);
        Interlocked.Exchange(ref _totalSpPots, 0);
        Interlocked.Exchange(ref _totalBuffsCast, 0);
        Interlocked.Exchange(ref _totalDebuffsCured, 0);

        lock (_timeLock)
        {
            _accumulatedTicks = 0;
            if (_isActive)
                _activeStartTimestamp = Stopwatch.GetTimestamp();
        }

        Interlocked.Increment(ref _version);
    }

    public static SessionStatsUpdate BuildUpdate()
    {
        return new SessionStatsUpdate(
            TotalHpPots: Interlocked.Read(ref _totalHpPots),
            TotalSpPots: Interlocked.Read(ref _totalSpPots),
            TotalBuffsCast: Interlocked.Read(ref _totalBuffsCast),
            TotalDebuffsCured: Interlocked.Read(ref _totalDebuffsCured),
            ActiveSeconds: GetActiveSeconds(),
            HpPotsByKey: new Dictionary<string, long>(_hpPots, StringComparer.OrdinalIgnoreCase),
            SpPotsByKey: new Dictionary<string, long>(_spPots, StringComparer.OrdinalIgnoreCase),
            BuffsByName: new Dictionary<string, long>(_buffsCast, StringComparer.OrdinalIgnoreCase),
            DebuffsByName: new Dictionary<string, long>(_debuffsCured, StringComparer.OrdinalIgnoreCase));
    }
}
