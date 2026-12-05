namespace ORTools.Shared.Protocol;

// ── Worker → UI ───────────────────────────────────────────────────────────────

public sealed record WorkerReadyUpdate(string Version = "1.0") : IIpcMessage
;

public sealed record AppStateUpdate(bool IsOn, string ToggleKey, string AppTitle, int ServerMode = 1) : IIpcMessage
;

public sealed record ClientStateUpdate(bool Connected, string? ProcessName) : IIpcMessage
;

public sealed record HpSpUpdate(
    uint CurrentHp, uint MaxHp,
    uint CurrentSp, uint MaxSp) : IIpcMessage
;

public sealed record CharacterUpdate(
    string Name, string Map,
    uint Level, uint JobLevel, uint JobId,
    uint Exp, uint ExpToLevel,
    uint WeightCur, uint WeightMax,
    string ActiveStatuses) : IIpcMessage
;

public sealed record GuildEmblemUpdate(
    uint GuildId,
    uint EmblemId,
    int Width,
    int Height,
    byte[]? BgraPixels) : IIpcMessage
;

public sealed record CharacterInfoUpdate(
    bool IsConnected,
    int StrBase, int StrBonus,
    int AgiBase, int AgiBonus,
    int VitBase, int VitBonus,
    int IntBase, int IntBonus,
    int DexBase, int DexBonus,
    int LukBase, int LukBonus,
    int AtkBase, int AtkBonus,
    int MatkBase, int MatkBonus,
    int DefBase, int DefBonus,
    int MdefBase, int MdefBonus,
    int Hit, int Critical,
    int FleeBase, int FleeBonus,
    int Aspd, int WalkSpeed,
    uint StatusPoints, uint SkillPoints,
    uint Zeny) : IIpcMessage
;

public enum ProfileServerTag
{
    Unsorted = 0,
    HR = 1,
    MR = 2
}

public sealed record ProcessEntry(string Id, string DisplayName, int ServerMode = 1);

public sealed record ProcessListUpdate(List<ProcessEntry> Processes) : IIpcMessage
;

public sealed record ProfileTaggedEntry(string Name, ProfileServerTag Tag);

public sealed record ProfileListUpdate(
    List<string> Profiles,
    string CurrentProfile,
    Dictionary<string, List<string>>? LinkedCharacters = null,
    Dictionary<string, string>? ProfileHotkeys = null,
    bool AutoSwitchProfileByChar = true,
    Dictionary<string, ProfileMeta>? ProfileMeta = null,
    Dictionary<string, ProfileServerTag>? ProfileTags = null,
    bool HrCollapsed = false,
    bool MrCollapsed = false,
    bool UnsortedCollapsed = false,
    ProfileServerTag LastCreatedProfileTag = ProfileServerTag.HR,
    List<ProfileTaggedEntry>? TaggedProfiles = null,
    ProfileServerTag CurrentProfileTag = ProfileServerTag.HR) : IIpcMessage
;

public sealed record UnsortedProfilePromptUpdate(string ProfileName) : IIpcMessage
;

public sealed record BulkUnsortedProfilesPromptUpdate(int UnsortedCount, string ActiveProfileName, bool ActiveIsUnsorted) : IIpcMessage
;

public sealed record LogMessageUpdate(string Level, string Message) : IIpcMessage
;

public sealed record ErrorUpdate(string Message) : IIpcMessage
;

public sealed record NotificationUpdate(string Message, string Level = "Info") : IIpcMessage
;

// ── Autopot config (Worker → UI) ──────────────────────────────────────────────

public sealed record AutopotHPConfigUpdate(
    List<AutopotSlotData> Slots,
    int Delay,
    bool StopOnCriticalInjury) : IIpcMessage
;

public sealed record AutopotSPConfigUpdate(
    List<AutopotSlotData> Slots,
    int Delay) : IIpcMessage
;

public sealed record StatusRecoveryItemData(string Name, string Key, bool IsEnabled = true);

public sealed record StatusRecoveryConfigUpdate(
    List<StatusRecoveryItemData> Items,
    int Delay) : IIpcMessage
;

public sealed record SkillTimerSlotData(
    int Id,
    string Key,
    int Delay,
    int ClickMode,
    bool AltKey,
    bool Enabled);

public sealed record SkillTimerConfigUpdate(
    List<SkillTimerSlotData> Slots) : IIpcMessage
;

public sealed record DebuffRecoveryItemData(string Name, string Key, string IconName, bool IsEnabled = true);

public sealed record DebuffRecoveryConfigUpdate(
    List<DebuffRecoveryItemData> Items,
    int Delay) : IIpcMessage
;

public sealed record AutobuffSkillItemData(string Name, string DisplayName, string Key, string IconName, bool IsEnabled = true);

public sealed record AutobuffSkillGroupData(string GroupName, List<AutobuffSkillItemData> Items);

public sealed record AutobuffSkillConfigUpdate(
    List<AutobuffSkillGroupData> Groups,
    int Delay) : IIpcMessage
;

public sealed record AutobuffOrderItemData(string Name, string DisplayName, string Key, string ItemType, string IconName, bool IsEnabled = true);

