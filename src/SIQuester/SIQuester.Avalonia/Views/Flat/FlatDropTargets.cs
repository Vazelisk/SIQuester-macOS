using Avalonia;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Editing;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Describes what is under the pointer.
/// </summary>
/// <param name="Row">Row.</param>
/// <param name="Cell">Cell or null for an empty space.</param>
/// <param name="Block">Theme or round which owns the place.</param>
/// <param name="Point">Pointer position in the coordinates of the row.</param>
/// <param name="IsBelow">The pointer is below the last row.</param>
internal sealed record FlatHit(FlatRowView Row, FlatCellView? Cell, FlatBlock Block, Point Point, bool IsBelow = false);

/// <summary>
/// Finds places for dropped items: questions, themes, rounds, media of the side panel, content of other questions and files from Finder.
/// </summary>
/// <param name="document">Document which receives items.</param>
/// <param name="getArea">Gets the area of a control in the coordinates of the tiles.</param>
/// <param name="rows">Visible rows.</param>
/// <param name="moved">Called after an item has been moved: the original item and its new instance.</param>
internal sealed class FlatDropTargets(
    QDocument document,
    Func<Visual, Rect> getArea,
    Func<IEnumerable<FlatRowView>> rows,
    Action<IItemViewModel, IItemViewModel> moved)
{
    /// <summary>
    /// Thickness of an insertion line.
    /// </summary>
    private const double Line = 3;

    /// <summary>
    /// Allowed place where nothing will be changed: the item is over itself.
    /// </summary>
    private static DropPlace SamePlace => new(default, static () => { });

    /// <summary>
    /// Finds a place for an item dragged inside the application.
    /// </summary>
    public (DropPlace Place, string? Hint)? GetPlace(object item, FlatHit hit, bool isCopy)
    {
        if (hit.IsBelow && item is not (ThemeViewModel or RoundViewModel))
        {
            return null;
        }

        switch (item)
        {
            case QuestionViewModel question:
                return Wrap(GetQuestionPlace(question, hit, isCopy));

            case ThemeViewModel theme:
                return Wrap(GetThemePlace(theme, hit, isCopy));

            case RoundViewModel round:
                return Wrap(GetRoundPlace(round, hit, isCopy));

            case MediaItemViewModel media:
                return GetMediaPlace(hit, 1, target => ContentCommands.Add(media, target));

            case ContentItemViewModel content:
                return GetContentPlace(ContentItemsView.GetDraggedItems(content), hit, isCopy);

            default:
                return null;
        }

        static (DropPlace, string?)? Wrap(DropPlace? place) => place == null ? null : (place, null);
    }

    /// <summary>
    /// Finds a place for files dragged from Finder.
    /// </summary>
    public (DropPlace Place, string? Hint)? GetPlace(IReadOnlyList<string> files, FlatHit hit) =>
        hit.IsBelow ? null : GetMediaPlace(hit, files.Count, target => ContentCommands.Import(files, target));

    /// <summary>
    /// Finds a place for an item dragged over a round name above the tiles.
    /// </summary>
    /// <param name="item">Dragged item.</param>
    /// <param name="round">Round under the pointer.</param>
    /// <param name="tab">Area of its name.</param>
    /// <param name="point">Pointer position in the same coordinates.</param>
    /// <param name="isCopy">Copy the item.</param>
    public DropPlace? GetTabPlace(object item, RoundViewModel round, Rect tab, Point point, bool isCopy)
    {
        switch (item)
        {
            case ThemeViewModel theme:
                return GetMovePlace(theme, round, round.Themes.Count, isCopy, tab, true);

            case RoundViewModel dragged:
                var isAfter = point.X > tab.Center.X;
                var index = document.Package.Rounds.IndexOf(round) + (isAfter ? 1 : 0);
                return GetMovePlace(dragged, document.Package, index, isCopy, GetSideLine(tab, isAfter));

            default:
                return null; // The round is only shown, the item must be dropped on one of its themes
        }
    }

    private DropPlace GetMovePlace(IItemViewModel item, IItemViewModel owner, int index, bool isCopy, Rect mark, bool isArea = false) =>
        PackageItemMover.IsChange(item, owner, index, isCopy)
            ? new DropPlace(mark, () => Move(item, owner, index, isCopy), isArea)
            : SamePlace;

    private void Move(IItemViewModel item, IItemViewModel owner, int index, bool isCopy)
    {
        if (PackageItemMover.Move(item, owner, index, isCopy) is { } inserted && !isCopy)
        {
            moved(item, inserted);
        }
    }

    #region Questions

    private DropPlace? GetQuestionPlace(QuestionViewModel question, FlatHit hit, bool isCopy)
    {
        var theme = (hit.Cell?.Node as ThemeViewModel) ?? hit.Block.Owner as ThemeViewModel;

        if (theme == null)
        {
            return null;
        }

        // A drop on a name adds the question to the end of the theme
        if (hit.Cell is { Cell.Kind: FlatCellKind.ThemeTitle or FlatCellKind.ThemeTile } title)
        {
            return GetMovePlace(question, theme, theme.Questions.Count, isCopy, getArea(title), true);
        }

        var tiles = hit.Row.Cells.Where(cell => cell.Cell.Block == hit.Block && cell.Node is QuestionViewModel).ToArray();

        if (tiles.MinBy(cell => Math.Abs(cell.Cell.Center - hit.Point.X)) is { } nearest)
        {
            var isAfter = hit.Point.X > nearest.Cell.Center;
            var index = theme.Questions.IndexOf((QuestionViewModel)nearest.Node) + (isAfter ? 1 : 0);
            return GetMovePlace(question, theme, index, isCopy, GetSideLine(getArea(nearest), isAfter));
        }

        // There are no questions in this row: the place belongs to an empty theme or is below a short one
        var place = hit.Row.Cells.FirstOrDefault(cell => cell.Cell.Block == hit.Block);

        var area = place != null
            ? getArea(place)
            : new Rect(getArea(hit.Row).X + hit.Block.Left, getArea(hit.Row).Y, hit.Block.Width, hit.Row.Bounds.Height);

        return GetMovePlace(question, theme, theme.Questions.Count, isCopy, place is { Cell.Kind: FlatCellKind.Add } ? GetSideLine(area, false) : area, place is not { Cell.Kind: FlatCellKind.Add });
    }

    private static Rect GetSideLine(Rect area, bool isAfter) => new(isAfter ? area.Right : area.Left - Line, area.Top, Line, area.Height);

    private static Rect GetEdgeLine(Rect area, bool isAfter) => new(area.Left, isAfter ? area.Bottom : area.Top - Line, area.Width, Line);

    #endregion

    #region Themes and rounds

    private DropPlace? GetThemePlace(ThemeViewModel theme, FlatHit hit, bool isCopy)
    {
        if (hit.Block.Owner is ThemeViewModel { OwnerRound: { } round } target)
        {
            var index = round.Themes.IndexOf(target);
            var isRow = hit.Row.Row.Data.Kind is FlatRowKind.ThemeRow or FlatRowKind.CardRow;

            if (isRow)
            {
                var isBelow = hit.Point.Y > hit.Row.Bounds.Height / 2;
                return GetMovePlace(theme, round, isBelow ? index + 1 : index, isCopy, GetEdgeLine(GetBlockArea(hit), isBelow));
            }

            var isAfter = hit.Point.X > hit.Block.Left + hit.Block.Width / 2;
            return GetMovePlace(theme, round, isAfter ? index + 1 : index, isCopy, GetSideLine(GetBlockArea(hit), isAfter));
        }

        if (hit.Block.Owner is not RoundViewModel owner)
        {
            return null;
        }

        if (hit.Row.Row.Data.Kind == FlatRowKind.RoundPanelThemes)
        {
            return GetThemeTilePlace(theme, owner, hit, isCopy);
        }

        // A drop on a round name places the theme to the beginning, a drop on the button adds it to the end
        var isEnd = hit.Cell is { Cell.Kind: FlatCellKind.Add };
        var area = getArea(isEnd ? hit.Cell! : hit.Row.Cells.First(cell => cell.Cell is { Kind: FlatCellKind.RoundTitle } && cell.Cell.Block == hit.Block));
        return GetMovePlace(theme, owner, isEnd ? owner.Themes.Count : 0, isCopy, area, true);
    }

    /// <summary>
    /// Finds a place between theme names inside a round card.
    /// </summary>
    private DropPlace GetThemeTilePlace(ThemeViewModel theme, RoundViewModel round, FlatHit hit, bool isCopy)
    {
        var tiles = hit.Row.Cells.Where(cell => cell.Cell.Kind == FlatCellKind.ThemeTile && cell.Cell.Block == hit.Block).ToArray();

        if (tiles.MinBy(cell => Math.Abs(cell.Cell.Center - hit.Point.X)) is not { } nearest)
        {
            var place = hit.Row.Cells.First(cell => cell.Cell.Block == hit.Block);
            return GetMovePlace(theme, round, round.Themes.Count, isCopy, getArea(place), true);
        }

        var isColumn = hit.Row.Row.Data.Blocks.Count > 1 || nearest.Cell.Width >= hit.Block.Width - 20;
        var isAfter = isColumn ? hit.Point.Y > hit.Row.Bounds.Height / 2 : hit.Point.X > nearest.Cell.Center;
        var area = getArea(nearest);
        var index = round.Themes.IndexOf((ThemeViewModel)nearest.Node) + (isAfter ? 1 : 0);

        return GetMovePlace(theme, round, index, isCopy, isColumn ? GetEdgeLine(area, isAfter) : GetSideLine(area, isAfter));
    }

    private DropPlace? GetRoundPlace(RoundViewModel round, FlatHit hit, bool isCopy)
    {
        var target = hit.Block.Owner as RoundViewModel ?? (hit.Block.Owner as ThemeViewModel)?.OwnerRound;

        if (target == null)
        {
            return document.Package.Rounds.FirstOrDefault() is { } first && first != round
                ? GetMovePlace(round, document.Package, 0, isCopy, GetEdgeLine(getArea(hit.Row), true))
                : SamePlace;
        }

        var index = document.Package.Rounds.IndexOf(target);
        var area = GetRoundArea(target);

        if (hit.Row.Row.Data.Kind is FlatRowKind.RoundPanelTitle or FlatRowKind.RoundPanelThemes && hit.Row.Row.Data.Blocks.Count > 1)
        {
            // Round cards are placed side by side
            var isRight = hit.Point.X > hit.Block.Left + hit.Block.Width / 2;
            return GetMovePlace(round, document.Package, isRight ? index + 1 : index, isCopy, GetSideLine(area, isRight));
        }

        var isTitle = hit.Row.Row.Data.Kind is FlatRowKind.RoundTitle or FlatRowKind.RoundPanelTitle;
        var isAfter = !isTitle || (target.Themes.Count == 0 && hit.Point.Y > hit.Row.Bounds.Height / 2);
        return GetMovePlace(round, document.Package, isAfter ? index + 1 : index, isCopy, GetEdgeLine(area, isAfter));
    }

    /// <summary>
    /// Gets the visible area of all rows which show the block.
    /// </summary>
    private Rect GetBlockArea(FlatHit hit) => Unite(rows()
        .Where(row => row.Row.Data.Blocks.Contains(hit.Block))
        .SelectMany(row => row.Cells.Where(cell => cell.Cell.Block == hit.Block)));

    private Rect GetRoundArea(RoundViewModel round) => Unite(rows().SelectMany(row => row.Cells).Where(cell =>
        cell.Cell.Block.Owner == round || (cell.Cell.Block.Owner as ThemeViewModel)?.OwnerRound == round));

    private Rect Unite(IEnumerable<FlatCellView> cells)
    {
        Rect? result = null;

        foreach (var area in cells.Select(getArea))
        {
            result = result?.Union(area) ?? area;
        }

        return result ?? default;
    }

    #endregion

    #region Media

    /// <summary>
    /// Finds a place for media. Files dropped on a question are added to it, every file dropped on a theme becomes a separate question.
    /// </summary>
    private (DropPlace, string?)? GetMediaPlace(FlatHit hit, int count, Action<IItemViewModel> add)
    {
        if (hit.Cell?.Node is QuestionViewModel question)
        {
            return ContentCommands.CanContainMedia(question)
                ? (new DropPlace(getArea(hit.Cell), () => add(question), true), $"{Loc.T("Добавить в вопрос", "Add to question")} {DocumentNodes.GetTitle(question)}")
                : null;
        }

        var theme = hit.Cell?.Node as ThemeViewModel ?? hit.Block.Owner as ThemeViewModel;

        if (theme == null)
        {
            return null;
        }

        var hint = Loc.IsRussian
            ? $"{Loc.Plural(count, "Новый вопрос", "Новые вопросы", "Новые вопросы")} в теме «{theme.Model.Name}»: {count}"
            : $"New questions in “{theme.Model.Name}”: {count}";

        var area = hit.Cell is { Cell.Kind: FlatCellKind.ThemeTile } tile ? getArea(tile) : GetBlockArea(hit);
        return (new DropPlace(area, () => add(theme), true), hint);
    }

    /// <summary>
    /// Finds a place for pictures and other content of a question. The question shown in the panel stays selected: its content can be distributed further.
    /// </summary>
    private (DropPlace, string?)? GetContentPlace(IReadOnlyList<ContentItemViewModel> items, FlatHit hit, bool isCopy)
    {
        if (hit.Cell?.Node is not QuestionViewModel question || !ContentCommands.CanContainMedia(question))
        {
            return null;
        }

        if (items[0].Owner?.Owner == question && !isCopy)
        {
            return (SamePlace, null);
        }

        return (
            new DropPlace(getArea(hit.Cell), () => Transfer(items, question, isCopy), true),
            $"{(isCopy ? Loc.T("Скопировать в вопрос", "Copy to question") : Loc.T("Перенести в вопрос", "Move to question"))} {DocumentNodes.GetTitle(question)}");
    }

    private void Transfer(IReadOnlyList<ContentItemViewModel> items, QuestionViewModel question, bool isCopy)
    {
        var active = document.ActiveNode;
        ContentCommands.Transfer(items, question, isCopy);

        if (active != null)
        {
            NodeCommands.Show(document, active);
        }
    }

    #endregion
}
