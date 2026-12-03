using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ORTools.UI.Services;
using ORTools.UI.ViewModels;

namespace ORTools.UI.Helpers;

/// <summary>
/// Attached behavior applied via <c>KeyTextBoxStyle</c> and <c>AutobuffKeyTextBoxStyle</c>
/// that highlights keybind TextBoxes in red and surfaces a conflict tooltip whenever an
/// active keybind is shared across multiple features.
/// </summary>
public static class KeybindConflictHelper
{
    public static readonly DependencyProperty TrackProperty =
        DependencyProperty.RegisterAttached(
            "Track",
            typeof(bool),
            typeof(KeybindConflictHelper),
            new PropertyMetadata(false, OnTrackChanged));

    public static void SetTrack(DependencyObject element, bool value) => element.SetValue(TrackProperty, value);
    public static bool GetTrack(DependencyObject element) => (bool)element.GetValue(TrackProperty);

    public static readonly DependencyProperty HasConflictProperty =
        DependencyProperty.RegisterAttached(
            "HasConflict",
            typeof(bool),
            typeof(KeybindConflictHelper),
            new PropertyMetadata(false));

    public static void SetHasConflict(DependencyObject element, bool value) => element.SetValue(HasConflictProperty, value);
    public static bool GetHasConflict(DependencyObject element) => (bool)element.GetValue(HasConflictProperty);

    private static readonly object UnsetToolTipSentinel = new();

    private static readonly DependencyProperty SavedToolTipProperty =
        DependencyProperty.RegisterAttached(
            "SavedToolTip",
            typeof(object),
            typeof(KeybindConflictHelper),
            new PropertyMetadata(UnsetToolTipSentinel));

    private static readonly DependencyProperty HandlerProperty =
        DependencyProperty.RegisterAttached(
            "Handler",
            typeof(Action),
            typeof(KeybindConflictHelper),
            new PropertyMetadata(null));