public sealed record AutobuffOrderConfigUpdate(
    List<AutobuffOrderItemData> Items) : IIpcMessage
;

public sealed record AutobuffItemItemData(string Name, string DisplayName, string Key, string IconName, bool IsEnabled = true);

public sealed record AutobuffItemGroupData(string GroupName, List<AutobuffItemItemData> Items);

public sealed record AutobuffItemConfigUpdate(
    List<AutobuffItemGroupData> Groups,
    int Delay) : IIpcMessage
;

public sealed record SkillSpammerKeyData(string KeyName, bool ClickActive, bool IsIndeterminate);

public sealed record SkillSpammerConfigUpdate(
    List<SkillSpammerKeyData> Entries,
    int SpammerDelay,
    bool MouseFlick,
    bool NoShift,
    bool ToggleMode,
    string ToggleModeKey,
    int ClickDelay = 5) : IIpcMessage
;

public sealed record GlobalConfigUpdate(
    int SongRows,
    int MacroSwitchRows,
    int AtkDefRows,
    string DefaultToggleStateKey,
    bool DebugMode,
    bool DebugView,
    double DebugViewHeight,
    double DebugViewFontSize,
    bool DebugClientLog,
    bool DisableSystray,
    bool MinimizeToSystray,
    bool CloseToSystray,
    bool PauseWhenChatting,
    bool PauseWhenDead,
    bool ExitWithRo,
    bool AlwaysOnTop,
    bool AllowResizingWindow,
    bool ShowExpPerHour,
    bool CheckForUpdatesOnStartup,
    ThemeMode Theme,
    bool CustomThemeIsLight,
    string CustomThemeColor,
    HoldMultiKeyMode HoldMultiKeyMode = HoldMultiKeyMode.RoundRobinAll,
    AutopotPriorityMode AutopotPriorityMode = AutopotPriorityMode.LowestThresholdFirst,
    UpdateChannel UpdateChannel = UpdateChannel.Stable,
    string SkippedUpdateVersion = "",
    bool ShowGuildEmblem = true,
    SkillSpammerMode SkillSpammerMode = SkillSpammerMode.Default) : IIpcMessage
;

public sealed record SessionStatsUpdate(
    long TotalHpPots,
    long TotalSpPots,
    long TotalBuffsCast,
    long TotalDebuffsCured,
    long ActiveSeconds,
    Dictionary<string, long> HpPotsByKey,
    Dictionary<string, long> SpPotsByKey,
    Dictionary<string, long> BuffsByName,
    Dictionary<string, long> DebuffsByName) : IIpcMessage
;

public sealed record CityListUpdate(List<string> Cities) : IIpcMessage
;

public sealed record StatusLoggerConfigUpdate(
    bool LogToFile, int LogFrequency, string LogFileName,
    bool LogName, bool LogLevel, bool LogJobLevel, bool LogExp,
    bool LogHp, bool LogMaxHp, bool LogSp, bool LogMaxSp,
    bool LogWeight, bool LogMaxWeight, bool LogMap, bool LogStatuses
) : IIpcMessage
;

public sealed record ProfileSettingsUpdate(
    bool StopBuffsCity,
    bool SoundEnabled,
    bool StartAutoOffTimerOnEnable,
    bool ClearAutoOffTimerOnDisable,
    bool PauseAutoOffTimerOnDisable,
    bool KeepDeadClientInfo) : IIpcMessage
;

public sealed record AutoOffConfigUpdate(
    bool AutoOffOverweight,
    int AutoOffOverweightMode,
    string AutoOffKey1,
    string AutoOffKey2,
    bool AutoOffKillClient,
    bool SwitchAmmo,
    string Ammo1Key,
    string Ammo2Key,
    int AutoOffTime) : IIpcMessage
;

public sealed record AutoOffTimerStateUpdate(
    bool IsRunning,
    bool IsPaused,
    int SelectedMinutes,
    int RemainingSeconds,
    int RunningMinutes) : IIpcMessage
;

public sealed record TransferHelperConfigUpdate(
    string TransferKey) : IIpcMessage
;

// ── Macro Switch ──────────────────────────────────────────────────────────────

public record MacroSwitchStepData(
    string Key,
    int Delay,
    int ClickMode);

public record MacroSwitchChainData(
    int Id,
    string TriggerKey,
    List<MacroSwitchStepData> Steps);

public sealed record MacroSwitchConfigUpdate(
    List<MacroSwitchChainData> Chains) : IIpcMessage
;

// ── Macro Song ────────────────────────────────────────────────────────────────

public record MacroSongRowData(
    int Id,
    string TriggerKey,
    string AdaptationKey,
    string InstrumentKey,
    int Delay,
    List<string> Sequence);

public sealed record MacroSongConfigUpdate(
    List<MacroSongRowData> Rows) : IIpcMessage
;

// ── ATK x DEF ─────────────────────────────────────────────────────────────────

public record AtkDefRowData(
    int Id,
    string TriggerKey,
    int SpammerDelay,
    int SwitchDelay,
    bool Click,
    Dictionary<string, string> AtkKeys,
    Dictionary<string, string> DefKeys);

public sealed record AtkDefConfigUpdate(
    List<AtkDefRowData> Rows) : IIpcMessage
;
