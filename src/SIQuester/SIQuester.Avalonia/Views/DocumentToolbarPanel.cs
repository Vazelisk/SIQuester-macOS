using Avalonia;
using Avalonia.Controls;

namespace SIQuester.Mac.Views;

/// <summary>
/// Places groups of toolbar buttons in one line. When there is not enough space, the least important groups are hidden.
/// The last child is the "More" button: it is shown only when something is hidden and has to provide access to <see cref="HiddenGroups" />.
/// </summary>
public sealed class DocumentToolbarPanel : Panel
{
    /// <summary>
    /// Groups with the lowest importance are hidden first.
    /// </summary>
    public static readonly AttachedProperty<int> ImportanceProperty =
        AvaloniaProperty.RegisterAttached<DocumentToolbarPanel, Control, int>("Importance");

    private readonly List<Control> _hiddenGroups = [];

    /// <summary>
    /// Groups that do not fit in their visual order.
    /// </summary>
    public IEnumerable<Control> HiddenGroups => Children.Where(_hiddenGroups.Contains);

    static DocumentToolbarPanel() => AffectsParentMeasure<DocumentToolbarPanel>(ImportanceProperty);

    public DocumentToolbarPanel() => ClipToBounds = true;

    public static int GetImportance(Control control) => control.GetValue(ImportanceProperty);

    public static void SetImportance(Control control, int value) => control.SetValue(ImportanceProperty, value);

    protected override Size MeasureOverride(Size availableSize)
    {
        _hiddenGroups.Clear();

        foreach (var child in Children)
        {
            child.Measure(availableSize.WithWidth(double.PositiveInfinity));
        }

        if (Children.Count == 0)
        {
            return default;
        }

        var moreButton = Children[^1];
        var groups = Children.Take(Children.Count - 1).Where(group => group.IsVisible).ToArray();
        var width = groups.Sum(group => group.DesiredSize.Width);

        if (width > availableSize.Width)
        {
            width += moreButton.DesiredSize.Width;

            foreach (var group in groups.OrderBy(GetImportance))
            {
                if (width <= availableSize.Width)
                {
                    break;
                }

                width -= group.DesiredSize.Width;
                _hiddenGroups.Add(group);
            }
        }

        return new Size(Math.Min(width, availableSize.Width), Children.Max(child => child.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var x = 0.0;

        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            var width = child.DesiredSize.Width;
            var isShown = i < Children.Count - 1 ? !_hiddenGroups.Contains(child) : _hiddenGroups.Count > 0;

            // Hidden groups are moved out of the clipped area: changing their visibility here would start a new layout pass
            child.Arrange(new Rect(isShown ? x : -width - 1, 0, width, finalSize.Height));

            if (isShown)
            {
                x += width;
            }
        }

        return finalSize;
    }
}
