using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Shows a picture with a point and a circle of accepted answers. In the interactive mode the point can be moved and the picture can be zoomed.
/// </summary>
internal sealed class PointCanvas : Control
{
    /// <summary>
    /// Change of the scale made by a key, a button or a step of the wheel.
    /// </summary>
    public const double ZoomStep = 1.2;

    private const double MaxZoom = 10;

    /// <summary>
    /// Shift of the point by an arrow key. Equals to the accuracy of the stored value.
    /// </summary>
    private const double KeyStep = 0.01;

    private const double LargeKeyStep = 0.05;

    private static readonly IBrush CircleFill = new SolidColorBrush(Color.Parse("#22FFA500"));
    private static readonly IPen CirclePen = new Pen(Brushes.Orange, 2);
    private static readonly IBrush DotBrush = new SolidColorBrush(Color.Parse("#28C840"));

    public static readonly StyledProperty<IBrush?> BackgroundProperty = Border.BackgroundProperty.AddOwner<PointCanvas>();

    private readonly bool _isInteractive;
    private Bitmap? _picture;
    private Point? _point;
    private double _deviation;
    private double _zoom = 1;
    private Vector _offset;
    private Point? _panStart;

    static PointCanvas() => AffectsRender<PointCanvas>(BackgroundProperty);

    /// <summary>
    /// Raised when the user has moved the point.
    /// </summary>
    public event Action? PointChanged;

    /// <summary>
    /// Raised when the scale is changed.
    /// </summary>
    public event Action? ZoomChanged;

    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <summary>
    /// Shown picture.
    /// </summary>
    public Bitmap? Picture
    {
        get => _picture;
        set
        {
            _picture = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Relative position of the point or null if it has not been selected yet.
    /// </summary>
    public Point? Point
    {
        get => _point;
        set
        {
            _point = value is { } point ? PointGeometry.Limit(point) : null;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Allowed deviation.
    /// </summary>
    public double Deviation
    {
        get => _deviation;
        set
        {
            _deviation = value;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Scale of the picture: 1 means that the whole picture is visible.
    /// </summary>
    public double Zoom
    {
        get => _zoom;
        set => SetZoom(value, new Point(Bounds.Width / 2, Bounds.Height / 2));
    }

    /// <summary>
    /// Pixel size of the picture.
    /// </summary>
    public Size PictureSize => _picture == null ? default : new Size(_picture.PixelSize.Width, _picture.PixelSize.Height);

    /// <summary>
    /// Place of the picture inside the control.
    /// </summary>
    public Rect PictureBounds => PointGeometry.GetPictureBounds(Bounds.Size, PictureSize, _zoom, _offset);

    public PointCanvas(bool isInteractive)
    {
        _isInteractive = isInteractive;
        ClipToBounds = true;
        this.WithResource(BackgroundProperty, "MediaCardBrush");

        if (isInteractive)
        {
            Focusable = true;
            FocusAdorner = null;
            Cursor = new Cursor(StandardCursorType.Cross);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_isInteractive || _picture == null)
        {
            return default;
        }

        return PointGeometry.GetPictureBounds(
            new Size(
                double.IsInfinity(availableSize.Width) ? PictureSize.Width : availableSize.Width,
                double.IsInfinity(availableSize.Height) ? PictureSize.Height : availableSize.Height),
            PictureSize).Size;
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Background ?? Brushes.Transparent, new Rect(Bounds.Size));

        if (_picture == null)
        {
            return;
        }

        var bounds = PictureBounds;

        // The picture is slightly faded, so the mark is visible over any colours
        using (context.PushOpacity(_isInteractive ? 0.75 : 1))
        {
            context.DrawImage(_picture, new Rect(_picture.Size), bounds);
        }

        if (_point is not { } point)
        {
            return;
        }

        var center = PointGeometry.ToAbsolute(point, bounds);
        var radius = PointGeometry.GetRadius(_deviation, bounds);

        context.DrawEllipse(CircleFill, CirclePen, center, radius, radius);

        var size = _isInteractive ? 1 : 0.7;
        context.DrawEllipse(null, new Pen(Brushes.White, 4 * size), center, 7 * size, 7 * size);
        context.DrawEllipse(null, new Pen(Brushes.Black, 2 * size), center, 7 * size, 7 * size);
        context.DrawEllipse(DotBrush, new Pen(Brushes.White, 1), center, 3 * size, 3 * size);
    }

    #region Interaction

    private void MovePoint(Point point)
    {
        Point = point;
        PointChanged?.Invoke();
    }

    private void SetZoom(double zoom, Point center)
    {
        zoom = Math.Clamp(zoom, 1, MaxZoom);

        if (zoom == _zoom || _picture == null)
        {
            return;
        }

        // The place of the picture under the pointer stays there
        var before = PictureBounds;
        var ratio = zoom / _zoom;
        var topLeft = center - (center - before.TopLeft) * ratio;

        _zoom = zoom;
        _offset = PointGeometry.LimitOffset(Bounds.Size, PictureSize, _zoom, topLeft - PointGeometry.GetPictureBounds(Bounds.Size, PictureSize, _zoom).TopLeft);

        InvalidateVisual();
        ZoomChanged?.Invoke();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (!_isInteractive || _picture == null)
        {
            return;
        }

        var point = e.GetCurrentPoint(this);
        e.Pointer.Capture(this);
        e.Handled = true;

        if (point.Properties.IsLeftButtonPressed)
        {
            MovePoint(PointGeometry.ToRelative(point.Position, PictureBounds));
        }
        else
        {
            _panStart = point.Position;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (e.Pointer.Captured != this || _picture == null)
        {
            return;
        }

        var position = e.GetPosition(this);

        if (_panStart is { } start)
        {
            _offset = PointGeometry.LimitOffset(Bounds.Size, PictureSize, _zoom, _offset + (position - start));
            _panStart = position;
            InvalidateVisual();
        }
        else if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            MovePoint(PointGeometry.ToRelative(position, PictureBounds));
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _panStart = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        if (_isInteractive && e.Delta.Y != 0)
        {
            SetZoom(_zoom * Math.Pow(ZoomStep, e.Delta.Y), e.GetPosition(this));
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (!_isInteractive || _picture == null)
        {
            return;
        }

        var step = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? LargeKeyStep : KeyStep;

        switch (e.Key)
        {
            case Key.Left:
                MoveBy(-step, 0);
                break;

            case Key.Right:
                MoveBy(step, 0);
                break;

            case Key.Up:
                MoveBy(0, -step);
                break;

            case Key.Down:
                MoveBy(0, step);
                break;

            case Key.OemPlus or Key.Add:
                Zoom *= ZoomStep;
                break;

            case Key.OemMinus or Key.Subtract:
                Zoom /= ZoomStep;
                break;

            case Key.D0 or Key.NumPad0:
                Zoom = 1;
                break;

            default:
                return;
        }

        e.Handled = true;

        // The first key press puts the point to the centre
        void MoveBy(double x, double y) => MovePoint(_point is { } point ? point + new Vector(x, y) : new Point(0.5, 0.5));
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        _offset = PointGeometry.LimitOffset(Bounds.Size, PictureSize, _zoom, _offset);
    }

    #endregion
}
