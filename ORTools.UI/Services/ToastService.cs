using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows;

namespace ORTools.UI.Services;

public enum ToastLevel
{
    Info,
    Warning,
    Error
}

public sealed partial class ToastItem : ObservableObject
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Message { get; }
    public ToastLevel Level { get; }

    public string IconGlyph => Level switch
    {
        ToastLevel.Error => "\uE077",   // circle-alert
        ToastLevel.Warning => "\uE193", // triangle-alert
        _ => "\uE226"                   // circle-check
    };

    public ToastItem(string message, ToastLevel level)
    {
        Message = message;
        Level = level;
    }
}

/// <summary>
/// Thread-safe, non-blocking toast notification service displayed in the bottom-right corner.
/// </summary>
public static class ToastService
{
    private const int MaxVisibleToasts = 3;

    public static ObservableCollection<ToastItem> Items { get; } = new();

    public static void ShowInfo(string message, int durationMs = 4500) =>
        Show(message, ToastLevel.Info, durationMs);

    public static void ShowWarning(string message, int durationMs = 5500) =>
        Show(message, ToastLevel.Warning, durationMs);

    public static void ShowError(string message, int durationMs = 6000) =>
        Show(message, ToastLevel.Error, durationMs);

    public static void Show(string message, ToastLevel level = ToastLevel.Info, int durationMs = 5000)
    {
        if (string.IsNullOrWhiteSpace(message)) return;

        void AddOnUi()
        {
            while (Items.Count >= MaxVisibleToasts)
            {
                Items.RemoveAt(0);
            }

            var item = new ToastItem(message.Trim(), level);
            Items.Add(item);

            _ = AutoDismissAsync(item, durationMs);
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return;

        if (dispatcher.CheckAccess())
            AddOnUi();
        else
            dispatcher.BeginInvoke(AddOnUi);
    }

    public static void Dismiss(ToastItem? item)
    {
        if (item == null) return;
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return;

        void RemoveOnUi() => Items.Remove(item);

        if (dispatcher.CheckAccess())
            RemoveOnUi();
        else
            dispatcher.BeginInvoke(RemoveOnUi);
    }

    private static async Task AutoDismissAsync(ToastItem item, int durationMs)
    {
        try
        {
            await Task.Delay(Math.Max(1500, durationMs));
            Dismiss(item);
        }
        catch
        {
            // App shutting down
        }
    }
}
