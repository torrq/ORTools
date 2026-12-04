using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ORTools.Shared.Protocol;
using ORTools.UI.Services;
using System.Linq;

namespace ORTools.UI.ViewModels;

public partial class SpammerKeyViewModel : ObservableObject
{
    private readonly WorkerService _worker;

    public string KeyName { get; }
    public string ImagePath { get; }

    [ObservableProperty]
    private bool? _isCheckedState; // null = Indeterminate (No Click), true = Checked (With Click), false = Unchecked (Disabled)

    public bool SuppressCommands { get; set; }

    public SpammerKeyViewModel(WorkerService worker, string keyName, string imagePath, bool? initialState)
    {
        _worker = worker;
        KeyName = keyName;
        ImagePath = imagePath;
        _isCheckedState = initialState;
    }

    partial void OnIsCheckedStateChanged(bool? value)
    {
        if (SuppressCommands) return;
        bool clickActive = value == true;
        bool isIndeterminate = value == null;
        _ = _worker.SendAsync(new UpdateSkillSpammerEntryCommand(KeyName, clickActive, isIndeterminate));
    }
}

public partial class SkillSpammerViewModel : ObservableObject
{
    private readonly WorkerService _worker;
    private bool _suppressCommands = false;

    [ObservableProperty]
    private int _spammerDelay = 50;

    [ObservableProperty]
    private bool _mouseFlick;

    [ObservableProperty]
    private bool _noShift;

    [ObservableProperty]
    private bool _toggleMode;

    [ObservableProperty]
    private string _toggleModeKey = "None";

    [ObservableProperty]
    private int _spamMode = 1;

    [ObservableProperty]
    private int _clickDelay = 1;

    [ObservableProperty]
    private int _clickDelayStyle = 1;

    public bool IsClickStyleHold
    {
        get => ClickDelayStyle == 1;
        set { if (value && ClickDelayStyle != 1) ClickDelayStyle = 1; }
    }

    public bool IsClickStylePreClick
    {
        get => ClickDelayStyle == 2;
        set { if (value && ClickDelayStyle != 2) ClickDelayStyle = 2; }
    }

    public bool IsSpamMode1
    {
        get => SpamMode == 1;
        set { if (value && SpamMode != 1) SpamMode = 1; }
    }

    public bool IsSpamMode2
    {
        get => SpamMode == 2;
        set { if (value && SpamMode != 2) SpamMode = 2; }
    }

    public bool IsSpamMode3
    {
        get => SpamMode == 3;
        set { if (value && SpamMode != 3) SpamMode = 3; }
    }

    public bool IsSpamMode4
    {
        get => SpamMode == 4;
        set { if (value && SpamMode != 4) SpamMode = 4; }
    }

    private int _serverMode = ThemeService.ServerMode;

    [ObservableProperty]
    private string _mrQuestBannerVariant = "MrDark";

    [ObservableProperty]
    private string _hrQuestBannerVariant = "HrDark";

    public ObservableCollection<SpammerKeyViewModel> AllKeys { get; } = new();
    public ObservableCollection<SpammerKeyViewModel> FKeys { get; } = new();
    public ObservableCollection<SpammerKeyViewModel> NumKeys { get; } = new();
    public ObservableCollection<SpammerKeyViewModel> QKeys { get; } = new();
    public ObservableCollection<SpammerKeyViewModel> AKeys { get; } = new();
    public ObservableCollection<SpammerKeyViewModel> ZKeys { get; } = new();

    public SkillSpammerViewModel(WorkerService worker)
    {
        _worker = worker;
        
        InitializeKeyGrid();

        _worker.SkillSpammerConfigReceived += OnConfigReceived;
        _worker.AppStateReceived += OnAppState;
        ThemeService.ThemeApplied += UpdateQuestBanner;
        UpdateQuestBanner();
    }

