using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Creates small controls of editors.
/// </summary>
/// <remarks>
/// The tree shows many questions at once and every question consists of several editors.
/// Their repeating parts are created in code and only when they are needed: it is several times faster than markup with bindings.
/// </remarks>
internal static class EditorUi
{
    /// <summary>
    /// Globe: an external link.
    /// </summary>
    public const string LinkIcon = "editor_link";

    private const string LinkIconData = "M 0,8 A 8,8 0 1 1 16,8 A 8,8 0 1 1 0,8 Z M 0.5,8 L 15.5,8 M 8,0 C 3.6,4 3.6,12 8,16 M 8,0 C 12.4,4 12.4,12 8,16";

    /// <summary>
    /// Icons drawn by lines.
    /// </summary>
    private static readonly HashSet<string> OutlineIcons = ["app_delete", "mac_close", "mac_chevron", LinkIcon];

    /// <summary>
    /// Binds a property to a theme resource.
    /// </summary>
    public static T WithResource<T>(this T target, AvaloniaProperty property, string key) where T : AvaloniaObject
    {
        target[!property] = new DynamicResourceExtension(key);
        return target;
    }

    /// <summary>
    /// Makes a property transparent instead of using a theme resource.
    /// </summary>
    /// <remarks>
    /// An assignment does not remove the binding made by <see cref="WithResource" />: the old brush would return when the theme is changed.
    /// </remarks>
    public static void ClearBrush(this AvaloniaObject target, StyledProperty<IBrush?> property)
    {
        BindingOperations.GetBindingExpressionBase(target, property)?.Dispose();
        target.SetValue(property, Brushes.Transparent);
    }

    /// <summary>
    /// Adds a tooltip which is also used as a name for assistive technologies.
    /// </summary>
    public static T WithToolTip<T>(this T target, string? text) where T : Control
    {
        ToolTip.SetTip(target, text);
        AutomationProperties.SetName(target, text);
        return target;
    }

    /// <summary>
    /// Gets an icon by its name.
    /// </summary>
    public static Geometry? GetGeometry(string key) =>
        key == LinkIcon ? StreamGeometry.Parse(LinkIconData) : Application.Current?.FindResource(key) as Geometry;

    /// <summary>
    /// Creates an icon control.
    /// </summary>
    public static Icon CreateIcon(string key, double size, string brush = "IconBrush") => new Icon
    {
        Data = GetGeometry(key),
        IconSize = size,
        StrokeThickness = OutlineIcons.Contains(key) ? 1.6 : 0,
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center
    }.WithResource(Icon.ForegroundProperty, brush);

    /// <summary>
    /// Creates a flat button. The button does not take the focus from the editor.
    /// </summary>
    public static Button CreateButton(string icon, string toolTip, Action action, double iconSize = 12, string brush = "IconBrush") =>
        CreateButton(icon, toolTip, _ => action(), iconSize, brush);

    /// <summary>
    /// Creates a flat button. Its action gets the button itself, so a menu can be opened near it.
    /// </summary>
    public static Button CreateButton(string icon, string toolTip, Action<Button> action, double iconSize = 12, string brush = "IconBrush")
    {
        var button = CreateFlatButton(CreateIcon(icon, iconSize, brush), action);
        button.Padding = new Thickness(4);
        button.VerticalAlignment = VerticalAlignment.Center;
        return button.WithToolTip(toolTip);
    }

    /// <summary>
    /// Creates a flat button with a text.
    /// </summary>
    public static Button CreateTextButton(string text, Action action, string? icon = null, string iconBrush = "IconAddBrush") =>
        CreateTextButton(text, _ => action(), icon, iconBrush);

