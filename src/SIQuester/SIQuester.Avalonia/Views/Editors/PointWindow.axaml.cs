using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Media;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Point selected on a picture.
/// </summary>
/// <param name="Answer">Text of the answer: coordinates and aspect ratio.</param>
/// <param name="Deviation">Allowed deviation.</param>
internal sealed record PointAnswer(string Answer, double Deviation);

/// <summary>
/// Allows to select a point on a picture and a size of the area with accepted answers.
/// </summary>
internal sealed partial class PointWindow : Window
{
    /// <summary>
    /// Bigger pictures are reduced: details of this size are enough for any zoom.
    /// </summary>
    private const int MaxPictureWidth = 4096;

    /// <summary>
    /// Offered for a new point: it is almost impossible to click a place without any deviation.
    /// </summary>
    private const double DefaultDeviation = 0.05;

    private readonly string _uri = "";
    private bool _isUpdating;
    private PointAnswer? _result;

    /// <summary>
    /// Picture with the point.
    /// </summary>
    internal PointCanvas Canvas { get; } = new(true);

    internal DecimalBox XBox { get; } = new();

    internal DecimalBox YBox { get; } = new();

    internal DecimalBox DeviationBox { get; } = new() { Maximum = PointGeometry.MaxDeviation };

    internal Slider DeviationSlider => deviationSlider;

    internal Button AcceptButton => acceptButton;

    internal Button CancelButton => cancelButton;

    /// <summary>
    /// Shown scale of the picture.
    /// </summary>
    internal string? ScaleText => zoomReset.Content as string;

    /// <summary>
    /// Creates an empty window. Required by the XAML infrastructure.
    /// </summary>
    public PointWindow()
    {
        InitializeComponent();

        area.Children.Insert(0, Canvas);
        xPlace.Child = XBox;
        yPlace.Child = YBox;
        deviationPlace.Child = DeviationBox;

        Canvas.PointChanged += ShowPoint;
        Canvas.ZoomChanged += () => zoomReset.Content = $"{Math.Round(Canvas.Zoom * 100)} %";

        XBox.ValueChanged += _ => Canvas.Point = new Point(XBox.Value ?? 0.5, YBox.Value ?? 0.5);
        YBox.ValueChanged += _ => Canvas.Point = new Point(XBox.Value ?? 0.5, YBox.Value ?? 0.5);
        DeviationBox.ValueChanged += SetDeviation;

        deviationSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == RangeBase.ValueProperty && !_isUpdating)
            {
                SetDeviation(deviationSlider.Value);
            }
        };

        zoomIn.Click += (_, _) => Canvas.Zoom *= PointCanvas.ZoomStep;
        zoomOut.Click += (_, _) => Canvas.Zoom /= PointCanvas.ZoomStep;
        zoomReset.Click += (_, _) => Canvas.Zoom = 1;
        acceptButton.Click += (_, _) => Accept();
        cancelButton.Click += (_, _) => Close();

        EditorUi.CloseByKeys(this);
        SetDeviation(0);
    }

    /// <summary>
    /// Creates a window for the picture.
    /// </summary>
    /// <param name="uri">Path or web address of the picture.</param>
    /// <param name="answer">Current answer.</param>
    /// <param name="deviation">Current deviation.</param>
    public PointWindow(string uri, string answer, double deviation) : this()
    {
        _uri = uri;

        if (PointGeometry.TryParse(answer, out var point, out _))
        {
            Canvas.Point = point;
            SetDeviation(deviation);
        }
        else
        {
            SetDeviation(deviation > 0 ? deviation : DefaultDeviation);
        }

        ShowPoint();
    }

    private void ShowPoint()
    {
        XBox.Value = Canvas.Point?.X;
        YBox.Value = Canvas.Point?.Y;
        UpdateState();
    }

    private void SetDeviation(double value)
    {
        value = PointGeometry.LimitDeviation(value);
        _isUpdating = true;

        try
        {
            deviationSlider.Value = value;
            DeviationBox.Value = value;
            Canvas.Deviation = value;
        }
        finally
        {
            _isUpdating = false;
        }
    }

    private void UpdateState() => acceptButton.IsEnabled = Canvas.Picture != null && Canvas.Point != null;

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        try
        {
            message.Text = Loc.T("Загрузка…", "Loading…");
            Canvas.Picture = await ThumbnailCache.GetAsync(_uri, MaxPictureWidth);
            message.Text = Canvas.Picture == null ? Loc.T("Не удалось открыть изображение", "The image cannot be opened") : "";
            UpdateState();
            Canvas.Focus();
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    private void Accept()
    {
        XBox.Commit();
        YBox.Commit();
        DeviationBox.Commit();

        if (Canvas.Point is not { } point || Canvas.PictureSize is not { Height: > 0 } size)
        {
            return;
        }

        _result = new PointAnswer(PointGeometry.Format(point, size.Width / size.Height), Canvas.Deviation);
        Close();
    }

    /// <summary>
    /// Shows the window. Returns null if it has been cancelled.
    /// </summary>
    public static async Task<PointAnswer?> ShowAsync(Window? owner, string uri, string answer, double deviation)
    {
        var window = new PointWindow(uri, answer, deviation);
        await window.ShowModalAsync(owner);
        return window._result;
    }
}
