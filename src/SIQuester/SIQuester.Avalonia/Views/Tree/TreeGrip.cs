using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Handle for dragging a question.
/// </summary>
internal sealed class TreeGrip : Control, ICustomHitTest
{
    private const double DotRadius = 1.2;
    private const double DotDistance = 4.5;

    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<TreeGrip>();

    static TreeGrip() => AffectsRender<TreeGrip>(ForegroundProperty);

    public TreeGrip()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(this, Loc.T("Перетащите, чтобы переместить вопрос. С клавишей Option он будет скопирован", "Drag to move the question. Hold Option to copy it"));
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    protected override Size MeasureOverride(Size availableSize) => new(TreeExpander.Size, TreeExpander.Size);

    public override void Render(DrawingContext context)
    {
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);

        for (var row = -1; row <= 1; row++)
        {
            foreach (var x in new[] { -DotDistance / 2, DotDistance / 2 })
            {
                context.DrawEllipse(Foreground, null, center + new Point(x, row * DotDistance), DotRadius, DotRadius);
            }
        }
    }
}
