using Avalonia.Controls;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Adapts the width of the panel with options to the window until the user moves the splitter.
/// </summary>
internal static class WizardLayout
{
    private const double MinOptionsWidth = 316;
    private const double MaxOptionsWidth = 380;
    private const double OptionsPart = 0.42;

    /// <param name="grid">Grid whose first column contains options.</param>
    /// <param name="splitter">Splitter between options and the preview.</param>
    public static void Attach(Grid grid, GridSplitter splitter)
    {
        var isChangedByUser = false;
        splitter.DragCompleted += (_, _) => isChangedByUser = true;

        grid.SizeChanged += (_, e) =>
        {
            if (!isChangedByUser)
            {
                grid.ColumnDefinitions[0].Width = new GridLength(Math.Clamp(e.NewSize.Width * OptionsPart, MinOptionsWidth, MaxOptionsWidth));
            }
        };
    }
}
