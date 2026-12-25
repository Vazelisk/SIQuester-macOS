using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace SIQuester.Mac.Helpers;

/// <summary>
/// Provides helper methods for controls and windows.
/// </summary>
public static class ControlExtensions
{
    /// <summary>
    /// Finds the first visual descendant that satisfies the condition.
    /// </summary>
    public static T? FindDescendant<T>(this Visual visual, Func<T, bool>? predicate = null) where T : class =>
        visual.GetVisualDescendants().OfType<T>().FirstOrDefault(item => predicate == null || predicate(item));

    /// <summary>
    /// Finds the closest visual ancestor (or the control itself) that satisfies the condition.
    /// </summary>
    public static T? FindAncestor<T>(this Visual? visual, Func<T, bool>? predicate = null) where T : class =>
        visual?.GetSelfAndVisualAncestors().OfType<T>().FirstOrDefault(item => predicate == null || predicate(item));

    /// <summary>
    /// Number of web views shown at the moment.
    /// </summary>
    internal static int ActiveWebViews { get; set; }

    /// <summary>
    /// Shows a window as a dialog. Works without an owner too (for example, when an error happens before the main window is shown).
    /// </summary>
    public static async Task ShowModalAsync(this Window window, Window? owner)
    {
        // On macOS a modal window gets no input while WebKit is active (known from the SImulator port), so a topmost window is used then
        var isBlockedByWebView = OperatingSystem.IsMacOS() && ActiveWebViews > 0;

        if (owner is { IsVisible: true } && !isBlockedByWebView)
        {
            await window.ShowDialog(owner);
            return;
        }

        var completion = new TaskCompletionSource();
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.Topmost = true;
        window.Closed += (_, _) => completion.TrySetResult();
        window.Show();
        window.Activate();
        await completion.Task;
    }
}
