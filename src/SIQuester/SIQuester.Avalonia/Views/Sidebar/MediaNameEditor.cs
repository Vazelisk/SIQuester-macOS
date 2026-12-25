using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Views.Sidebar;

/// <summary>
/// Edits a name of a media file in a flyout. Characters which cannot be used are refused with an explanation, the extension cannot be changed.
/// </summary>
internal sealed class MediaNameEditor : UserControl
{
    private readonly string _currentName;
    private readonly IReadOnlyCollection<string> _otherNames;
    private readonly TextBlock _message = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, IsVisible = false };

    private readonly Button _acceptButton = new()
    {
        Content = Loc.T("Переименовать", "Rename"),
        Classes = { "accent" },
        HorizontalAlignment = HorizontalAlignment.Right
    };

    /// <summary>
    /// Name field without the extension.
    /// </summary>
    internal TextBox NameBox { get; } = new() { MinWidth = 220 };

    /// <summary>
    /// Explanation shown under the field.
    /// </summary>
    internal string? Message => _message.IsVisible ? _message.Text : null;

    /// <summary>
    /// The user has finished editing. The new name is passed, or null when nothing has to be changed.
    /// </summary>
    public event Action<string?>? Completed;

    public MediaNameEditor(string currentName, IReadOnlyCollection<string> otherNames)
    {
        _currentName = currentName;
        _otherNames = otherNames;

        NameBox.Text = Path.GetFileNameWithoutExtension(currentName);
        NameBox.AddHandler(TextInputEvent, OnTextInput, RoutingStrategies.Tunnel);
        NameBox.TextChanged += (_, _) => Validate();
        _message[!TextBlock.ForegroundProperty] = new DynamicResourceExtension("ErrorBrush");
        _acceptButton.Click += (_, _) => TryAccept();

        var extension = new TextBlock { Text = Path.GetExtension(currentName), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        DockPanel.SetDock(extension, Dock.Right);

        Content = new StackPanel
        {
            Width = 280,
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = Loc.T("Новое имя файла", "New file name") },
                new DockPanel { Children = { extension, NameBox } },
                _message,
                _acceptButton
            }
        };
    }

    private string NewName => MediaFileName.Create(NameBox.Text ?? "", _currentName);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        Dispatcher.UIThread.Post(() =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        }, DispatcherPriority.Loaded);
    }

    private void OnTextInput(object? sender, TextInputEventArgs e)
    {
        if (e.Text?.All(MediaFileName.IsAllowed) == false)
        {
            e.Handled = true;
            ShowMessage(MediaFileName.ForbiddenCharactersMessage);
        }
    }

    private string? Validate()
    {
        var error = MediaFileName.Validate(NewName, _otherNames);
        ShowMessage(error);
        _acceptButton.IsEnabled = error == null;
        return error;
    }

    private void ShowMessage(string? message)
    {
        _message.Text = message;
        _message.IsVisible = message != null;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key == Key.Enter)
        {
            TryAccept();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Completed?.Invoke(null);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Finishes editing if the name is valid.
    /// </summary>
    public bool TryAccept()
    {
        if (Validate() != null)
        {
            return false;
        }

        var name = NewName;
        Completed?.Invoke(name == _currentName ? null : name);
        return true;
    }
}
