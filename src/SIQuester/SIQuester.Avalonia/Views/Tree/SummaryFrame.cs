using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Small picture of a content item with its duration. The control is reused for other items while the tree is being scrolled.
/// </summary>
internal sealed class SummaryFrame : Border
{
    /// <summary>
    /// Most frames have 16:9 proportions.
    /// </summary>
    private const double FrameWidth = 84;
    private const double FrameHeight = 48;

    /// <summary>
    /// Width of the picture in the tooltip.
    /// </summary>
    private const int PreviewWidth = 380;

    private readonly MediaImage _image = new() { DecodeWidth = (int)FrameWidth, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _durationText = new();
    private readonly Border _duration;
    private readonly Panel _panel;
    private Icon? _warning;
    private SummaryItem? _item;

    protected override Type StyleKeyOverride => typeof(Border);

    /// <summary>
    /// Shown item. Null releases the picture: the frame waits for another item.
    /// </summary>
    public SummaryItem? Item
    {
        get => _item;
        set
        {
            if (this.IsAttachedToVisualTree())
            {
                Watch(value);
            }

            _item = value;
            _duration.IsVisible = value?.Duration > TimeSpan.Zero;
            _durationText.Text = value == null ? "" : DurationText.FormatWithUnits(value.Duration);
            ShowMedia();
        }
    }

    public SummaryFrame()
    {
        Classes.Add("summaryFrame");
        Width = FrameWidth;
        Height = FrameHeight;

        _duration = new Border { Classes = { "summaryDuration" }, Child = _durationText };
        Child = _panel = new Panel { Children = { _image, _duration } };

        ToolTip.AddToolTipOpeningHandler(this, (_, _) => ShowPreview());
        _image.PropertyChanged += Image_PropertyChanged;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        if (_item != null)
        {
            _item.Source.PropertyChanged += Source_PropertyChanged;
            ShowMedia(); // The file could be loaded before the frame was shown
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Watch(null);
        base.OnDetachedFromVisualTree(e);
    }

    private void Watch(SummaryItem? item)
    {
        if (_item != null)
        {
            _item.Source.PropertyChanged -= Source_PropertyChanged;
        }

        if (item != null)
        {
            item.Source.PropertyChanged += Source_PropertyChanged;
        }
    }

    /// <summary>
    /// Files are loaded by background threads. They are loaded again when the file is added or replaced.
    /// </summary>
    private void Source_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.UIThread.Post(ShowMedia);

    private void Image_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == MediaImage.HasErrorProperty)
        {
            ShowWarning();
        }
    }

    private void ShowMedia()
    {
        _image.Media = _item?.Source.MediaSource;
        ShowWarning();
    }

    /// <summary>
    /// Shows a problem with the picture: a large icon instead of a missing picture or a small one over a too large file.
    /// </summary>
    private void ShowWarning()
    {
        var isLoaded = _image.Media != null && !_image.HasError;
        var message = _item?.Source.ErrorMessage ?? (_image.HasError ? Loc.T("Не удалось показать изображение", "The image cannot be shown") : null);

        if (_warning != null)
        {
            _panel.Children.Remove(_warning);
            _warning = null;
        }

        if (message != null)
        {
            _warning = new Icon { Classes = { "summaryWarning" }, Data = EditorUi.GetGeometry("app_warning"), IconSize = isLoaded ? 13 : 20 };
            _warning.Classes.Set("small", isLoaded);
            _panel.Children.Add(_warning);
        }

        ToolTip.SetTip(this, message == null ? _item?.Text : $"{_item?.Text}{Environment.NewLine}{message}");
    }

    /// <summary>
    /// Shows a larger picture in the tooltip. It is loaded only when the tooltip is opened.
    /// </summary>
    private void ShowPreview()
    {
        if (_image is not { Media: { } media, Source.Size: { Width: > 0, Height: > 0 } size } || ToolTip.GetTip(this) is not string text)
        {
            return;
        }

        var preview = new MediaImage
        {
            Media = media,
            DecodeWidth = PreviewWidth,
            Width = PreviewWidth,
            Height = PreviewWidth * size.Height / size.Width,
            StretchDirection = StretchDirection.Both
        };

        ToolTip.SetTip(this, new StackPanel
        {
            Spacing = 4,
            Children = { preview, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = PreviewWidth } }
        });
    }
}
