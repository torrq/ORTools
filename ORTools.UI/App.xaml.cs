using System.Text;
using System.Windows;
using ORTools.UI.Services;
using ORTools.UI.ViewModels;
using ORTools.UI.Views;

namespace ORTools.UI;

public partial class App : Application
{
    private WorkerService? _workerService;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }

        ThemeService.Initialize();
        LanguageService.Initialize();

        EventManager.RegisterClassHandler(
            typeof(System.Windows.Controls.TextBox),
            UIElement.GotKeyboardFocusEvent,
            new System.Windows.Input.KeyboardFocusChangedEventHandler((s, _) =>
            {
                ORTools.Worker.WorkerNotifier.IsUiTextBoxFocused =
                    s is System.Windows.Controls.TextBox tb && !tb.IsReadOnly;
            }));
        EventManager.RegisterClassHandler(
            typeof(System.Windows.Controls.TextBox),
            UIElement.LostKeyboardFocusEvent,
            new System.Windows.Input.KeyboardFocusChangedEventHandler((_, _) =>
            {
                ORTools.Worker.WorkerNotifier.IsUiTextBoxFocused =
                    System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.TextBox tb && !tb.IsReadOnly;
            }));

        _workerService = new WorkerService();
        var mainWindow = new MainWindow
        {
            DataContext = new MainWindowViewModel(_workerService)
        };

        MainWindow = mainWindow;
        mainWindow.Show();

        _ = _workerService.StartAsync(CancellationToken.None);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _workerService?.Dispose();
        base.OnExit(e);
    }
}
