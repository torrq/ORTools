using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ORTools.Shared.Protocol;
using ORTools.UI.Services;
using System.Threading.Tasks;

namespace ORTools.UI.ViewModels;

public sealed partial class BulkUnsortedDialogViewModel : ViewModelBase, ICancelableDialog
{
    private readonly TaskCompletionSource<(ProfileServerTag? tag, bool dontShowAgain)> _tcs = new();

    public Task<(ProfileServerTag? tag, bool dontShowAgain)> ResultTask => _tcs.Task;

    [ObservableProperty] private string _titleText;
    [ObservableProperty] private string _messageText;
    [ObservableProperty] private bool _dontShowAgain;

    public BulkUnsortedDialogViewModel(int unsortedCount)
    {
        TitleText = LanguageService.Get("S.Profiles.BulkPromptTitle");
        MessageText = string.Format(LanguageService.Get("S.Profiles.BulkPromptMsg"), unsortedCount);
    }

    [RelayCommand]
    private void ChooseHr() => _tcs.TrySetResult((ProfileServerTag.HR, DontShowAgain));

    [RelayCommand]
    private void ChooseMr() => _tcs.TrySetResult((ProfileServerTag.MR, DontShowAgain));

    [RelayCommand]
    private void Cancel() => _tcs.TrySetResult((null, DontShowAgain));
}
