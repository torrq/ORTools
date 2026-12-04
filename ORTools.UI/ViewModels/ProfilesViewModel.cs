using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using ORTools.Shared.Protocol;
using ORTools.UI.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;

namespace ORTools.UI.ViewModels;

public partial class ProfileItemViewModel : ObservableObject
{
    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    private bool _isCurrent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHotkey))]
    private string _hotkey = "None";

    public bool HasHotkey => !string.IsNullOrWhiteSpace(Hotkey) && !Hotkey.Equals("None", StringComparison.OrdinalIgnoreCase);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    private string _note = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasColor))]
    private string _color = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUnsorted))]
    private ProfileServerTag _serverTag = ProfileServerTag.Unsorted;

    public bool IsUnsorted => ServerTag == ProfileServerTag.Unsorted;

    public bool HasNote => !string.IsNullOrWhiteSpace(Note);
    public bool HasColor => !string.IsNullOrWhiteSpace(Color);

    public ObservableCollection<string> LinkedCharacters { get; } = new();

    public bool HasLinkedCharacters => LinkedCharacters.Count > 0;
    public string LinkedCharactersSummary => string.Join(", ", LinkedCharacters);

    public void SyncLinkedCharacters(IEnumerable<string>? linkedChars)
    {
        var sorted = linkedChars?.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>();
        if (LinkedCharacters.SequenceEqual(sorted, StringComparer.Ordinal))
            return;

        LinkedCharacters.Clear();
        foreach (var c in sorted)
            LinkedCharacters.Add(c);

        OnPropertyChanged(nameof(HasLinkedCharacters));
        OnPropertyChanged(nameof(LinkedCharactersSummary));
    }

    public ProfileItemViewModel(string name, bool isCurrent, string hotkey, IEnumerable<string>? linkedChars, string note = "", string color = "", ProfileServerTag serverTag = ProfileServerTag.Unsorted)
    {
        _name = name;
        _isCurrent = isCurrent;
        _hotkey = string.IsNullOrWhiteSpace(hotkey) ? "None" : hotkey;
        _note = note ?? "";
        _color = color ?? "";
        _serverTag = serverTag;
        if (linkedChars != null)
        {
            foreach (var c in linkedChars.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                LinkedCharacters.Add(c);
        }
    }
}

public partial class ProfilesViewModel : ObservableObject
{
    private readonly WorkerService _worker;
    private readonly IDialogService _dialogService;
    private bool _suppressUpdates;
    private bool _isNoteDirty;
    private string? _dirtyProfileName;
    private string _dirtyNoteText = "";
    private string _dirtyNoteColor = "";
    private string _savedSelectedNote = "";
    private ProfileServerTag _lastCreatedProfileTag = ProfileServerTag.HR;

    /// <summary>
    /// Raised when the selected profile's note changes from profile selection or external reload,
    /// allowing the view's unbound NoteTextBox to sync cleanly when not focused.
    /// </summary>
    public event Action? SelectedNoteSyncRequested;

    [ObservableProperty]
    private ObservableCollection<ProfileItemViewModel> _profileList = new();

    public ObservableCollection<ProfileItemViewModel> HrProfiles { get; } = new();
    public ObservableCollection<ProfileItemViewModel> MrProfiles { get; } = new();
    public ObservableCollection<ProfileItemViewModel> UnsortedProfiles { get; } = new();

    public bool HasUnsortedProfiles => UnsortedProfiles.Count > 0;

    [ObservableProperty] private bool _isHrExpanded = true;
    [ObservableProperty] private bool _isMrExpanded = true;
    [ObservableProperty] private bool _isUnsortedExpanded = true;

    partial void OnIsHrExpandedChanged(bool value)
    {
        if (!_suppressUpdates) _worker.Send(new SetProfileGroupCollapsedCommand(ProfileServerTag.HR, !value));
    }

