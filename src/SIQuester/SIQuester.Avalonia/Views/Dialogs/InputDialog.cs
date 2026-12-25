using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Orientation = Avalonia.Layout.Orientation;
using SIQuester.Mac.Helpers;
using SIQuester.Model;
using SIQuester.Properties;

namespace SIQuester.Mac.Views.Dialogs;

/// <summary>
/// Asks for a text (link, template name, text of an author etc.).
/// </summary>
public sealed class InputDialog : Window
{
    private readonly TextBox _input;
    private string? _result;

    public InputDialog() : this("", false) { }

    public InputDialog(string title, bool multiline)
    {
        Title = AppSettings.ProductName;
        SizeToContent = SizeToContent.Height;
        Width = 520;
        CanResize = multiline;
        CanMinimize = false;
        CanMaximize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _input = new TextBox
        {
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            Height = multiline ? 160 : double.NaN,
            Margin = new Thickness(0, 10, 0, 0),
        };

        var accept = new Button { Content = "OK", MinWidth = 88, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = !multiline, Classes = { "accent" } };
        var cancel = new Button { Content = Properties.Resources.Cancel, MinWidth = 88, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };

        accept.Click += (_, _) => Accept();
        cancel.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap },
                _input,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Thickness(0, 16, 0, 0),
                    Children = { cancel, accept }
                }
            }
        };
    }

    private void Accept()
    {
        _result = _input.Text ?? "";
        Close();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _input.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Enter adds a line in the multiline mode, so Cmd+Enter accepts the text
        if (e.Key == Key.Enter && (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0)
        {
            Accept();
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    /// <summary>
    /// Shows the dialog. Returns null if it has been cancelled.
    /// </summary>
    public static async Task<string?> ShowAsync(Window? owner, string title, bool multiline)
    {
        var dialog = new InputDialog(title, multiline);
        await dialog.ShowModalAsync(owner);
        return dialog._result;
    }
}
