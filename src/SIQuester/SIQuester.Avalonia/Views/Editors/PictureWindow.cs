using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Shows pictures of a question one by one in a big size.
/// </summary>
internal sealed class PictureWindow : Window
{
    private readonly ContentItemsView _view;
    private readonly ContentItemViewModel[] _pictures;
    private readonly MediaImage _image = new() { DecodeWidth = 1600, Margin = new Thickness(8) };
    private readonly TextBlock _message = CreateText();
    private readonly TextBlock _caption = CreateText();
    private int _index;

    /// <summary>
    /// Shown picture.
    /// </summary>
    internal ContentItemViewModel Current => _pictures[_index];

    /// <summary>
    /// Number and name of the picture.
    /// </summary>
    internal string? Caption => _caption.Text;

    /// <summary>
    /// Text shown instead of a picture which cannot be opened.
    /// </summary>
    internal string? Message => _message.IsVisible ? _message.Text : null;

    internal MediaImage Image => _image;

    protected override Type StyleKeyOverride => typeof(Window);

    private PictureWindow(ContentItemsView view, ContentItemViewModel[] pictures, int index)
    {
        _view = view;
        _pictures = pictures;
        _index = index;

        Width = 1000;
        Height = 660;
        MinWidth = 320;
        MinHeight = 240;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = EditorUi.ScreenBrush;

        EditorUi.CloseByKeys(this);

        _message.Text = Loc.T("Не удалось открыть изображение", "The image cannot be opened");
        _message.IsVisible = false;
        _caption.Margin = new Thickness(8, 4, 8, 10);

        _image.PropertyChanged += (_, e) =>
        {
            if (e.Property == MediaImage.HasErrorProperty)
            {
                _message.IsVisible = _image.HasError;
            }
        };

        DockPanel.SetDock(_caption, Dock.Bottom);
        Content = new DockPanel { Children = { _caption, new Panel { Children = { _image, _message } } } };

        ShowPicture();
    }

    private static TextBlock CreateText() => new()
    {
        Foreground = Brushes.White,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    private async void ShowPicture()
    {
        var picture = Current;

        Title = picture.Model.Value;
        _caption.Text = _pictures.Length > 1 ? $"{_index + 1} / {_pictures.Length}   {picture.Model.Value}" : picture.Model.Value;

        try
        {
            var media = ContentOperations.FindMedia(picture) is { } owner ? await owner.LoadMediaAsync() : null;

            // The user can turn over several pictures while the first one is being unpacked
            if (Current == picture)
            {
                _image.Media = media;
                _message.IsVisible = media == null;
            }
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    /// <summary>
    /// Shows the next or the previous picture.
    /// </summary>
    private void Move(int offset)
    {
        var index = Math.Clamp(_index + offset, 0, _pictures.Length - 1);

        if (index != _index)
        {
            _index = index;
            ShowPicture();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Space or Key.Enter:
                Close();
                break;

            case Key.Left or Key.Up:
                Move(-1);
                break;

            case Key.Right or Key.Down:
                Move(1);
                break;

            case Key.Home:
                Move(-_pictures.Length);
                break;

            case Key.End:
                Move(_pictures.Length);
                break;

            default:
                base.OnKeyDown(e);
                return;
        }

        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        // A click on the left part returns to the previous picture
        Move(e.GetPosition(this).X < Bounds.Width / 3 ? -1 : 1);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);

        if (_view.Items?.Contains(Current) == true)
        {
            _view.Reveal([Current]);
        }
    }

    /// <summary>
    /// Opens the window.
    /// </summary>
    /// <param name="view">List which contains the picture.</param>
    /// <param name="item">Picture to show first.</param>
    public static void Show(ContentItemsView view, ContentItemViewModel item)
    {
        var pictures = view.Items?.Where(content => content.Model.Type == ContentTypes.Image).ToArray() ?? [];
        var index = Array.IndexOf(pictures, item);

        if (index > -1)
        {
            EditorUi.ShowOver(new PictureWindow(view, pictures, index), App.Current?.MainWindow);
        }
    }
}
