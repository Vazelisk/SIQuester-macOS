using Avalonia;
using Avalonia.Controls;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Shows several lines in the middle of a tile: an icon, a file name, a button.
/// </summary>
/// <remarks>
/// Tiles are small in a narrow window. Lines which do not fit are hidden, the least important ones first.
/// </remarks>
internal sealed class TileMessage : Panel
{
    private const double Spacing = 3;

    private readonly Control[] _importantFirst;
    private readonly HashSet<Control> _hidden = [];

    /// <summary>
    /// Creates a message.
    /// </summary>
    /// <param name="lines">Lines from top to bottom.</param>
    /// <param name="importantFirst">The same lines in the order of importance.</param>
    public TileMessage(IReadOnlyList<Control> lines, params Control[] importantFirst)
    {
        _importantFirst = importantFirst;
        Margin = new Thickness(3, 0);
        Children.AddRange(lines);

        foreach (var line in lines)
        {
            line.ClipToBounds = true;
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _hidden.Clear();
        var (width, height) = (0.0, 0.0);

        foreach (var line in _importantFirst)
        {
            // Texts are trimmed when there is not enough width, but a part of a button is useless
            line.Measure(line is Button ? Size.Infinity : availableSize.WithHeight(double.PositiveInfinity));
            var size = line.DesiredSize;
            var newHeight = height > 0 ? height + Spacing + size.Height : size.Height;

            if (size.Width > availableSize.Width || newHeight > availableSize.Height)
            {
                _hidden.Add(line);
                continue;
            }

            width = Math.Max(width, size.Width);
            height = newHeight;
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var top = (finalSize.Height - DesiredSize.Height) / 2;

        foreach (var line in Children)
        {
            if (_hidden.Contains(line))
            {
                line.Arrange(default);
                continue;
            }

            line.Arrange(new Rect(0, top, finalSize.Width, line.DesiredSize.Height));
            top += line.DesiredSize.Height + Spacing;
        }

        return finalSize;
    }
}
