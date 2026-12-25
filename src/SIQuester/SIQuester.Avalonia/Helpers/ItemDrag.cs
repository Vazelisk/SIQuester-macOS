using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Helpers;

/// <summary>
/// Describes a place where a dragged item can be dropped.
/// </summary>
/// <param name="Mark">Insertion line or highlighted area in the coordinates of the drop target control.</param>
/// <param name="Drop">Action executed on drop.</param>
/// <param name="IsArea">Highlight the whole area instead of drawing a line.</param>
public sealed record DropPlace(Rect Mark, Action Drop, bool IsArea = false);

/// <summary>
/// Drag and drop of items inside the application: rounds, themes, questions, content items, media files.
/// </summary>
/// <remarks>
/// System drag and drop is used only for files coming from Finder. Items are dragged by capturing the pointer: this works the same way
/// on all platforms, can be tested without a display and does not keep an undo group opened while the user is thinking.
/// </remarks>
/// <example>
/// <code>
/// // Source: call from the PointerPressed handler (bubble) of the item control
/// ItemDrag.Prepare(control, item, "Вопрос 100", e);
///
/// // Target
/// ItemDrag.SetTarget(control, (item, point, isCopy) => item is QuestionViewModel ? new DropPlace(rect, () => ...) : null);
/// </code>
/// </example>
public static class ItemDrag
{
    /// <summary>
    /// Pointer shift which starts dragging.
    /// </summary>
    private const double Threshold = 4;

    /// <summary>
    /// Distance to the viewport edge where automatic scrolling starts.
    /// </summary>
    private const double ScrollZone = 40;

    /// <summary>
    /// Returns a drop place for the dragged item, or null if it cannot be dropped at the point.
    /// </summary>
    /// <param name="item">Dragged item.</param>
    /// <param name="point">Pointer position in the coordinates of the target control.</param>
    /// <param name="isCopy">The item must be copied: Option (Alt) is pressed.</param>
    public delegate DropPlace? TargetHandler(object item, Point point, bool isCopy);

    private static readonly AttachedProperty<TargetHandler?> TargetProperty =
        AvaloniaProperty.RegisterAttached<Control, TargetHandler?>("Target", typeof(ItemDrag));

    private static Session? _session;

    /// <summary>
    /// Makes the control a drop target. The control must have a background, otherwise it does not receive pointer events in empty areas.
    /// </summary>
    public static void SetTarget(Control control, TargetHandler? handler) => control.SetValue(TargetProperty, handler);

    /// <summary>
    /// Is any item being dragged.
    /// </summary>
    public static bool IsActive => _session?.IsStarted == true;

    /// <summary>
    /// Prepares dragging. It starts when the pointer is moved far enough with the left button pressed.
    /// </summary>
    /// <param name="source">Control which represents the item.</param>
    /// <param name="item">Item to drag.</param>
    /// <param name="title">Text shown near the pointer.</param>
    /// <param name="e">Pointer event.</param>
    public static void Prepare(Control source, object item, string title, PointerPressedEventArgs e)
    {
        if (_session != null
            || TopLevel.GetTopLevel(source) is not { } topLevel
            || !e.GetCurrentPoint(source).Properties.IsLeftButtonPressed
            || IsInteractive(e.Source as Visual, source))
        {
            return;
        }

        _session = new Session(topLevel, item, title, e);
    }

    /// <summary>
    /// Controls that use the pointer themselves must not start dragging of their container.
    /// </summary>
    private static bool IsInteractive(Visual? visual, Visual limit)
    {
        for (; visual != null && visual != limit; visual = visual.GetVisualParent())
        {
            if (visual is TextBox or Button or ComboBox or Slider or ScrollBar or Thumb or NativeControlHost)
            {
                return true;
            }
        }

        return false;
    }

    private sealed class Session
    {
        private readonly TopLevel _topLevel;
        private readonly object _item;
        private readonly IPointer _pointer;
        private readonly Point _start;
        private readonly Canvas _layer = new() { IsHitTestVisible = false };
        private readonly Border _title;
        private readonly Rectangle _mark = new() { IsVisible = false };
        private readonly DispatcherTimer _scrollTimer;

        private DropPlace? _place;
        private Point _position;
        private bool _isCopy;

        public bool IsStarted { get; private set; }

        public Session(TopLevel topLevel, object item, string title, PointerPressedEventArgs e)
        {
            _topLevel = topLevel;
            _item = item;
            _pointer = e.Pointer;
            _start = _position = e.GetPosition(topLevel);

            _title = new Border
            {
                Background = Brushes.Black,
                Opacity = 0.75,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 3),
                MaxWidth = 280,
                Child = new TextBlock { Text = title, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 }
            };

            _layer.Children.Add(_mark);
            _layer.Children.Add(_title);
            _scrollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            _scrollTimer.Tick += (_, _) => Scroll();

