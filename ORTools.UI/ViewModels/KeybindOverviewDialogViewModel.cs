using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ORTools.UI.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ORTools.UI.ViewModels;

public sealed partial class KeybindOverviewDialogViewModel : ViewModelBase, ICancelableDialog
{
    private readonly IDialogService _dialogService;
    private readonly MainWindowViewModel _main;
    private readonly List<KeybindEntry> _allEntries;

    [ObservableProperty] private string _filterText = "";
    [ObservableProperty] private ObservableCollection<KeybindEntry> _filteredEntries = new();

    public string SummaryText => string.Format(
        LanguageService.Get("S.Keybinds.Summary"),
        _main.CurrentProfile,
        _allEntries.Count);

    public bool HasEntries => FilteredEntries.Count > 0;

    public KeybindOverviewDialogViewModel(MainWindowViewModel main, IDialogService dialogService)
    {
        _main = main;
        _dialogService = dialogService;
        _allEntries = KeybindConflictService.Instance != null
            ? KeybindConflictService.Instance.BuildEntries()
            : new List<KeybindEntry>();
        ApplyFilter();
    }

    partial void OnFilterTextChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        string q = (FilterText ?? "").Trim();
        var items = string.IsNullOrEmpty(q)
            ? _allEntries
            : _allEntries.Where(e =>
                e.KeyDisplay.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                e.RawKey.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                e.TabName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                e.Feature.Contains(q, StringComparison.OrdinalIgnoreCase));

        FilteredEntries = new ObservableCollection<KeybindEntry>(items);
        OnPropertyChanged(nameof(HasEntries));
    }

    [RelayCommand]
    private void JumpToTab(KeybindEntry entry)
    {
        _dialogService.CloseDialog();
        if (entry.TabIndex >= 0)
        {
            _main.SelectedMainTabIndex = entry.TabIndex;
        }
    }

    [RelayCommand]
    private void Close() => _dialogService.CloseDialog();

    [RelayCommand]
    private void Cancel() => Close();
}
