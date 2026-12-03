using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ORTools.Shared.Protocol;
using ORTools.UI.Helpers;
using ORTools.UI.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;

namespace ORTools.UI.ViewModels;

public sealed record StatBreakdownItem(string Label, long Count);
public sealed record AltAStatRow(string Label, string BaseText, string? SignText = null, string? BonusText = null, bool IsAccent = false, bool IsNegative = false);

public sealed partial class StatsViewModel : ObservableObject
{
    private readonly WorkerService _worker;
    private CharacterInfoUpdate? _lastInfo;

    [ObservableProperty] private bool _hasCharacterInfo;
    [ObservableProperty] private bool _justCopiedInfo;
    [ObservableProperty] private string _statCommandsText = string.Empty;
    [ObservableProperty] private bool _hasStatCommands;
    [ObservableProperty] private bool _justCopiedCommands;

    public ObservableCollection<AltAStatRow> PrimaryStats { get; } = new();
    public ObservableCollection<AltAStatRow> CombatOffenseStats { get; } = new();
    public ObservableCollection<AltAStatRow> CombatDefenseStats { get; } = new();

    [ObservableProperty] private long _totalHpPots;
    [ObservableProperty] private long _totalSpPots;
    [ObservableProperty] private long _totalBuffsCast;
    [ObservableProperty] private long _totalDebuffsCured;
    [ObservableProperty] private string _sessionUptimeText = "00:00:00";

    public ObservableCollection<StatBreakdownItem> HpPotBreakdown { get; } = new();
    public ObservableCollection<StatBreakdownItem> SpPotBreakdown { get; } = new();
    public ObservableCollection<StatBreakdownItem> BuffBreakdown { get; } = new();
    public ObservableCollection<StatBreakdownItem> DebuffBreakdown { get; } = new();

    public bool HasHpPots => HpPotBreakdown.Count > 0;
    public bool HasSpPots => SpPotBreakdown.Count > 0;
    public bool HasBuffs => BuffBreakdown.Count > 0;
    public bool HasDebuffs => DebuffBreakdown.Count > 0;

    public StatsViewModel(WorkerService worker)
    {
        _worker = worker;
        _worker.SessionStatsReceived += OnStatsReceived;
        _worker.CharacterInfoReceived += OnCharacterInfoReceived;
    }

    private void OnCharacterInfoReceived(CharacterInfoUpdate u)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            _lastInfo = u.IsConnected ? u : null;
            HasCharacterInfo = u.IsConnected;
            PrimaryStats.Clear();
            CombatOffenseStats.Clear();
            CombatDefenseStats.Clear();

            if (!u.IsConnected)
            {
                StatCommandsText = string.Empty;
                HasStatCommands = false;
                return;
            }

            var cmds = new List<string>(6);
            void AddStatCmd(string name, int baseVal)
            {
                int add = Math.Clamp(baseVal, 1, 255) - 1;
                if (add > 0) cmds.Add($"/{name}+ {add}");
            }
            AddStatCmd("str", u.StrBase);
            AddStatCmd("agi", u.AgiBase);
            AddStatCmd("vit", u.VitBase);
            AddStatCmd("int", u.IntBase);
            AddStatCmd("dex", u.DexBase);
            AddStatCmd("luk", u.LukBase);
            StatCommandsText = string.Join(Environment.NewLine, cmds);
            HasStatCommands = cmds.Count > 0;

            PrimaryStats.Add(FormatPair("Str", u.StrBase, u.StrBonus, isAccent: true));
            PrimaryStats.Add(FormatPair("Agi", u.AgiBase, u.AgiBonus, isAccent: true));
            PrimaryStats.Add(FormatPair("Vit", u.VitBase, u.VitBonus, isAccent: true));
            PrimaryStats.Add(FormatPair("Int", u.IntBase, u.IntBonus, isAccent: true));
            PrimaryStats.Add(FormatPair("Dex", u.DexBase, u.DexBonus, isAccent: true));
            PrimaryStats.Add(FormatPair("Luk", u.LukBase, u.LukBonus, isAccent: true));

            CombatOffenseStats.Add(FormatPair("Atk", u.AtkBase, u.AtkBonus));
            CombatOffenseStats.Add(FormatPair("Matk", u.MatkBase, u.MatkBonus));
            CombatOffenseStats.Add(new AltAStatRow("Hit", u.Hit.ToString()));
            CombatOffenseStats.Add(new AltAStatRow("Critical", u.Critical.ToString()));
            CombatOffenseStats.Add(new AltAStatRow("Status Pt", u.StatusPoints.ToString(), IsAccent: u.StatusPoints > 0));
            CombatOffenseStats.Add(new AltAStatRow("Skill Pt", u.SkillPoints.ToString(), IsAccent: u.SkillPoints > 0));