    private void InitializeKeyGrid()
    {
        string[] fKeys = { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9" };
        string[] numKeys = { "D1", "D2", "D3", "D4", "D5", "D6", "D7", "D8", "D9" };
        string[] qKeys = { "Q", "W", "E", "R", "T", "Y", "U", "I", "O" };
        string[] aKeys = { "A", "S", "D", "F", "G", "H", "J", "K", "L" };
        string[] zKeys = { "Z", "X", "C", "V", "B", "N", "M" };

        foreach (var k in fKeys) { var vm = new SpammerKeyViewModel(_worker, k, $"/Assets/Icons/Key/key_{k.ToLower()}.png", false); FKeys.Add(vm); AllKeys.Add(vm); }
        foreach (var k in numKeys) { var vm = new SpammerKeyViewModel(_worker, k, $"/Assets/Icons/Key/key_{k.Substring(1)}.png", false); NumKeys.Add(vm); AllKeys.Add(vm); }
        foreach (var k in qKeys) { var vm = new SpammerKeyViewModel(_worker, k, $"/Assets/Icons/Key/key_{k.ToLower()}.png", false); QKeys.Add(vm); AllKeys.Add(vm); }
        foreach (var k in aKeys) { var vm = new SpammerKeyViewModel(_worker, k, $"/Assets/Icons/Key/key_{k.ToLower()}.png", false); AKeys.Add(vm); AllKeys.Add(vm); }
        foreach (var k in zKeys) { var vm = new SpammerKeyViewModel(_worker, k, $"/Assets/Icons/Key/key_{k.ToLower()}.png", false); ZKeys.Add(vm); AllKeys.Add(vm); }
    }

    private void OnAppState(AppStateUpdate u)
    {
        App.Current.Dispatcher.BeginInvoke(() =>
        {
            _serverMode = u.ServerMode;
            UpdateQuestBanner();
        });
    }

    private void UpdateQuestBanner()
    {
        string polarity = ThemeService.IsCurrentThemeLight ? "Light" : "Dark";
        MrQuestBannerVariant = $"Mr{polarity}";
        HrQuestBannerVariant = $"Hr{polarity}";
    }

    private void OnConfigReceived(SkillSpammerConfigUpdate config)
    {
        App.Current.Dispatcher.BeginInvoke(() =>
        {
            _suppressCommands = true;

            SpammerDelay = config.SpammerDelay;
            MouseFlick = config.MouseFlick;
            NoShift = config.NoShift;
            ToggleMode = config.ToggleMode;
            ToggleModeKey = config.ToggleModeKey;
            SpamMode = config.SpamMode is >= 1 and <= 4 ? config.SpamMode : 1;
            ClickDelay = Math.Clamp(config.ClickDelay, 0, 50);
            ClickDelayStyle = config.ClickDelayStyle is 1 or 2 ? config.ClickDelayStyle : 1;

            // Apply configuration
            var allKeys = AllKeys.ToList();
            
            foreach (var k in allKeys) k.SuppressCommands = true;

            foreach (var k in allKeys) k.IsCheckedState = false;

            foreach (var entry in config.Entries)
            {
                var vm = allKeys.FirstOrDefault(k => k.KeyName == entry.KeyName);
                if (vm != null)
                {
                    if (entry.IsIndeterminate) vm.IsCheckedState = null;
                    else if (entry.ClickActive) vm.IsCheckedState = true;
                    else vm.IsCheckedState = false;
                }
            }

            foreach (var k in allKeys) k.SuppressCommands = false;

            _suppressCommands = false;
        });
    }

    private void SendSettingsUpdate()
    {
        if (_suppressCommands) return;
        _ = _worker.SendAsync(new UpdateSkillSpammerSettingsCommand(
            SpammerDelay, MouseFlick, NoShift, ToggleMode, ToggleModeKey, SpamMode, ClickDelay, ClickDelayStyle));
    }

    partial void OnSpammerDelayChanged(int value) => SendSettingsUpdate();
    partial void OnMouseFlickChanged(bool value) => SendSettingsUpdate();
    partial void OnNoShiftChanged(bool value) => SendSettingsUpdate();
    partial void OnToggleModeChanged(bool value) => SendSettingsUpdate();
    partial void OnToggleModeKeyChanged(string value) => SendSettingsUpdate();
    partial void OnClickDelayChanged(int value) => SendSettingsUpdate();
    partial void OnClickDelayStyleChanged(int value)
    {
        OnPropertyChanged(nameof(IsClickStyleHold));
        OnPropertyChanged(nameof(IsClickStylePreClick));
        SendSettingsUpdate();
    }
    partial void OnSpamModeChanged(int value)
    {
        OnPropertyChanged(nameof(IsSpamMode1));
        OnPropertyChanged(nameof(IsSpamMode2));
        OnPropertyChanged(nameof(IsSpamMode3));
        OnPropertyChanged(nameof(IsSpamMode4));
        SendSettingsUpdate();
    }

    [RelayCommand]
    private void ListenForToggleKey()
    {
        // Simple listener behavior: Next key pressed becomes the toggle key
        // In a real WPF app, this would involve a dialog or capturing key input.
        // For now, since the legacy app allowed you to just type it in a TextBox, 
        // we might just bind a TextBox in the View to the ToggleModeKey property directly.
    }

    [RelayCommand]
    private void OpenQuestLink(string? serverSlug)
    {
        string slug = string.Equals(serverSlug, "mr", StringComparison.OrdinalIgnoreCase) ? "mr" : "hr";
        string url = $"https://torrq.github.io/osro-quests-{slug}/";
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
    }
}