    private static void OnTrackChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox tb) return;

        if ((bool)e.NewValue)
        {
            tb.Loaded += Tb_Loaded;
            tb.Unloaded += Tb_Unloaded;
            tb.TextChanged += Tb_TextChanged;
            if (tb.IsLoaded) AttachHandler(tb);
        }
        else
        {
            tb.Loaded -= Tb_Loaded;
            tb.Unloaded -= Tb_Unloaded;
            tb.TextChanged -= Tb_TextChanged;
            DetachHandler(tb);
        }
    }

    private static void Tb_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox tb)
        {
            AttachHandler(tb);
            UpdateConflictState(tb);
        }
    }

    private static void Tb_Unloaded(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox tb)
            DetachHandler(tb);
    }

    private static void Tb_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox tb && tb.IsLoaded)
            UpdateConflictState(tb);
    }

    private static void AttachHandler(TextBox tb)
    {
        if (tb.GetValue(HandlerProperty) is Action) return;
        Action handler = () =>
        {
            if (tb.IsLoaded)
                UpdateConflictState(tb);
        };
        tb.SetValue(HandlerProperty, handler);
        KeybindConflictService.ConflictsChanged += handler;
    }

    private static void DetachHandler(TextBox tb)
    {
        if (tb.GetValue(HandlerProperty) is Action handler)
        {
            KeybindConflictService.ConflictsChanged -= handler;
            tb.ClearValue(HandlerProperty);
        }
    }

    private static void UpdateConflictState(TextBox tb)
    {
        var (rawKey, isIgnored) = ResolveEffectiveKey(tb);
        string? conflictTip = isIgnored ? null : KeybindConflictService.Instance?.GetConflictTooltip(rawKey);

        if (conflictTip != null)
        {
            if (!GetHasConflict(tb))
            {
                object existingLocal = tb.ReadLocalValue(FrameworkElement.ToolTipProperty);
                tb.SetValue(SavedToolTipProperty, ReferenceEquals(existingLocal, DependencyProperty.UnsetValue) ? UnsetToolTipSentinel : existingLocal);
                SetHasConflict(tb, true);
            }
            tb.ToolTip = conflictTip;
        }
        else if (GetHasConflict(tb))
        {
            SetHasConflict(tb, false);
            object saved = tb.GetValue(SavedToolTipProperty);
            tb.ClearValue(SavedToolTipProperty);
            if (ReferenceEquals(saved, UnsetToolTipSentinel))
                tb.ClearValue(FrameworkElement.ToolTipProperty);
            else
                tb.ToolTip = saved;
        }
    }

    private static (string RawKey, bool IsIgnored) ResolveEffectiveKey(TextBox tb)
    {
        var be = BindingOperations.GetBindingExpression(tb, TextBox.TextProperty);
        object? source = be?.ResolvedSource;
        string? prop = be?.ResolvedSourcePropertyName;

        static bool IsValid(string? k) =>
            !string.IsNullOrWhiteSpace(k) && !k.Equals("None", StringComparison.OrdinalIgnoreCase);

        switch (source)
        {
            case SettingsViewModel:
                return ("None", true);
            case MainWindowViewModel mw:
                return (mw.ToggleKey, false);
            case ProfileItemViewModel p:
                return (p.Hotkey, false);
            case AutopotSlotViewModel ap:
                return (!ap.Enabled ? ("None", true) : (ap.Key, false));
            case SkillTimerSlotViewModel st:
                return !st.Enabled
                    ? ("None", true)
                    : (st.AltKey && IsValid(st.Key) ? $"Alt+{st.Key}" : st.Key, false);
            case AutobuffSkillItemViewModel abs:
                return (!abs.IsEnabled ? ("None", true) : (abs.Key, false));
            case AutobuffItemItemViewModel abi:
                return (!abi.IsEnabled ? ("None", true) : (abi.Key, false));
            case StatusRecoveryItemViewModel sr:
                return (!sr.IsEnabled ? ("None", true) : (sr.Key, false));
            case DebuffRecoveryItemViewModel dr:
                return (!dr.IsEnabled ? ("None", true) : (dr.Key, false));
            case SkillSpammerViewModel ss:
                return !ss.ToggleMode ? ("None", true) : (ss.ToggleModeKey, false);
            case MiscViewModel misc:
                return (misc.TransferKey, false);
            case AutoOffViewModel ao:
                if (prop == nameof(AutoOffViewModel.AutoOffKey1))
                    return (IsValid(ao.AutoOffKey1) ? $"Alt+{ao.AutoOffKey1}" : "None", false);
                if (prop == nameof(AutoOffViewModel.AutoOffKey2))
                    return (IsValid(ao.AutoOffKey2) ? $"Alt+{ao.AutoOffKey2}" : "None", false);
                return ("None", true);
            case MacroSongStepViewModel mss:
                return (mss.Key, false);
            case MacroSongRowViewModel msr:
                return prop switch
                {
                    nameof(MacroSongRowViewModel.TriggerKey) => (msr.TriggerKey, false),
                    nameof(MacroSongRowViewModel.AdaptationKey) => (msr.AdaptationKey, false),
                    nameof(MacroSongRowViewModel.InstrumentKey) => (msr.InstrumentKey, false),
                    _ => ("None", false)
                };
            case MacroSwitchStepViewModel msws:
                return (msws.Key, false);
            case MacroSwitchRowViewModel mswr:
                return (mswr.TriggerKey, false);
            case AtkDefRowViewModel ad:
                return prop switch
                {
                    nameof(AtkDefRowViewModel.SpammerKey) => (ad.SpammerKey, false),
                    nameof(AtkDefRowViewModel.AtkHead) => (ad.AtkHead, false),
                    nameof(AtkDefRowViewModel.AtkBody) => (ad.AtkBody, false),
                    nameof(AtkDefRowViewModel.AtkWeapon) => (ad.AtkWeapon, false),
                    nameof(AtkDefRowViewModel.AtkShield) => (ad.AtkShield, false),
                    nameof(AtkDefRowViewModel.AtkGarment) => (ad.AtkGarment, false),
                    nameof(AtkDefRowViewModel.AtkShoes) => (ad.AtkShoes, false),
                    nameof(AtkDefRowViewModel.DefHead) => (ad.DefHead, false),
                    nameof(AtkDefRowViewModel.DefBody) => (ad.DefBody, false),
                    nameof(AtkDefRowViewModel.DefWeapon) => (ad.DefWeapon, false),
                    nameof(AtkDefRowViewModel.DefShield) => (ad.DefShield, false),
                    nameof(AtkDefRowViewModel.DefGarment) => (ad.DefGarment, false),
                    nameof(AtkDefRowViewModel.DefShoes) => (ad.DefShoes, false),
                    _ => ("None", false)
                };
            default:
                return (tb.Text ?? "None", false);
        }
    }
}
