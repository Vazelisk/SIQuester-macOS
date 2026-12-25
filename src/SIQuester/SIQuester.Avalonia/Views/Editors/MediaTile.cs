using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using System.Runtime.CompilerServices;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Shows a media item as a picture. When there is no picture to show, there are an icon, a name and a button instead.
/// </summary>
internal sealed class MediaTile : PicturePlace
{
    /// <summary>
    /// Maximum width of a single picture relative to its maximum height.
    /// </summary>
    private const double SingleWidthScale = 1.8;

    private const double MessageFontSize = 11;

    /// <summary>
    /// Sizes of loaded pictures. A picture which is shown again gets its place before it is loaded, so the document does not jump while it is scrolled.
    /// </summary>
    private static readonly ConditionalWeakTable<MediaOwnerViewModel, StrongBox<Size>> PictureSizes = [];

    private readonly ContentItem _item;
    private readonly MediaOwnerViewModel? _media;
    private readonly double _imageSize;
    private readonly bool _isFrame;
    private TileMessage? _message;
    private string? _messageText;

    /// <summary>
    /// Shown picture. Null for other types of media and for missing files.
    /// </summary>
    public MediaImage? Image { get; }

    /// <summary>
    /// Text shown instead of the picture. Null when there is no such text.
    /// </summary>
    public string? Message => _messageText;

    /// <summary>
    /// Creates a tile.
    /// </summary>
    /// <param name="item">Media item.</param>
    /// <param name="media">Owner of the shown file. Null when the file is missing.</param>
    /// <param name="isFrame">The item is a part of a timeline: all its tiles have the same proportions.</param>
    /// <param name="imageSize">Maximum height of a single picture and maximum width of a frame.</param>
    /// <param name="play">Plays a sound or a video.</param>
    /// <param name="replaceFile">Selects another file instead of the missing one.</param>
    public MediaTile(ContentItem item, MediaOwnerViewModel? media, bool isFrame, double imageSize, Action play, Action replaceFile)
    {
        (_item, _media, _isFrame, _imageSize) = (item, media, isFrame, imageSize);

        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Top;
        MaxWidth = imageSize;

        if (media == null)
        {
            ShowMissingFile(replaceFile);
        }
        else if (item.Type == ContentTypes.Image)
        {
            Image = new MediaImage { DecodeWidth = (int)Math.Ceiling(isFrame ? imageSize : imageSize * SingleWidthScale) };
            Image.PropertyChanged += Image_PropertyChanged;
            Children.Add(Image);

            if (!isFrame)
            {
                SetPictureSize(PictureSizes.TryGetValue(media, out var size) ? size.Value : new Size(DefaultAspect, 1) * imageSize);
            }
        }
        else
        {
            ShowOtherMedia(play);
        }
    }

    /// <summary>
    /// Shows the file when it is ready.
    /// </summary>
    public void Update()
    {
        if (Image == null || _media == null)
        {
            return;
        }

        Image.Media = _media.MediaSource;
        UpdateMessage();
    }

    private void Image_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Avalonia.Controls.Image.SourceProperty && Image?.Source is Bitmap bitmap && _media != null)
        {
            var size = new Size(bitmap.PixelSize.Width, bitmap.PixelSize.Height);
            PictureSizes.AddOrUpdate(_media, new StrongBox<Size>(size));

            if (!_isFrame)
            {
                SetPictureSize(size);
            }
        }

        if (e.Property == Avalonia.Controls.Image.SourceProperty || e.Property == MediaImage.HasErrorProperty)
        {
            UpdateMessage();
        }
    }

    /// <summary>
    /// A single picture takes only the place it needs, small ones are not enlarged.
    /// </summary>
    private void SetPictureSize(Size size)
    {
        Aspect = size.Width / size.Height;
        MaxWidth = Math.Min(size.Width, _imageSize * SingleWidthScale);
        MaxHeight = Math.Min(size.Height, _imageSize);
    }

    #region Messages

    private void ShowMessage(string? text, Func<TileMessage> create)
    {
        if (text == _messageText)
        {
            return;
        }

        if (_message != null)
        {
            Children.Remove(_message);
            _message = null;
        }

        _messageText = text;

        if (text != null)
        {
            Children.Add(_message = create());
        }
    }

    /// <summary>
    /// Explains why there is no picture. Files of the package are loaded very quickly, so only slow links are described while they are being loaded.
    /// </summary>
    private string? GetPictureState()
    {
        if (Image?.Source != null)
        {
            return null;
        }

        var hasError = Image?.HasError == true || _media is { MediaSource: null, ErrorMessage: not null };

        if (_item.IsRef)
        {
            return hasError ? Loc.T("Нет просмотра", "No preview") : null;
        }

        return hasError ? Loc.T("Не удалось загрузить", "Cannot be loaded") : Loc.T("Загрузка…", "Loading…");
    }

    private void UpdateMessage()
    {
        var text = GetPictureState();

        ShowMessage(text, () =>
        {
            // The picture stays in the package: the game can support formats which are unknown to the editor
            var icon = _item.IsRef ? EditorUi.CreateIcon("app_image", 24) : EditorUi.CreateIcon(EditorUi.LinkIcon, 20, "AccentBrush");
            var (name, state) = (CreateCaption(_item.Value, _item.IsRef ? 1 : 2), CreateCaption(text!));
            return new TileMessage([icon, name, state], name, icon, state);
        });
    }

    private void ShowMissingFile(Action replaceFile)
    {
        var title = Loc.T("Файл не найден", "File not found");

        ShowMessage(title, () =>
        {
            var (icon, state, name) = (EditorUi.CreateIcon("app_warning", 18, "WarningBrush"), CreateCaption(title), CreateCaption(_item.Value));
            var button = EditorUi.CreateTextButton(Loc.T("Заменить…", "Replace…"), replaceFile, "mac_folder", "WarningBrush");
            button.HorizontalAlignment = HorizontalAlignment.Center;
            return new TileMessage([icon, state, name, button], button, state, icon, name);
        });
    }

    /// <summary>
    /// Shows a sound, a video or an HTML page.
    /// </summary>
    private void ShowOtherMedia(Action play)
    {
        if (_item.Type == ContentTypes.Video)
        {
            this.WithResource(BackgroundProperty, "ContentItemDurationBrush");
        }

        ShowMessage(_item.Value, () =>
        {
            var name = CreateCaption(_item.Value);

            Control icon = _item.Type == ContentTypes.Html
                ? EditorUi.CreateIcon(ContentItemView.GetIcon(_item.Type), 24)
                : EditorUi.CreateButton("app_play", Strings.Start, play, 22, "AccentBrush");

            icon.HorizontalAlignment = HorizontalAlignment.Center;
            return new TileMessage([icon, name], icon, name);
        });
    }

    private static TextBlock CreateCaption(string text, int maxLines = 1) => new TextBlock
    {
        Text = text,
        FontSize = MessageFontSize,
        MaxLines = maxLines,
        TextWrapping = maxLines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap,
        TextAlignment = TextAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    }.WithResource(TextBlock.ForegroundProperty, "SecondaryForegroundBrush");

    #endregion
}
