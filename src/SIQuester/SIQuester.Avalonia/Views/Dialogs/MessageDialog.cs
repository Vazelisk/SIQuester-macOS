using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Orientation = Avalonia.Layout.Orientation;
using SIQuester.Mac.Helpers;
using SIQuester.Model;

namespace SIQuester.Mac.Views.Dialogs;

/// <summary>
/// Defines message kinds. The kind affects the icon only.
/// </summary>
public enum MessageKind
{
    Information,
    Question,
    Warning,
    Error
}

/// <summary>
/// Describes a dialog button.
/// </summary>
/// <param name="Title">Button title.</param>
/// <param name="Result">Dialog result.</param>
/// <param name="IsDefault">Is the button activated by Enter.</param>
/// <param name="IsCancel">Is the button activated by Escape.</param>
/// <param name="Description">Optional description (tooltip).</param>
public sealed record DialogButton(string Title, int Result, bool IsDefault = false, bool IsCancel = false, string? Description = null);

/// <summary>
/// Shows a message with a set of buttons.
/// </summary>
public sealed class MessageDialog : Window
{
    /// <summary>
    /// Result of a dialog closed without a button.
    /// </summary>
    public const int NoResult = -1;

    private readonly string _message;
    private int _result = NoResult;

    /// <summary>
    /// Creates an empty dialog. Required by the XAML infrastructure.
    /// </summary>
    public MessageDialog() : this("", MessageKind.Information, []) { }

    public MessageDialog(string message, MessageKind kind, IReadOnlyList<DialogButton> buttons)
    {
        _message = message;

        Title = AppSettings.ProductName;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        MinWidth = 360;
        MaxWidth = 720;
        MaxHeight = 640;

        var text = new SelectableTextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 600,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 18, 0, 0),
        };

        foreach (var button in buttons)
        {
            panel.Children.Add(CreateButton(button));
        }

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowDefinitions = new RowDefinitions("*,Auto"), Margin = new Thickness(20) };
        var icon = CreateIcon(kind);
        var scroll = new ScrollViewer { Content = text, MaxHeight = 480, Margin = new Thickness(16, 0, 0, 0) };

        Grid.SetColumn(scroll, 1);
        Grid.SetRow(panel, 1);
        Grid.SetColumnSpan(panel, 2);

        body.Children.Add(icon);
        body.Children.Add(scroll);
        body.Children.Add(panel);
        Content = body;

        AutomationProperties.SetName(this, message);
    }

    private Button CreateButton(DialogButton button)
    {
        var control = new Button
        {
            Content = button.Title,
            IsDefault = button.IsDefault,
            IsCancel = button.IsCancel,
            MinWidth = 88,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };

        if (button.IsDefault)
        {
            control.Classes.Add("accent");
        }

        if (!string.IsNullOrEmpty(button.Description))
        {
            ToolTip.SetTip(control, button.Description);
        }

        control.Click += (_, _) =>
        {
            _result = button.Result;
            Close(_result);
        };

        return control;
    }

    private static Control CreateIcon(MessageKind kind)
    {
        var (sign, color) = kind switch
        {
            MessageKind.Question => ("?", Color.Parse("#3B7DD8")),
            MessageKind.Warning => ("!", Color.Parse("#E59A1C")),
            MessageKind.Error => ("×", Color.Parse("#D43A3A")),
            _ => ("i", Color.Parse("#3B7DD8")),
        };

        return new Panel
        {
            Width = 40,
            Height = 40,
            VerticalAlignment = VerticalAlignment.Top,
            Children =
            {
                new Ellipse { Fill = new SolidColorBrush(color) },
                new TextBlock
                {
                    Text = sign,
                    FontSize = 24,
                    FontWeight = FontWeight.Bold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                }
            }
        };
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        // The default button takes focus, so both Enter and Space work as in native dialogs
        this.FindDescendant<Button>(button => button.IsDefault)?.Focus(NavigationMethod.Tab);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Cmd+C / Ctrl+C copies the message text
        if (e.Key == Key.C && (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0)
        {
            Services.MacClipboardService.SetText(_message);
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    /// <summary>
    /// Shows the dialog and returns the result of the pressed button or <see cref="NoResult" />.
    /// </summary>
    public static async Task<int> ShowAsync(Window? owner, string message, MessageKind kind, params DialogButton[] buttons)
    {
        var dialog = new MessageDialog(message, kind, buttons);
        await dialog.ShowModalAsync(owner);
        return dialog._result;
    }
}