    partial void OnIsMrExpandedChanged(bool value)
    {
        if (!_suppressUpdates) _worker.Send(new SetProfileGroupCollapsedCommand(ProfileServerTag.MR, !value));
    }

    partial void OnIsUnsortedExpandedChanged(bool value)
    {
        if (!_suppressUpdates) _worker.Send(new SetProfileGroupCollapsedCommand(ProfileServerTag.Unsorted, !value));
    }

    [ObservableProperty]
    private string _currentProfile = "Default";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedProfile))]
    private ProfileItemViewModel? _selectedProfile;

    public bool HasSelectedProfile => SelectedProfile != null;

    [ObservableProperty]
    private bool _autoSwitchProfileByChar = true;

    [ObservableProperty]
    private string _activeCharacterName = "";

    [ObservableProperty]
    private string _selectedProfileNote = "";

    [ObservableProperty]
    private string _selectedProfileColor = "";

    public string[] PresetColors { get; } =
    {
        "#EF4444", "#F97316", "#EAB308", "#10B981",
        "#06B6D4", "#3B82F6", "#8B5CF6", "#EC4899"
    };

    public ProfilesViewModel(WorkerService worker, IDialogService dialogService)
    {
        _worker = worker;
        _dialogService = dialogService;
        _worker.ProfileListReceived += OnProfileList;
        _worker.CharacterReceived += OnCharacterReceived;
    }

    private void OnCharacterReceived(CharacterUpdate u)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (!string.IsNullOrWhiteSpace(u.Name))
                ActiveCharacterName = u.Name;
        });
    }

    private void OnProfileList(ProfileListUpdate u)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            _suppressUpdates = true;
            try
            {
                var previouslySelected = SelectedProfile != null
                    ? (SelectedProfile.Name, SelectedProfile.ServerTag)
                    : ((string Name, ProfileServerTag Tag)?)null;
                CurrentProfile = u.CurrentProfile;
                AutoSwitchProfileByChar = u.AutoSwitchProfileByChar;
                IsHrExpanded = !u.HrCollapsed;
                IsMrExpanded = !u.MrCollapsed;
                IsUnsortedExpanded = !u.UnsortedCollapsed;
                _lastCreatedProfileTag = u.LastCreatedProfileTag == ProfileServerTag.MR ? ProfileServerTag.MR : ProfileServerTag.HR;

                var entries = u.TaggedProfiles != null && u.TaggedProfiles.Count > 0
                    ? u.TaggedProfiles
                    : u.Profiles.Select(name =>
                    {
                        var tag = ProfileServerTag.Unsorted;
                        if (u.ProfileTags != null && u.ProfileTags.TryGetValue(name, out var foundTag))
                            tag = foundTag;
                        return new ProfileTaggedEntry(name, tag);
                    }).ToList();

                var incomingKeys = new HashSet<(string Name, ProfileServerTag Tag)>(
                    entries.Select(e => (e.Name.ToLowerInvariant(), e.Tag)));
                for (int i = ProfileList.Count - 1; i >= 0; i--)
                {
                    if (!incomingKeys.Contains((ProfileList[i].Name.ToLowerInvariant(), ProfileList[i].ServerTag)))
                        ProfileList.RemoveAt(i);
                }

                for (int targetIndex = 0; targetIndex < entries.Count; targetIndex++)
                {
                    var entry = entries[targetIndex];
                    string p = entry.Name;
                    ProfileServerTag serverTag = entry.Tag;
                    string hk = "None";
                    if (u.ProfileHotkeys != null)
                    {
                        var match = u.ProfileHotkeys.FirstOrDefault(k => string.Equals(k.Key, p, StringComparison.OrdinalIgnoreCase));
                        if (!string.IsNullOrWhiteSpace(match.Value)) hk = match.Value;
                    }

                    List<string>? chars = null;
                    if (u.LinkedCharacters != null)
                    {
                        var match = u.LinkedCharacters.FirstOrDefault(k => string.Equals(k.Key, p, StringComparison.OrdinalIgnoreCase));
                        chars = match.Value;
                    }

                    string note = "";
                    string color = "";
                    if (u.ProfileMeta != null)
                    {
                        var metaMatch = u.ProfileMeta.FirstOrDefault(k => string.Equals(k.Key, p, StringComparison.OrdinalIgnoreCase));
                        if (metaMatch.Value != null)
                        {
                            note = metaMatch.Value.Note ?? "";
                            color = metaMatch.Value.Color ?? "";
                        }
                    }

                    bool isCurrent = string.Equals(p, u.CurrentProfile, StringComparison.OrdinalIgnoreCase)
                                  && (serverTag == u.CurrentProfileTag || serverTag == ProfileServerTag.Unsorted);

                    bool keepLocalDirtyNote = _isNoteDirty && string.Equals(p, _dirtyProfileName, StringComparison.OrdinalIgnoreCase);

                    int existingIndex = -1;
                    for (int j = 0; j < ProfileList.Count; j++)
                    {
                        if (string.Equals(ProfileList[j].Name, p, StringComparison.OrdinalIgnoreCase) && ProfileList[j].ServerTag == serverTag)
                        {
                            existingIndex = j;
                            break;
                        }
                    }

                    if (existingIndex >= 0)
                    {
                        var item = ProfileList[existingIndex];
                        if (existingIndex != targetIndex)
                            ProfileList.Move(existingIndex, targetIndex);

                        item.IsCurrent = isCurrent;
                        item.Hotkey = hk;
                        item.Color = color;
                        item.ServerTag = serverTag;
                        if (!keepLocalDirtyNote)
                            item.Note = note;
                        item.SyncLinkedCharacters(chars);
                    }
                    else
                    {
                        ProfileList.Insert(targetIndex, new ProfileItemViewModel(
                            p,
                            isCurrent,
                            hk,
                            chars,
                            keepLocalDirtyNote ? _dirtyNoteText : note,
                            color,
                            serverTag));
                    }
                }

                SyncGroup(HrProfiles, ProfileList.Where(x => x.ServerTag == ProfileServerTag.HR));
                SyncGroup(MrProfiles, ProfileList.Where(x => x.ServerTag == ProfileServerTag.MR));
                SyncGroup(UnsortedProfiles, ProfileList.Where(x => x.ServerTag == ProfileServerTag.Unsorted));
                OnPropertyChanged(nameof(HasUnsortedProfiles));

                if (SelectedProfile == null || !ProfileList.Contains(SelectedProfile))
                {
                    SelectedProfile = (previouslySelected.HasValue
                                        ? ProfileList.FirstOrDefault(x => string.Equals(x.Name, previouslySelected.Value.Name, StringComparison.OrdinalIgnoreCase) && x.ServerTag == previouslySelected.Value.Tag)
                                        : null)
                                   ?? ProfileList.FirstOrDefault(x => x.IsCurrent)
                                   ?? ProfileList.FirstOrDefault();
                }
                else
                {
                    bool keepLocalDirtyNote = _isNoteDirty && string.Equals(SelectedProfile.Name, _dirtyProfileName, StringComparison.OrdinalIgnoreCase);
                    if (!keepLocalDirtyNote)
                    {
                        _savedSelectedNote = SelectedProfile.Note;
                        if (!string.Equals(SelectedProfileNote, SelectedProfile.Note, StringComparison.Ordinal))
                        {
                            SelectedProfileNote = SelectedProfile.Note;
                            SelectedNoteSyncRequested?.Invoke();
                        }
                    }
                    if (!string.Equals(SelectedProfileColor, SelectedProfile.Color, StringComparison.OrdinalIgnoreCase))
                        SelectedProfileColor = SelectedProfile.Color;
                }
            }
            finally
            {
                _suppressUpdates = false;
            }
        });
    }

    partial void OnSelectedProfileChanging(ProfileItemViewModel? oldValue, ProfileItemViewModel? newValue)
    {
        if (!ReferenceEquals(oldValue, newValue) && _isNoteDirty)
            FlushPendingNote();
    }

    partial void OnSelectedProfileChanged(ProfileItemViewModel? value)
    {
        bool prev = _suppressUpdates;
        _suppressUpdates = true;
        string nextNote = value?.Note ?? "";
        string nextColor = value?.Color ?? "";
        _savedSelectedNote = nextNote;
        SelectedProfileNote = nextNote;
        SelectedProfileColor = nextColor;
        _suppressUpdates = prev;
        SelectedNoteSyncRequested?.Invoke();
    }

    /// <summary>
    /// Updates the in-memory note preview while the user types, without sending IPC commands
    /// or letting worker echoes touch the focused TextBox.
    /// </summary>
    public void UpdateDraftNote(string rawText)
    {
        if (SelectedProfile == null) return;
        string note = rawText ?? "";
        bool prev = _suppressUpdates;
        _suppressUpdates = true;
        SelectedProfileNote = note;
        _suppressUpdates = prev;

        SelectedProfile.Note = note;
        _isNoteDirty = true;
        _dirtyProfileName = SelectedProfile.Name;
        _dirtyNoteText = note;
        _dirtyNoteColor = SelectedProfileColor;
    }

    /// <summary>
    /// Reverts any unsaved note edit back to the last persisted value (e.g., on Escape).
    /// </summary>
    public string RevertDraftNote()
    {
        _isNoteDirty = false;
        _dirtyProfileName = null;
        if (SelectedProfile != null)
            SelectedProfile.Note = _savedSelectedNote;

        bool prev = _suppressUpdates;
        _suppressUpdates = true;
        SelectedProfileNote = _savedSelectedNote;
        _suppressUpdates = prev;
        return _savedSelectedNote;
    }

    /// <summary>
    /// Persists any pending note edit to Config via WorkerCore (called on LostFocus, Enter, or profile switch).
    /// </summary>
    public void FlushPendingNote()
    {
        if (!_isNoteDirty || string.IsNullOrWhiteSpace(_dirtyProfileName)) return;

        string target = _dirtyProfileName;
        string trimmed = (_dirtyNoteText ?? "").Trim();
        if (trimmed.Length > 80) trimmed = trimmed[..80];
        string color = _dirtyNoteColor;

        _isNoteDirty = false;
        _dirtyProfileName = null;

        if (SelectedProfile != null && string.Equals(SelectedProfile.Name, target, StringComparison.OrdinalIgnoreCase))
        {
            _savedSelectedNote = trimmed;
            SelectedProfile.Note = trimmed;
            bool prev = _suppressUpdates;
            _suppressUpdates = true;
            SelectedProfileNote = trimmed;
            _suppressUpdates = prev;
        }

        _worker.Send(new SetProfileMetaCommand(target, trimmed, color));
    }

    [RelayCommand]
    private void ClearProfileNote()
    {
        if (SelectedProfile == null) return;
        _isNoteDirty = false;
        _dirtyProfileName = null;
        _savedSelectedNote = "";
        SelectedProfile.Note = "";
        bool prev = _suppressUpdates;
        _suppressUpdates = true;
        SelectedProfileNote = "";
        _suppressUpdates = prev;
        SelectedNoteSyncRequested?.Invoke();
        _worker.Send(new SetProfileMetaCommand(SelectedProfile.Name, "", SelectedProfileColor));
    }

    [RelayCommand]
    private void SelectProfileColor(string color)
    {
        if (SelectedProfile == null) return;
        string next = string.IsNullOrEmpty(color) || string.Equals(SelectedProfileColor, color, StringComparison.OrdinalIgnoreCase)
            ? ""
            : color;
        SelectedProfileColor = next;
        SelectedProfile.Color = next;
        if (_isNoteDirty && string.Equals(_dirtyProfileName, SelectedProfile.Name, StringComparison.OrdinalIgnoreCase))
        {
            _dirtyNoteColor = next;
            FlushPendingNote();
        }
        else
        {
            _worker.Send(new SetProfileMetaCommand(SelectedProfile.Name, (SelectedProfileNote ?? "").Trim(), next));
        }
    }

    partial void OnAutoSwitchProfileByCharChanged(bool value)
    {
        if (!_suppressUpdates)
            _worker.Send(new SetAutoSwitchProfileByCharCommand(value));
    }

    public void UpdateSelectedProfileHotkey(string hotkey)
    {
        if (SelectedProfile == null) return;
        string normalized = string.IsNullOrWhiteSpace(hotkey) ? "None" : hotkey;
        SelectedProfile.Hotkey = normalized;
        _worker.Send(new SetProfileHotkeyCommand(SelectedProfile.Name, normalized));
    }

    public void ImportProfilesFromPaths(IEnumerable<string> filePaths)
    {
        var list = filePaths?.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (list == null || list.Count == 0) return;
        _worker.Send(new ImportProfilesCommand(list));
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task LinkCharacter()
    {
        if (SelectedProfile == null) return;

        var vm = new InputDialogViewModel(
            LanguageService.Get("S.Profiles.LinkCharTitle"),
            LanguageService.Get("S.Profiles.LinkCharPrompt"),
            ActiveCharacterName);
        await _dialogService.ShowDialogAsync(vm);

        var result = await vm.ResultTask;
        _dialogService.CloseDialog();

        if (!string.IsNullOrWhiteSpace(result))
        {
            _worker.Send(new LinkCharacterToProfileCommand(result.Trim(), SelectedProfile.Name));
        }
    }

    [RelayCommand]
    private void UnlinkCharacter(string charName)
    {
        if (string.IsNullOrWhiteSpace(charName)) return;
        _worker.Send(new UnlinkCharacterCommand(charName));
    }

    [RelayCommand]
    private void ImportProfile()
    {
        var dlg = new OpenFileDialog
        {
            Title = LanguageService.Get("S.Profiles.Import"),
            Filter = "OSRO Tools Profile (*.json)|*.json|All Files (*.*)|*.*",
            Multiselect = true
        };
        if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0)
        {
            _worker.Send(new ImportProfilesCommand(dlg.FileNames.ToList()));
        }
    }

    [RelayCommand]
    private void ExportProfile()
    {
        if (SelectedProfile == null) return;
        var dlg = new SaveFileDialog
        {
            Title = LanguageService.Get("S.Profiles.Export"),
            Filter = "OSRO Tools Profile (*.json)|*.json",
            FileName = $"{SelectedProfile.Name}.json"
        };
        if (dlg.ShowDialog() == true)
        {
            _worker.Send(new ExportProfileCommand(SelectedProfile.Name, dlg.FileName, SelectedProfile.ServerTag));
        }
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task SaveProfile()
    {
        var vm = new InputDialogViewModel(
            LanguageService.Get("S.Profiles.CreateTitle"),
            LanguageService.Get("S.Profiles.CreatePrompt"),
            "",
            showServerTagSelector: true,
            defaultServerTag: _lastCreatedProfileTag);
        await _dialogService.ShowDialogAsync(vm);

        var result = await vm.ResultTask;
        _dialogService.CloseDialog();

        if (result != null && !string.IsNullOrWhiteSpace(result))
        {
            _worker.Send(new CreateProfileCommand(result.Trim(), vm.SelectedServerTag));
        }
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task CopyProfile()
    {
        if (SelectedProfile == null) return;

        var defaultTag = SelectedProfile.ServerTag == ProfileServerTag.Unsorted
            ? _lastCreatedProfileTag
            : SelectedProfile.ServerTag;

        var vm = new InputDialogViewModel(
            LanguageService.Get("S.Profiles.CopyTitle"),
            LanguageService.Get("S.Profiles.CopyPrompt"),
            $"{SelectedProfile.Name} (1)",
            showServerTagSelector: true,
            defaultServerTag: defaultTag);
        await _dialogService.ShowDialogAsync(vm);

        var result = await vm.ResultTask;
        _dialogService.CloseDialog();

        if (result != null && !string.IsNullOrWhiteSpace(result))
        {
            _worker.Send(new CopyProfileCommand(SelectedProfile.Name, result.Trim(), vm.SelectedServerTag, SelectedProfile.ServerTag));
        }
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task RenameProfile()
    {
        if (SelectedProfile == null) return;
        if (SelectedProfile.Name == "Default")
        {
            var alert = new AlertDialogViewModel(
                LanguageService.Get("S.Profiles.ErrorTitle"),
                LanguageService.Get("S.Profiles.ErrorRenameDefault"));
            await _dialogService.ShowDialogAsync(alert);
            await alert.ResultTask;
            _dialogService.CloseDialog();
            return;
        }

        var vm = new InputDialogViewModel(
            LanguageService.Get("S.Profiles.RenameTitle"),
            LanguageService.Get("S.Profiles.RenamePrompt"),
            SelectedProfile.Name);
        await _dialogService.ShowDialogAsync(vm);

        var result = await vm.ResultTask;
        _dialogService.CloseDialog();

        if (result != null && !string.IsNullOrWhiteSpace(result))
        {
            _worker.Send(new RenameProfileCommand(SelectedProfile.Name, result, SelectedProfile.ServerTag));
        }
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task RemoveProfile()
    {
        if (SelectedProfile == null) return;
        if (SelectedProfile.Name == "Default")
        {
            var alert = new AlertDialogViewModel(
                LanguageService.Get("S.Profiles.ErrorTitle"),
                LanguageService.Get("S.Profiles.ErrorDeleteDefault"));
            await _dialogService.ShowDialogAsync(alert);
            await alert.ResultTask;
            _dialogService.CloseDialog();
            return;
        }

        var confirm = new ConfirmDeleteDialogViewModel(
            string.Format(LanguageService.Get("S.Profiles.ConfirmDeleteMessage"), SelectedProfile.Name));
        await _dialogService.ShowDialogAsync(confirm);

        bool confirmed = await confirm.ResultTask;
        _dialogService.CloseDialog();

        if (confirmed)
        {
            _worker.Send(new DeleteProfileCommand(SelectedProfile.Name, SelectedProfile.ServerTag));
        }
    }

    private static void SyncGroup(ObservableCollection<ProfileItemViewModel> target, IEnumerable<ProfileItemViewModel> items)
    {
        var desired = items.ToList();
        if (target.SequenceEqual(desired)) return;
        target.Clear();
        foreach (var item in desired) target.Add(item);
    }

    [RelayCommand]
    private void TagAsHr(ProfileItemViewModel? item)
    {
        var target = item ?? SelectedProfile;
        if (target == null) return;
        _worker.Send(new TagProfileCommand(target.Name, ProfileServerTag.HR));
    }

    [RelayCommand]
    private void TagAsMr(ProfileItemViewModel? item)
    {
        var target = item ?? SelectedProfile;
        if (target == null) return;
        _worker.Send(new TagProfileCommand(target.Name, ProfileServerTag.MR));
    }

    [RelayCommand]
    private void TagAsUnsorted(ProfileItemViewModel? item)
    {
        var target = item ?? SelectedProfile;
        if (target == null) return;
        _worker.Send(new TagProfileCommand(target.Name, ProfileServerTag.Unsorted));
    }

    [RelayCommand]
    private void TagAllUnsortedAsHr() => _worker.Send(new TagAllUnsortedCommand(ProfileServerTag.HR));

    [RelayCommand]
    private void TagAllUnsortedAsMr() => _worker.Send(new TagAllUnsortedCommand(ProfileServerTag.MR));
}
