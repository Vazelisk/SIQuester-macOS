using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Panel near the selected tile. Contains the main commands of the node, all other editors are shown on demand.
/// </summary>
/// <remarks>
/// It is a part of the view and not a separate popup window: the typed text is written and the active list is tracked as in other editors.
/// </remarks>
public sealed partial class FloatingPanel : UserControl
{
    private const double ExpandedWidth = 430;
    private const double ExpandedHeight = 480;
    private const double MinimumExpandedHeight = 200;

    /// <summary>
    /// Shift from the left edge of the tile.
    /// </summary>
    private const double TileShift = 20;

    private const double TileGap = 4;

    /// <summary>
    /// Space for the button which adds an item. It follows the name of a package or of a round.
    /// </summary>
    private const double TitleGap = 46;

    /// <summary>
    /// Last choice of the user for all packages. Kept until the application is closed.
    /// </summary>
    private static bool _isExpandedByDefault;

    /// <summary>
    /// Are all editors shown. Every package has its own panel.
    /// </summary>
    private bool _isExpanded = _isExpandedByDefault;

    public FloatingPanel()
    {
        InitializeComponent();
        expandButton.Click += (_, _) => SetExpanded(!_isExpanded);

        // Editors can become higher, for example when a picture is added. Posted: the panel must not be placed during the layout pass
        SizeChanged += (_, _) => Dispatcher.UIThread.Post(() => Resized?.Invoke());
        ShowState();
    }

    /// <summary>
    /// Raised when the panel must be placed again because its size has been changed.
    /// </summary>
    internal event Action? Resized;

    /// <summary>
    /// All editors of the node.
    /// </summary>
    internal NodeEditPanel Editors => editors;

    /// <summary>
    /// Are all editors shown.
    /// </summary>
    internal bool IsExpanded => _isExpanded;

    /// <summary>
    /// Hides editors in panels which will be created later. Used by tests.
    /// </summary>
    internal static void Reset() => _isExpandedByDefault = false;

    /// <summary>
    /// Shows or hides editors.
    /// </summary>
    internal void SetExpanded(bool isExpanded)
    {
        if (!isExpanded)
        {
            editors.Commit();
        }

        _isExpanded = _isExpandedByDefault = isExpanded;
        ShowState();
        Resized?.Invoke();
    }

    private void ShowState()
    {
        frame.Classes.Set("expanded", _isExpanded);
        editors.IsVisible = _isExpanded;
        editors.SetNode(_isExpanded ? commands.Content as IItemViewModel : null);
        expandIcon.RenderTransform = _isExpanded ? new RotateTransform(180) : null;

        ToolTip.SetTip(expandButton, _isExpanded
            ? Loc.T("Скрыть остальные поля", "Hide other fields")
            : Loc.T("Показать все поля", "Show all fields"));
    }

    /// <summary>
    /// Shows commands of the node.
    /// </summary>
    internal void SetNode(IItemViewModel? node)
    {
        editors.SetNode(_isExpanded ? node : null);
        commands.Content = node;
    }

    /// <summary>
    /// Places the panel near the tile: above it as in the original editor, or in another place where it is completely visible.
    /// </summary>
    /// <param name="tile">Tile area.</param>
    /// <param name="space">Size of the visible area.</param>
    /// <param name="isTitle">The tile is a title which occupies the whole row, so there is an empty space after it.</param>
    internal void Place(Rect tile, Size space, bool isTitle)
    {
        var (above, below) = (tile.Top - TileGap, space.Height - tile.Bottom - TileGap);

        Width = _isExpanded ? Math.Min(ExpandedWidth, space.Width) : double.NaN;
        MaxHeight = Math.Clamp(Math.Max(above, below), Math.Min(MinimumExpandedHeight, space.Height), ExpandedHeight);

        Measure(space);
        var size = DesiredSize;

        if (isTitle && !_isExpanded && tile.Right + TitleGap + size.Width <= space.Width)
        {
            // Below the title the panel would cover the button of the first round: the package is selected when it is opened
            Canvas.SetLeft(this, tile.Right + TitleGap);
            Canvas.SetTop(this, Math.Clamp(tile.Center.Y - size.Height / 2, 0, Math.Max(0, space.Height - size.Height)));
            return;
        }

        var left = Math.Clamp(tile.Left + TileShift, 0, Math.Max(0, space.Width - size.Width));
        var isAbove = above >= size.Height || (above > below && below < size.Height);
        var top = isAbove ? tile.Top - TileGap - size.Height : tile.Bottom + TileGap;

        Canvas.SetLeft(this, left);
        Canvas.SetTop(this, Math.Clamp(top, 0, Math.Max(0, space.Height - size.Height)));
    }
}
