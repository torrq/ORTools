using System.Windows.Controls;
using System.Windows.Input;
using ORTools.UI.Services;

namespace ORTools.UI.Views;

public partial class ToastHostView : UserControl
{
    public ToastHostView()
    {
        InitializeComponent();
    }

    private void Toast_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is System.Windows.FrameworkElement fe && fe.DataContext is ToastItem item)
        {
            ToastService.Dismiss(item);
        }
    }
}
