using Avalonia;
using Avalonia.Controls;

namespace SIQuester.Mac.Views;

/// <summary>
/// Places breadcrumbs in one line. When there is not enough space, short crumbs keep their size and long ones share the rest equally.
/// </summary>
public sealed class DocumentBreadcrumbPanel : Panel
{
    private double[] _widths = [];

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(availableSize.WithWidth(double.PositiveInfinity));
        }

        _widths = Fit([.. Children.Select(child => child.DesiredSize.Width)], availableSize.Width);

        for (var i = 0; i < Children.Count; i++)
        {
            if (Children[i].DesiredSize.Width > _widths[i])
            {
                Children[i].Measure(availableSize.WithWidth(_widths[i]));
            }
        }

        return new Size(_widths.Sum(), Children.Select(child => child.DesiredSize.Height).DefaultIfEmpty().Max());
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var x = 0.0;

        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].Arrange(new Rect(x, 0, _widths[i], finalSize.Height));
            x += _widths[i];
        }

        return finalSize;
    }

    /// <summary>
    /// Reduces widths to fit the available one.
    /// </summary>
    internal static double[] Fit(IReadOnlyList<double> widths, double available)
    {
        var result = widths.ToArray();

        if (result.Sum() <= available)
        {
            return result;
        }

        var left = result.Length;

        foreach (var index in Enumerable.Range(0, result.Length).OrderBy(index => widths[index]))
        {
            result[index] = Math.Min(result[index], Math.Floor(available / left--));
            available -= result[index];
        }

        return result;
    }
}