            CombatDefenseStats.Add(FormatPair("Def", u.DefBase, u.DefBonus));
            CombatDefenseStats.Add(FormatPair("Mdef", u.MdefBase, u.MdefBonus));
            CombatDefenseStats.Add(FormatPair("Flee", u.FleeBase, u.FleeBonus));
            CombatDefenseStats.Add(new AltAStatRow("Aspd", u.Aspd.ToString(), IsAccent: true));
            CombatDefenseStats.Add(new AltAStatRow("Move Spd", u.WalkSpeed.ToString()));
            CombatDefenseStats.Add(new AltAStatRow("Zeny", $"{u.Zeny:N0} z"));
        });
    }

    private static AltAStatRow FormatPair(string label, int baseVal, int bonusVal, bool isAccent = false)
    {
        string sign = bonusVal < 0 ? "-" : "+";
        string bonusText = bonusVal < 0 ? Math.Abs((long)bonusVal).ToString() : bonusVal.ToString();
        return new AltAStatRow(label, baseVal.ToString(), sign, bonusText, IsAccent: isAccent, IsNegative: bonusVal < 0 || baseVal < 0);
    }

    private void OnStatsReceived(SessionStatsUpdate u)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            TotalHpPots = u.TotalHpPots;
            TotalSpPots = u.TotalSpPots;
            TotalBuffsCast = u.TotalBuffsCast;
            TotalDebuffsCured = u.TotalDebuffsCured;

            var ts = TimeSpan.FromSeconds(Math.Max(0, u.ActiveSeconds));
            SessionUptimeText = $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00}";

            SyncKeyBreakdown(HpPotBreakdown, u.HpPotsByKey);
            SyncKeyBreakdown(SpPotBreakdown, u.SpPotsByKey);
            SyncNameBreakdown(BuffBreakdown, u.BuffsByName);
            SyncNameBreakdown(DebuffBreakdown, u.DebuffsByName);

            OnPropertyChanged(nameof(HasHpPots));
            OnPropertyChanged(nameof(HasSpPots));
            OnPropertyChanged(nameof(HasBuffs));
            OnPropertyChanged(nameof(HasDebuffs));
        });
    }

    private static void SyncKeyBreakdown(ObservableCollection<StatBreakdownItem> target, Dictionary<string, long> source)
    {
        target.Clear();
        if (source == null) return;
        foreach (var kvp in source.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
        {
            string label = KeyToStringConverter.FormatKey(kvp.Key);
            target.Add(new StatBreakdownItem(label, kvp.Value));
        }
    }

    private static void SyncNameBreakdown(ObservableCollection<StatBreakdownItem> target, Dictionary<string, long> source)
    {
        target.Clear();
        if (source == null) return;
        foreach (var kvp in source.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
        {
            target.Add(new StatBreakdownItem(kvp.Key, kvp.Value));
        }
    }

    [RelayCommand]
    private async Task CopyInfoStats()
    {
        var u = _lastInfo;
        if (u is not { IsConnected: true }) return;

        static string FmtPair(int b, int bonus)
        {
            string sign = bonus < 0 ? "-" : "+";
            long absBonus = bonus < 0 ? Math.Abs((long)bonus) : bonus;
            return $"{b,4} {sign} {absBonus,-3}";
        }

        var sb = new StringBuilder();
        sb.AppendLine("[Primary Stats]");
        sb.AppendLine($"STR : {FmtPair(u.StrBase, u.StrBonus)}");
        sb.AppendLine($"AGI : {FmtPair(u.AgiBase, u.AgiBonus)}");
        sb.AppendLine($"VIT : {FmtPair(u.VitBase, u.VitBonus)}");
        sb.AppendLine($"INT : {FmtPair(u.IntBase, u.IntBonus)}");
        sb.AppendLine($"DEX : {FmtPair(u.DexBase, u.DexBonus)}");
        sb.AppendLine($"LUK : {FmtPair(u.LukBase, u.LukBonus)}");
        sb.AppendLine();
        sb.AppendLine("[Combat & Points]");
        sb.AppendLine($"ATK       : {FmtPair(u.AtkBase, u.AtkBonus)}");
        sb.AppendLine($"MATK      : {FmtPair(u.MatkBase, u.MatkBonus)}");
        sb.AppendLine($"DEF       : {FmtPair(u.DefBase, u.DefBonus)}");
        sb.AppendLine($"MDEF      : {FmtPair(u.MdefBase, u.MdefBonus)}");
        sb.AppendLine($"HIT       : {u.Hit,4}");
        sb.AppendLine($"CRIT      : {u.Critical,4}");
        sb.AppendLine($"FLEE      : {FmtPair(u.FleeBase, u.FleeBonus)}");
        sb.AppendLine($"ASPD      : {u.Aspd,4}");
        sb.AppendLine($"Move Spd  : {u.WalkSpeed,4}");
        sb.AppendLine($"Status Pt : {u.StatusPoints,4}");
        sb.AppendLine($"Skill Pt  : {u.SkillPoints,4}");
        sb.AppendLine($"Zeny      : {u.Zeny:N0} z");

        try
        {
            Clipboard.SetText(sb.ToString().TrimEnd());
            JustCopiedInfo = true;
            await Task.Delay(1500);
            JustCopiedInfo = false;
        }
        catch { }
    }

    [RelayCommand]
    private async Task CopyStatCommands()
    {
        if (string.IsNullOrEmpty(StatCommandsText)) return;
        try
        {
            Clipboard.SetText(StatCommandsText);
            JustCopiedCommands = true;
            await Task.Delay(1500);
            JustCopiedCommands = false;
        }
        catch { }
    }

    [RelayCommand]
    private void ResetStats()
    {
        _worker.Send(new ResetSessionStatsCommand());
    }
}
