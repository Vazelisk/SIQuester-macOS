using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Shows rounds, themes and questions which will be created.
/// </summary>
internal sealed partial class PackagePreviewView : UserControl
{
    /// <summary>
    /// Answers are shown under questions when the list is narrower.
    /// </summary>
    private const double NarrowWidth = 560;

    /// <summary>
    /// There is enough space for long answers when the list is wider.
    /// </summary>
    private const double WideWidth = 880;

    private const double DropMarkWidth = 3;

    private PreviewViewModel? _viewModel;

    /// <summary>
    /// List of rounds, themes and questions.
    /// </summary>
    public ListBox List => rows;

    public PackagePreviewView()
    {
        InitializeComponent();

        // The list uses arrows for its own selection, so the keys are taken before it
        rows.AddHandler(KeyDownEvent, OnRowsKeyDown, RoutingStrategies.Tunnel);

        rows.SizeChanged += (_, e) =>
        {
            rows.Classes.Set("narrow", e.NewSize.Width < NarrowWidth);
            rows.Classes.Set("wide", e.NewSize.Width > WideWidth);
        };

        rows.ContainerPrepared += (_, e) => ItemDrag.SetTarget(e.Container, (item, point, _) => GetDropPlace(e.Container, item, point));
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel != null)
        {
            _viewModel.ScrollRequested -= rows.ScrollIntoView;
        }

        _viewModel = DataContext as PreviewViewModel;

        if (_viewModel != null)
        {
            _viewModel.ScrollRequested += rows.ScrollIntoView;
        }
    }

    private void OnProblemClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: WizardProblem problem })
        {
            _viewModel?.ShowProblem(problem);
        }
    }

    private void OnFramePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: FrameItem { File: not null } frame } control || _viewModel is not { } viewModel)
        {
            return;
        }

        viewModel.SelectedFrame = frame;

        if (viewModel.CanMoveFrames)
        {
            ItemDrag.Prepare(control, frame, frame.Name, e);
        }
    }

    /// <summary>
    /// Finds a place for the dragged file between files of the question.
    /// </summary>
    private DropPlace? GetDropPlace(Control container, object item, Point point)
    {
        if (item is not FrameItem frame || _viewModel is not { CanMoveFrames: true } viewModel)
        {
            return null;
        }

        var nearest = container.GetVisualDescendants()
            .OfType<FrameView>()
            .Where(view => view.Classes.Contains("movable") && view.IsEffectivelyVisible)
            .Select(view => (Item: view.DataContext as FrameItem, Area: new Rect(view.TranslatePoint(default, container) ?? default, view.Bounds.Size)))
            .Where(place => place.Item?.File != null)
            .OrderBy(place => Math.Abs(place.Area.Center.Y - point.Y) > place.Area.Height / 2 ? 1 : 0) // Files can stand in several lines
            .ThenBy(place => Math.Abs(place.Area.Center.X - point.X))
            .FirstOrDefault();

        if (nearest.Item == null || nearest.Item.File == frame.File)
        {
            return null;
        }

        var isAfter = point.X > nearest.Area.Center.X;
        var x = isAfter ? nearest.Area.Right - DropMarkWidth : nearest.Area.X - DropMarkWidth;
        return new DropPlace(new Rect(x, nearest.Area.Y, DropMarkWidth, nearest.Area.Height), () => viewModel.DropFrame(frame, nearest.Item, isAfter));
    }

    private void OnRowsKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Left or Key.Right && _viewModel != null)
        {
            _viewModel.SelectNextFrame(e.Key == Key.Left ? -1 : 1);
            e.Handled = true;
        }
    }
}
