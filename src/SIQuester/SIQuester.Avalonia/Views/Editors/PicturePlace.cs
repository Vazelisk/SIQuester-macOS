using Avalonia;
using Avalonia.Controls;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Place for a picture. Takes the available width up to its maximum size and keeps the proportions, so it can be shown before the picture is loaded.
/// </summary>
internal class PicturePlace : Panel
{
    /// <summary>
    /// Proportions of film frames and most photos of a landscape orientation.
    /// </summary>
    public const double DefaultAspect = 16.0 / 9;

    private double _aspect = DefaultAspect;

    /// <summary>
    /// Width divided by height.
    /// </summary>
    public double Aspect
    {
        get => _aspect;
        set
        {
            if (_aspect != value)
            {
                _aspect = value;
                InvalidateMeasure();
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // The maximum size is already taken into account by the layout system
        var width = Math.Min(availableSize.Width, availableSize.Height * _aspect);
        var size = new Size(Math.Round(width), Math.Round(width / _aspect));

        foreach (var child in Children)
        {
            child.Measure(size);
        }

        return size;
    }
}
