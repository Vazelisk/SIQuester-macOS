using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Arrow which expands and collapses a row. A light replacement of a toggle button: there are dozens of them on the screen.
/// </summary>
internal sealed class TreeExpander : Control, ICustomHitTest
{
    /// <summary>
    /// Width and height of the clickable area.
    /// </summary>
    public const double Size = 20;

    private static readonly Geometry CollapsedArrow = Geometry.Parse("M 8,6 L 12,10 L 8,14");
    private static readonly Geometry ExpandedArrow = Geometry.Parse("M 6,8 L 10,12 L 14,8");

    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<TreeExpander>();

    public static readonly StyledProperty<bool> IsExpandedProperty = AvaloniaProperty.Register<TreeExpander, bool>(nameof(IsExpanded));

    static TreeExpander()
    {
        AffectsRender<TreeExpander>(ForegroundProperty, IsExpandedProperty);
        FocusableProperty.OverrideDefaultValue<TreeExpander>(false);
    }

    public TreeExpander() =>
        ToolTip.SetTip(this, Loc.T("Развернуть или свернуть. С клавишей Option — вместе со всем содержимым", "Expand or collapse. Hold Option to include everything inside"));

    /// <summary>
    /// Raised when the arrow is pressed. The argument is true when Option (Alt) is pressed: nested nodes must be processed too.
    /// </summary>
    public event Action<bool>? Toggled;

    /// <summary>
    /// Arrow color.
    /// </summary>
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public bool IsExpanded
    {
        get => GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            e.Handled = true;
            Toggled?.Invoke((e.KeyModifiers & KeyModifiers.Alt) != 0);
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    public override void Render(DrawingContext context) =>
        context.DrawGeometry(null, new Pen(Foreground, 1.6, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), IsExpanded ? ExpandedArrow : CollapsedArrow);
}
