using System.Windows;
using System.Windows.Controls;

namespace ORTools.UI.Views;

public partial class OsroQuestsLogoView : UserControl
{
    public static readonly DependencyProperty VariantProperty =
        DependencyProperty.Register(
            nameof(Variant),
            typeof(string),
            typeof(OsroQuestsLogoView),
            new PropertyMetadata("MrDark", OnVariantChanged));

    public string Variant
    {
        get => (string)GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }

    public OsroQuestsLogoView()
    {
        InitializeComponent();
        ApplyVariant(Variant);
    }

    private static void OnVariantChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is OsroQuestsLogoView view)
            view.ApplyVariant(e.NewValue as string);
    }

    private void ApplyVariant(string? variant)
    {
        if (HrDarkLayer == null) return;
        HrDarkLayer.Visibility  = variant == "HrDark"  ? Visibility.Visible : Visibility.Collapsed;
        HrLightLayer.Visibility = variant == "HrLight" ? Visibility.Visible : Visibility.Collapsed;
        MrDarkLayer.Visibility  = variant == "MrDark"  ? Visibility.Visible : Visibility.Collapsed;
        MrLightLayer.Visibility = variant == "MrLight" ? Visibility.Visible : Visibility.Collapsed;
    }
}
