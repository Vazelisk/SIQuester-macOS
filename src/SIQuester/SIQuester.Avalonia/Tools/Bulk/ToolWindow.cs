using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using System.Globalization;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Base class for windows of package tools.
/// </summary>
/// <remarks>
/// The menu bar belongs to the main window. When another window is active, macOS sends standard shortcuts to it, so they are processed here.
/// </remarks>
public abstract class ToolWindow : Window
{
    /// <summary>
    /// Free space between a window shown beside the document and the right edge of the screen.
    /// </summary>
    private const int SideMargin = 16;

    /// <summary>
    /// Height of the title, tabs and toolbars of the main window: they must stay accessible.
    /// </summary>
    private const int TopMargin = 110;

    /// <summary>
    /// Height of the window title.
    /// </summary>
    private const int TitleHeight = 32;

    protected ToolWindow()
    {
        Activated += (_, _) => Dispatcher.UIThread.Post(RestoreFocus, DispatcherPriority.Input);
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    protected override Type StyleKeyOverride => typeof(Window);

    private PackageToolViewModel? Tool => DataContext as PackageToolViewModel;

    /// <summary>
    /// Field which gets the focus when Cmd+F is pressed.
    /// </summary>
    protected virtual TextBox? SearchBox => null;

    /// <summary>
    /// Button which is pressed by Enter in the whole window, even if the focused control processes this key itself.
    /// </summary>
    protected virtual Button? DefaultButton => null;

    /// <summary>
    /// Moves the focus to the main element of the window.
    /// </summary>
    protected virtual void FocusContent() { }

    /// <summary>
    /// The focused row could be created again while the user was working in the main window. Then the window has no focus after its activation.
    /// </summary>
    private protected void RestoreFocus()
    {
        if (IsActive && (FocusManager?.GetFocusedElement() as Visual)?.FindAncestor<Window>() != this)
        {
            FocusContent();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Tool?.Dispose();
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (DefaultButton is not { } button || !IsDefaultButtonKey(e))
        {
            return;
        }

        if (button.IsEffectivelyEnabled)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        e.Handled = true;
    }

    /// <summary>
    /// Must the key press the default button although the focused control handles Enter itself. Other controls leave this key to the button.
    /// </summary>
    /// <remarks>
    /// Lists select an item by Enter, check boxes change their state: after an operation is turned on by the mouse,
    /// Enter would turn it off. In a number field the first Enter accepts the number, so the user can see its effect,
    /// and only the second one presses the button.
    /// </remarks>
    private static bool IsDefaultButtonKey(KeyEventArgs e)
    {
        if (e is not { Key: Key.Enter, KeyModifiers: KeyModifiers.None, Source: Visual source })
        {
            return false;
        }

        return source.FindAncestor<ListBox>() != null
            || source.FindAncestor<CheckBox>() != null
            || source.FindAncestor<NumberBox>() is { } box && box.Text == box.Value.ToString(CultureInfo.InvariantCulture);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        // Text fields, lists and drop-down lists have already processed their own keys
        if (!e.Handled && ExecuteShortcut(e))
        {
            e.Handled = true;
        }
    }

    private bool ExecuteShortcut(KeyEventArgs e)
    {
        if (e is { Key: Key.Escape, KeyModifiers: KeyModifiers.None } || PlatformKeys.Command(Key.W).Matches(e))
        {
            Close();
        }
        else if (PlatformKeys.Command(Key.Z).Matches(e))
        {
            Tool?.Undo();
        }
        else if (PlatformKeys.Command(Key.Z, KeyModifiers.Shift).Matches(e))
        {
            Tool?.Redo();
        }
        else if (PlatformKeys.Command(Key.S).Matches(e) && !IsDialog)
        {
            EditCommands.Execute(Tool?.Document.Save);
        }
        else if (PlatformKeys.Command(Key.F).Matches(e) && SearchBox is { } searchBox)
        {
            searchBox.Focus();
            searchBox.SelectAll();
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Selects the size and the position of the window. Must be called before the window is shown.
    /// </summary>
    /// <param name="owner">Main window or null if it is not shown.</param>
    /// <param name="isBeside">
    /// Show the window to the right of the document. An owned window is always over its owner, so in the centre it would cover the elements which it finds.
    /// </param>
    internal void Place(Window? owner, bool isBeside)
    {
        var screen = owner == null ? Screens.Primary : owner.Screens.ScreenFromWindow(owner);

        if (screen is not { WorkingArea: { Width: > 0, Height: > 0 } area })
        {
            return;
        }

        var scaling = (owner ?? this).DesktopScaling;
        var available = area.Size.ToSize(scaling);
        Width = Math.Min(Width, available.Width);
        Height = Math.Min(Height, available.Height - TitleHeight);

        if (owner == null || !isBeside)
        {
            return; // The window will be centered
        }

        // As little of the document as possible is covered
        var x = Math.Min(owner.Position.X + ToPixels(owner.ClientSize.Width), area.Right - ToPixels(Width + SideMargin));

        var y = owner.Position.Y + ToPixels(TopMargin);
        Height = Math.Max(MinHeight, Math.Min(Height, (area.Bottom - y) / scaling - TitleHeight));
        y = Math.Min(y, area.Bottom - ToPixels(Height + TitleHeight));

        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(Math.Max(area.X, x), Math.Max(area.Y, y));

        int ToPixels(double value) => (int)Math.Round(value * scaling);
    }
}
