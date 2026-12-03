using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ORTools.UI.Views;

public partial class ProfilesView : UserControl
{
    private bool _syncingNoteBox;

    public ProfilesView()
    {
        InitializeComponent();
        DataContextChanged += ProfilesView_DataContextChanged;
        Loaded += ProfilesView_Loaded;
    }

    private void ProfilesView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ViewModels.ProfilesViewModel oldVm)
            oldVm.SelectedNoteSyncRequested -= SyncNoteBoxFromVmSafe;
        if (e.NewValue is ViewModels.ProfilesViewModel newVm)
        {
            newVm.SelectedNoteSyncRequested += SyncNoteBoxFromVmSafe;
            SyncNoteBoxFromVm(forceEvenIfFocused: true);
        }
    }

    private void ProfilesView_Loaded(object sender, RoutedEventArgs e)
    {
        SyncNoteBoxFromVm(forceEvenIfFocused: false);
    }

    private void SyncNoteBoxFromVmSafe() => SyncNoteBoxFromVm(forceEvenIfFocused: false);

    private void ProfileListBox_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || ProfilesScrollViewer == null) return;
        e.Handled = true;
        var forwarded = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = MouseWheelEvent,
            Source = sender
        };
        ProfilesScrollViewer.RaiseEvent(forwarded);
    }

    private void SyncNoteBoxFromVm(bool forceEvenIfFocused)
    {
        if (NoteTextBox == null) return;
        if (!forceEvenIfFocused && NoteTextBox.IsKeyboardFocusWithin) return;

        string target = (DataContext as ViewModels.ProfilesViewModel)?.SelectedProfileNote ?? "";
        if (!string.Equals(NoteTextBox.Text, target, StringComparison.Ordinal))
        {
            _syncingNoteBox = true;
            NoteTextBox.Text = target;
            _syncingNoteBox = false;
        }
        UpdateNoteVisuals();
    }

    private void UpdateNoteVisuals()
    {
        if (NoteTextBox == null) return;
        bool isEmpty = string.IsNullOrEmpty(NoteTextBox.Text);
        if (NotePlaceholder != null)
            NotePlaceholder.Visibility = isEmpty && !NoteTextBox.IsKeyboardFocused ? Visibility.Visible : Visibility.Collapsed;
        if (ClearNoteButton != null)
            ClearNoteButton.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
    }

    private void NoteTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        UpdateNoteVisuals();
        if (_syncingNoteBox) return;
        if (DataContext is ViewModels.ProfilesViewModel vm)
            vm.UpdateDraftNote(NoteTextBox.Text);
    }

    private void NoteTextBox_GotFocus(object sender, RoutedEventArgs e)
    {
        UpdateNoteVisuals();
    }

    private void NoteTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.ProfilesViewModel vm)
        {
            vm.FlushPendingNote();
            _syncingNoteBox = true;
            if (!string.Equals(NoteTextBox.Text, vm.SelectedProfileNote, StringComparison.Ordinal))
                NoteTextBox.Text = vm.SelectedProfileNote ?? "";
            _syncingNoteBox = false;
        }
        UpdateNoteVisuals();
    }

    private void NoteTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not ViewModels.ProfilesViewModel vm) return;

        if (e.Key == Key.Enter)
        {
            vm.FlushPendingNote();
            Keyboard.ClearFocus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            string reverted = vm.RevertDraftNote();
            _syncingNoteBox = true;
            NoteTextBox.Text = reverted;
            _syncingNoteBox = false;
            Keyboard.ClearFocus();
            UpdateNoteVisuals();
            e.Handled = true;
        }
    }

    private void ClearNoteButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.ProfilesViewModel vm)
        {
            _syncingNoteBox = true;
            NoteTextBox.Text = "";
            _syncingNoteBox = false;
            vm.ClearProfileNoteCommand.Execute(null);
            UpdateNoteVisuals();
        }
    }

    private void ProfilesView_Unloaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.ProfilesViewModel vm)
            vm.FlushPendingNote();
    }

    private void ListBoxItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem item && item.DataContext is ViewModels.ProfileItemViewModel profile)
        {
            var mainWindow = Application.Current.MainWindow;
            if (mainWindow?.DataContext is ViewModels.MainWindowViewModel mainVm)
            {
                mainVm.CurrentProfile = profile.Name;
            }
        }
    }

    private void ProfileHotkeyTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        Key realKey = e.Key == Key.System ? e.SystemKey : e.Key;
        if (realKey == Key.Tab) return;
        e.Handled = true;

        // Ignore standalone modifier presses
        if (realKey is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        if (DataContext is not ViewModels.ProfilesViewModel vm) return;

        if (realKey is Key.Back or Key.Escape)
        {
            vm.UpdateSelectedProfileHotkey("None");
            Keyboard.ClearFocus();
            return;
        }

        string keyName = realKey switch
        {
            Key.PageUp => "Prior",
            Key.PageDown => "Next",
            Key.Enter or Key.Return => "Return",
            Key.OemTilde => "Oemtilde",
            Key.OemPlus => "Oemplus",
            Key.OemMinus => "OemMinus",
            Key.OemPeriod => "OemPeriod",
            Key.OemComma => "Oemcomma",
            Key.OemOpenBrackets => "OemOpenBrackets",
            Key.OemCloseBrackets => "OemCloseBrackets",
            Key.OemQuotes => "OemQuotes",
            Key.OemSemicolon => "OemSemicolon",
            Key.OemQuestion => "OemQuestion",
            Key.OemPipe => "OemPipe",
            Key.OemBackslash => "OemBackslash",
            Key.OemClear => "OemClear",
            _ => realKey.ToString()
        };

        var mods = Keyboard.Modifiers;
        string prefix = "";
        if ((mods & ModifierKeys.Control) != 0) prefix += "Ctrl+";
        if ((mods & ModifierKeys.Alt) != 0) prefix += "Alt+";
        if ((mods & ModifierKeys.Shift) != 0) prefix += "Shift+";

        vm.UpdateSelectedProfileHotkey(prefix + keyName);
        Keyboard.ClearFocus();
    }

    private void ProfilesView_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var files = (string[]?)e.Data.GetData(DataFormats.FileDrop);
            if (files != null && Array.Exists(files, f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
                return;
            }
        }
        e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private void ProfilesView_Drop(object sender, DragEventArgs e)
    {
        if (DataContext is not ViewModels.ProfilesViewModel vm) return;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

        var files = (string[]?)e.Data.GetData(DataFormats.FileDrop);
        if (files == null) return;

        var validFiles = files
            .Where(file => File.Exists(file) && file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (validFiles.Count > 0)
        {
            vm.ImportProfilesFromPaths(validFiles);
        }
    }
}
