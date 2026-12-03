using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ORTools.Shared.Protocol;
using ORTools.UI.Services;
using System.Threading.Tasks;

namespace ORTools.UI.ViewModels;

public sealed partial class UnsortedProfileDialogViewModel : ViewModelBase
{
    private readonly TaskCompletionSource<ProfileServerTag> _tcs = new();

    public Task<ProfileServerTag> ResultTask => _tcs.Task;

    [ObservableProperty] private string _titleText;
    [ObservableProperty] private string _messageText;

    public UnsortedProfileDialogViewModel(string profileName)
    {
        TitleText = LanguageService.Get("S.Profiles.UnsortedPromptTitle");
        MessageText = string.Format(LanguageService.Get("S.Profiles.UnsortedPromptMsg"), profileName);
    }

    [RelayCommand]
    private void ChooseHr() => _tcs.TrySetResult(ProfileServerTag.HR);

    [RelayCommand]
    private void ChooseMr() => _tcs.TrySetResult(ProfileServerTag.MR);
}
