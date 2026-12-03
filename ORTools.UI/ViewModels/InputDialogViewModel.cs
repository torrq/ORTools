using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ORTools.Shared.Protocol;
using System.Threading.Tasks;

using ORTools.UI.Services;

namespace ORTools.UI.ViewModels;

public sealed partial class InputDialogViewModel : ViewModelBase, ICancelableDialog
{
    private readonly TaskCompletionSource<string?> _tcs = new();

    public Task<string?> ResultTask => _tcs.Task;

    [ObservableProperty] private string _titleText;
    [ObservableProperty] private string _messageText;
    [ObservableProperty] private string _inputText;
    [ObservableProperty] private bool _showServerTagSelector;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHrSelected))]
    [NotifyPropertyChangedFor(nameof(IsMrSelected))]
    private ProfileServerTag _selectedServerTag;

    public bool IsHrSelected => SelectedServerTag == ProfileServerTag.HR;
    public bool IsMrSelected => SelectedServerTag == ProfileServerTag.MR;

    public InputDialogViewModel(string title, string message, string defaultText = "", bool showServerTagSelector = false, ProfileServerTag defaultServerTag = ProfileServerTag.HR)
    {
        TitleText = title;
        MessageText = message;
        InputText = defaultText;
        ShowServerTagSelector = showServerTagSelector;
        _selectedServerTag = defaultServerTag == ProfileServerTag.MR ? ProfileServerTag.MR : ProfileServerTag.HR;
    }

    [RelayCommand]
    private void SelectHr() => SelectedServerTag = ProfileServerTag.HR;

    [RelayCommand]
    private void SelectMr() => SelectedServerTag = ProfileServerTag.MR;

    [RelayCommand]
    private void Save()
    {
        _tcs.TrySetResult(InputText);
    }

    [RelayCommand]
    private void Cancel()
    {
        _tcs.TrySetResult(null);
    }
}
