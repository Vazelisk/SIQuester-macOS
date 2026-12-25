using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using SIQuester.Mac.Services.Media;
using SIQuester.ViewModel.Contracts;

namespace SIQuester.Mac.Controls;

/// <summary>
/// Shows a package image. The image is decoded in background to the display size and only while the control is visible.
/// </summary>
/// <example>
/// <code>&lt;c:MediaImage Media="{Binding MediaSource}" DecodeWidth="400" MaxWidth="200" MaxHeight="200" /&gt;</code>
/// </example>
public sealed class MediaImage : Image
{
    public static readonly StyledProperty<IMedia?> MediaProperty = AvaloniaProperty.Register<MediaImage, IMedia?>(nameof(Media));

    public static readonly StyledProperty<string?> PathProperty = AvaloniaProperty.Register<MediaImage, string?>(nameof(Path));

    public static readonly StyledProperty<int> DecodeWidthProperty = AvaloniaProperty.Register<MediaImage, int>(nameof(DecodeWidth), 400);

    public static readonly DirectProperty<MediaImage, bool> HasErrorProperty =
        AvaloniaProperty.RegisterDirect<MediaImage, bool>(nameof(HasError), image => image.HasError);

    private CancellationTokenSource? _loading;
    private TopLevel? _topLevel;
    private bool _hasError;

    protected override Type StyleKeyOverride => typeof(Image);

    /// <summary>
    /// Media object. Its Uri is a local path of the unpacked file or an external link.
    /// </summary>
    public IMedia? Media
    {
        get => GetValue(MediaProperty);
        set => SetValue(MediaProperty, value);
    }

    /// <summary>
    /// Image path or link. Used when there is no <see cref="Media" />.
    /// </summary>
    public string? Path
    {
        get => GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    /// <summary>
    /// Maximum decoded width in device-independent units. Multiplied by the screen scale.
    /// </summary>
    public int DecodeWidth
    {
        get => GetValue(DecodeWidthProperty);
        set => SetValue(DecodeWidthProperty, value);
    }

    /// <summary>
    /// The image cannot be loaded.
    /// </summary>
    public bool HasError
    {
        get => _hasError;
        private set => SetAndRaise(HasErrorProperty, ref _hasError, value);
    }

    public MediaImage()
    {
        Stretch = Stretch.Uniform;
        StretchDirection = StretchDirection.DownOnly;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.ScalingChanged += OnScalingChanged;
        Load();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _topLevel?.ScalingChanged -= OnScalingChanged;
        _topLevel = null;
        _loading?.Cancel();
        _loading = null;
        Source = null;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == MediaProperty || change.Property == PathProperty || change.Property == DecodeWidthProperty)
        {
            Load();
        }
    }

    /// <summary>
    /// The window has been moved to a display with another density: a picture decoded for the previous one would be blurred.
    /// </summary>
    private void OnScalingChanged(object? sender, EventArgs e) => Load();

    private async void Load()
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }

        _loading?.Cancel();
        var uri = Media?.Uri ?? Path;

        if (string.IsNullOrEmpty(uri))
        {
            _loading = null;
            Source = null;
            HasError = false;
            return;
        }

        var loading = _loading = new CancellationTokenSource();

        try
        {
            var bitmap = await ThumbnailCache.GetAsync(uri, (int)Math.Ceiling(DecodeWidth * topLevel.RenderScaling), loading.Token);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (_loading == loading)
                {
                    Source = bitmap;
                    HasError = bitmap == null;
                }
            });
        }
        catch (OperationCanceledException)
        {
        }
    }
}