            topLevel.AddHandler(InputElement.PointerMovedEvent, OnMoved, RoutingStrategies.Tunnel, true);
            topLevel.AddHandler(InputElement.PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel, true);
            topLevel.AddHandler(InputElement.PointerCaptureLostEvent, OnCaptureLost, RoutingStrategies.Bubble | RoutingStrategies.Direct, true);
            topLevel.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel, true);
        }

        private void OnMoved(object? sender, PointerEventArgs e)
        {
            if (e.Pointer != _pointer)
            {
                return;
            }

            _position = e.GetPosition(_topLevel);
            _isCopy = (e.KeyModifiers & KeyModifiers.Alt) != 0;

            if (!IsStarted)
            {
                var shift = _position - _start;

                if (Math.Abs(shift.X) < Threshold && Math.Abs(shift.Y) < Threshold)
                {
                    return;
                }

                Start();
            }

            Update();
            e.Handled = true;
        }

        private void Start()
        {
            IsStarted = true;
            _pointer.Capture(_topLevel);

            // Colours of the main theme are used, so the mark is visible in dark themes too
            _mark.Fill = _topLevel.TryFindResource("DropIndicatorBrush", _topLevel.ActualThemeVariant, out var brush) && brush is IBrush fill ? fill : Brushes.Blue;

            // Hints of the controls under the pointer would cover the title and the places for the item
            ToolTip.SetServiceEnabled(_topLevel, false);

            OverlayLayer.GetOverlayLayer(_topLevel)?.Children.Add(_layer);
            _scrollTimer.Start();

            if (_item is IItemViewModel node)
            {
                node.IsDragged = true;
            }
        }

        private void Update()
        {
            // The title goes to the other side of the pointer when it does not fit into the window
            _title.Measure(Size.Infinity);
            var size = _title.DesiredSize;
            Canvas.SetLeft(_title, _position.X + 12 + size.Width <= _topLevel.ClientSize.Width ? _position.X + 12 : _position.X - 6 - size.Width);
            Canvas.SetTop(_title, _position.Y + 14 + size.Height <= _topLevel.ClientSize.Height ? _position.Y + 14 : _position.Y - 6 - size.Height);

            _place = null;
            _mark.IsVisible = false;

            var target = (_topLevel.InputHitTest(_position) as Visual)?.FindAncestor<Control>(control => control.GetValue(TargetProperty) != null);

            // A nested target can refuse the item, then outer targets are asked
            while (target != null)
            {
                if (_topLevel.TranslatePoint(_position, target) is { } point && target.GetValue(TargetProperty)!(_item, point, _isCopy) is { } place)
                {
                    _place = place;
                    ShowMark(target, place);
                    break;
                }

                target = target.GetVisualParent()?.FindAncestor<Control>(control => control.GetValue(TargetProperty) != null);
            }

            _topLevel.Cursor = new Cursor(_place == null ? StandardCursorType.No : _isCopy ? StandardCursorType.DragCopy : StandardCursorType.DragMove);
        }

        private void ShowMark(Visual target, DropPlace place)
        {
            if (target.TranslatePoint(place.Mark.TopLeft, _topLevel) is not { } topLeft)
            {
                return;
            }

            _mark.Width = Math.Max(2, place.Mark.Width);
            _mark.Height = Math.Max(2, place.Mark.Height);
            _mark.Opacity = place.IsArea ? 0.25 : 1;
            _mark.IsVisible = place.Mark is not { Width: 0, Height: 0 };
            Canvas.SetLeft(_mark, topLeft.X);
            Canvas.SetTop(_mark, topLeft.Y);
        }

        private void Scroll()
        {
            var visual = _topLevel.InputHitTest(_position) as Visual;

            // A list which is scrolled horizontally can be inside another one which is scrolled vertically
            var isScrolled = Scroll(visual.FindAncestor<ScrollViewer>(viewer => viewer.Extent.Height > viewer.Viewport.Height), true);
            isScrolled |= Scroll(visual.FindAncestor<ScrollViewer>(viewer => viewer.Extent.Width > viewer.Viewport.Width), false);

            if (isScrolled)
            {
                Update();
            }
        }

        private bool Scroll(ScrollViewer? scroll, bool isVertical)
        {
            if (scroll == null || _topLevel.TranslatePoint(_position, scroll) is not { } point)
            {
                return false;
            }

            var (position, size) = isVertical ? (point.Y, scroll.Bounds.Height) : (point.X, scroll.Bounds.Width);
            var shift = (position < ScrollZone ? position - ScrollZone : Math.Max(0, position - size + ScrollZone)) / 2;
            var maximum = scroll.Extent - scroll.Viewport;

            var offset = isVertical
                ? scroll.Offset.WithY(Math.Clamp(scroll.Offset.Y + shift, 0, Math.Max(0, maximum.Height)))
                : scroll.Offset.WithX(Math.Clamp(scroll.Offset.X + shift, 0, Math.Max(0, maximum.Width)));

            if (offset == scroll.Offset)
            {
                return false;
            }

            scroll.Offset = offset;
            return true;
        }

        private void OnReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (e.Pointer != _pointer)
            {
                return;
            }

            var place = IsStarted ? _place : null;
            e.Handled = IsStarted;
            Finish();

            if (place != null)
            {
                // Posted: the drop can show dialogs and rebuild the view under the pointer
                Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        EditCommands.Flush();
                        place.Drop();
                    }
                    catch (Exception exc)
                    {
                        MainViewModel.ShowError(exc);
                    }
                });
            }
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (IsStarted && e.Key == Key.Escape)
            {
                e.Handled = true;
                Finish();
            }
        }

        private void OnCaptureLost(object? sender, PointerCaptureLostEventArgs e)
        {
            if (IsStarted && e.Pointer == _pointer && _pointer.Captured != _topLevel)
            {
                Finish();
            }
        }

        private void Finish()
        {
            if (_session != this)
            {
                return;
            }

            _session = null;
            _scrollTimer.Stop();

            _topLevel.RemoveHandler(InputElement.PointerMovedEvent, OnMoved);
            _topLevel.RemoveHandler(InputElement.PointerReleasedEvent, OnReleased);
            _topLevel.RemoveHandler(InputElement.PointerCaptureLostEvent, OnCaptureLost);
            _topLevel.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);

            if (!IsStarted)
            {
                return;
            }

            (_layer.Parent as Panel)?.Children.Remove(_layer);
            _topLevel.ClearValue(ToolTip.ServiceEnabledProperty);
            _topLevel.Cursor = null;
            _pointer.Capture(null);

            if (_item is IItemViewModel node)
            {
                node.IsDragged = false;
            }
        }
    }
}