    /// <summary>
    /// Creates a flat button with a text. Its action gets the button itself, so a menu can be opened near it.
    /// </summary>
    public static Button CreateTextButton(string text, Action<Button> action, string? icon = null, string iconBrush = "IconAddBrush")
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };

        if (icon != null)
        {
            content.Children.Add(CreateIcon(icon, 11, iconBrush));
        }

        content.Children.Add(new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });

        var button = CreateFlatButton(content, action);
        button.Padding = new Thickness(6, 3);
        button.HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(button, text);
        return button;
    }

    private static Button CreateFlatButton(Control content, Action<Button> action)
    {
        var button = new Button { Classes = { "tool" }, Content = content, Focusable = false };

        button.Click += (_, e) =>
        {
            e.Handled = true;
            Execute(() => action(button));
        };

        return button;
    }

    /// <summary>
    /// Creates a caption of a field.
    /// </summary>
    public static TextBlock CreateLabel(string text) => new() { Classes = { "label" }, Text = text };

    /// <summary>
    /// Creates a small secondary text.
    /// </summary>
    public static TextBlock CreateHint(string text) => new() { Classes = { "hint" }, Text = text, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>
    /// Creates a menu item.
    /// </summary>
    public static MenuItem CreateMenuItem(string header, Action action, string? icon = null, KeyGesture? gesture = null, bool isEnabled = true)
    {
        var item = new MenuItem
        {
            Header = header,
            Icon = icon == null ? null : CreateIcon(icon, 14),
            InputGesture = gesture,
            IsEnabled = isEnabled
        };

        // Posted: the menu must be closed before a command opens a dialog
        item.Click += (_, _) => Dispatcher.UIThread.Post(() => Execute(action));
        return item;
    }

    /// <summary>
    /// Creates a menu item with nested items.
    /// </summary>
    public static MenuItem CreateSubmenu(string header, IEnumerable<Control> items, string? icon = null)
    {
        var item = new MenuItem { Header = header, Icon = icon == null ? null : CreateIcon(icon, 14) };

        foreach (var child in items)
        {
            item.Items.Add(child);
        }

        return item;
    }

    /// <summary>
    /// Allows to remove the only item of a list by Backspace in its empty field. The list editor itself always leaves one item.
    /// </summary>
    /// <param name="editor">Editor of the list.</param>
    /// <param name="items">Edited list.</param>
    /// <param name="moveFocus">Moves the focus: the field with the caret has disappeared.</param>
    public static void RemoveLastByBackspace(TextListEditor editor, ItemsViewModel<string> items, Action moveFocus) => editor.AddHandler(
        InputElement.KeyDownEvent,
        (_, e) =>
        {
            if (e is not { Key: Key.Back, Source: TextBox { IsReadOnly: false, Text: null or "" } } || items.Count != 1 || !items.RemoveItem.CanExecute(null))
            {
                return;
            }

            e.Handled = true;

            // Clearing of the field has not been written yet, so it is a part of the same step
            items.OwnerDocument?.OperationsManager.RecordComplexChange(() =>
            {
                editor.Commit();
                items.RemoveAt(0);
            });

            moveFocus();
        },
        RoutingStrategies.Tunnel);

    /// <summary>
    /// Moves the focus to the closest owner of the control: a row of the tree, a panel. Used when the focused editor is about to disappear.
    /// </summary>
    public static void FocusOwner(Control control)
    {
        if (control.GetVisualParent().FindAncestor<InputElement>(element => element.Focusable)?.Focus() != true)
        {
            TopLevel.GetTopLevel(control)?.FocusManager?.Focus(null);
        }
    }

    /// <summary>
    /// Background for pictures and videos. It does not depend on the theme, as in all players.
    /// </summary>
    public static IBrush ScreenBrush { get; } = new SolidColorBrush(Color.FromRgb(0x1b, 0x1b, 0x1b)).ToImmutable();

    /// <summary>
    /// Shows a window which does not block the owner.
    /// </summary>
    public static void ShowOver(Window window, Window? owner)
    {
        if (owner is { IsVisible: true })
        {
            window.Show(owner);
        }
        else
        {
            window.Show();
        }
    }

    /// <summary>
    /// Closes the window by Escape and Cmd+W. The system menu belongs to the main window, so other windows process these keys themselves.
    /// </summary>
    public static void CloseByKeys(Window window) => window.KeyDown += (_, e) =>
    {
        if (!e.Handled && (e.Key == Key.Escape || (e.Key == Key.W && e.KeyModifiers.IsCommand())))
        {
            e.Handled = true;
            window.Close();
        }
    };

    /// <summary>
    /// Executes an action of a button or a menu: the text being typed is written first, errors are shown to the user.
    /// </summary>
    public static void Execute(Action action)
    {
        try
        {
            EditCommands.Flush();
            action();
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Makes panel children equal to the list. Controls which stay in the panel are not detached, so they keep the focus and loaded images.
    /// </summary>
    public static void SetChildren(Panel panel, IReadOnlyList<Control> controls)
    {
        var children = panel.Children;

        for (var i = children.Count - 1; i >= 0; i--)
        {
            if (!controls.Contains(children[i]))
            {
                children.RemoveAt(i);
            }
        }

        for (var i = 0; i < controls.Count; i++)
        {
            var index = children.IndexOf(controls[i]);

            if (index == -1)
            {
                children.Insert(i, controls[i]);
            }
            else if (index != i)
            {
                children.Move(index, i);
            }
        }
    }
}
