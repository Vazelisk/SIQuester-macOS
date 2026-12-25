using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Media;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Edits an answer which is a point on the last picture of the question.
/// </summary>
internal sealed class PointAnswerEditor : StackPanel
{
    private const double PreviewWidth = 220;
    private const double PreviewHeight = 130;

    private readonly QuestionViewModel _question;
    private readonly AnswerWatcher _watcher;
    private readonly PointCanvas _preview = new(false) { MaxWidth = PreviewWidth, MaxHeight = PreviewHeight, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _selectButton;
    private readonly TextBlock _hint = EditorUi.CreateHint(Loc.T(
        "Последним элементом вопроса должно быть изображение: на нём игроки покажут точку",
        "The last item of the question must be an image: players will show a point on it"));

    private ContentItemsViewModel? _content;
    private CancellationTokenSource? _loading;

    public DecimalBox XBox { get; } = new DecimalBox { PlaceholderText = "X" }.WithToolTip("X");

    public DecimalBox YBox { get; } = new DecimalBox { PlaceholderText = "Y" }.WithToolTip("Y");

    public DecimalBox DeviationBox { get; } = new DecimalBox { Maximum = PointGeometry.MaxDeviation }.WithToolTip(Strings.AnswerDeviation);

    /// <summary>
    /// Opens a window with the picture.
    /// </summary>
    public Button SelectButton => _selectButton;

    /// <summary>
    /// Small picture with the point.
    /// </summary>
    public PointCanvas Preview => _preview;

    /// <summary>
    /// Explanation why a point cannot be selected. Null when everything is all right.
    /// </summary>
    public string? Hint => _hint.IsVisible ? _hint.Text : null;

    /// <summary>
    /// Picture for the answer. Null when the last item of the question is not a picture.
    /// </summary>
    private ContentItemViewModel? Picture =>
        QuestionParameters.Find(_question, QuestionParameterNames.Question)?.ContentValue?.LastOrDefault() is { Model.Type: ContentTypes.Image } item ? item : null;

    public PointAnswerEditor(QuestionViewModel question)
    {
        _question = question;
        _watcher = new AnswerWatcher(question, Update);
        _selectButton = EditorUi.CreateButton("app_edit", Strings.SelectPointHint, SelectPoint, 15);

        Spacing = 4;
        _hint.MaxWidth = 300;
        _hint.HorizontalAlignment = HorizontalAlignment.Left;
        _hint.Margin = new Thickness(3, 0);
        _preview.Cursor = new Cursor(StandardCursorType.Hand);
        _preview.WithToolTip(Strings.SelectPointHint);
        _preview.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            EditorUi.Execute(SelectPoint);
        };

        XBox.ValueChanged += _ => WritePoint();
        YBox.ValueChanged += _ => WritePoint();
        DeviationBox.ValueChanged += value => QuestionParameters.SetDeviation(_question, value);

        foreach (var box in new[] { XBox, YBox, DeviationBox })
        {
            box.WithResource(BackgroundProperty, "RightAnswerBrush");
        }

        Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            Children =
            {
                XBox,
                YBox,
                new TextBlock { Text = Strings.Deviation, FontSize = 18, VerticalAlignment = VerticalAlignment.Center }.WithResource(TextBlock.ForegroundProperty, "WindowForegroundBrush"),
                DeviationBox,
                _selectButton
            }
        });

        Children.Add(_preview);
        Children.Add(_hint);
        Update();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        _watcher.Start();
        _content = QuestionParameters.Find(_question, QuestionParameterNames.Question)?.ContentValue;

        if (_content != null)
        {
            _content.CollectionChanged += Content_CollectionChanged;
        }

        Update();
        LoadPicture();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _watcher.Stop();
        _loading?.Cancel();

        if (_content != null)
        {
            _content.CollectionChanged -= Content_CollectionChanged;
            _content = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    private void Content_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Dispatcher.UIThread.Post(LoadPicture);

    private void Update()
    {
        var hasPoint = PointGeometry.TryParse(QuestionParameters.GetAnswer(_question), out var point, out _);

        XBox.Value = hasPoint ? point.X : null;
        YBox.Value = hasPoint ? point.Y : null;
        DeviationBox.Value = QuestionParameters.GetDeviation(_question);

        _preview.Point = hasPoint ? point : null;
        _preview.Deviation = DeviationBox.Value ?? 0;
    }

    /// <summary>
    /// Shows the current last picture of the question.
    /// </summary>
    private async void LoadPicture()
    {
        _loading?.Cancel();
        var loading = _loading = new CancellationTokenSource();
        var picture = Picture;

        _selectButton.IsEnabled = picture != null;
        _hint.IsVisible = picture == null;
        _preview.IsVisible = picture != null;

        if (picture == null)
        {
            _preview.Picture = null;
            return;
        }

        try
        {
            var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            var bitmap = await GetPictureUriAsync(picture) is { } uri ? await ThumbnailCache.GetAsync(uri, (int)(PreviewWidth * scale), loading.Token) : null;

            Dispatcher.UIThread.Post(() =>
            {
                if (_loading == loading)
                {
                    _preview.Picture = bitmap;
                }
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    private static async Task<string?> GetPictureUriAsync(ContentItemViewModel picture) =>
        ContentOperations.FindMedia(picture) is { } media ? (await media.LoadMediaAsync())?.Uri : null;

    private void WritePoint()
    {
        // The proportions are known from the previous answer or from the picture
        PointGeometry.TryParse(QuestionParameters.GetAnswer(_question), out _, out var aspect);
        var size = _preview.PictureSize;

        var point = new Point(XBox.Value ?? 0.5, YBox.Value ?? 0.5);
        QuestionParameters.SetAnswer(_question, PointGeometry.Format(point, aspect ?? (size.Height > 0 ? size.Width / size.Height : 1)));
    }

    private async void SelectPoint()
    {
        try
        {
            if (Picture is not { } picture || await GetPictureUriAsync(picture) is not { } uri)
            {
                return;
            }

            var result = await PointWindow.ShowAsync(
                TopLevel.GetTopLevel(this) as Window,
                uri,
                QuestionParameters.GetAnswer(_question),
                QuestionParameters.GetDeviation(_question));

            if (result == null)
            {
                return;
            }

            QuestionParameters.Change(_question, () =>
            {
                QuestionParameters.SetAnswer(_question, result.Answer);

                if (result.Deviation != QuestionParameters.GetDeviation(_question))
                {
                    QuestionParameters.SetDeviation(_question, result.Deviation);
                }
            });
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }
}
