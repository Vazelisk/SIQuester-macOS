using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Arranges package items in rows for every scale and layout of the tiles view. Sizes are taken from the original editor.
/// </summary>
/// <remarks>
/// Only the package structure is read here, controls are created later and only for visible rows.
/// Keyboard navigation and drop places use the same rows, so they always match the picture.
/// </remarks>
internal sealed class FlatLayoutBuilder
{
    /// <summary>
    /// Space around the content.
    /// </summary>
    private const double Margin = 10;

    /// <summary>
    /// Maximum number of tiles in a row of a theme card.
    /// </summary>
    private const int MaximumTilesInThemeCard = 5;

    /// <summary>
    /// Everything narrower is cut off.
    /// </summary>
    private const double MinimumWidth = 140;

    private const double Gap = 6;
    private const double AddButtonWidth = 30;
    private const double TileHeight = 25;

    private const double ThemeTitleWidth = 272;
    private const double MinimumTitleWidth = 100;

    /// <summary>
    /// Maximum part of the available width which is occupied by theme names of the table.
    /// </summary>
    private const double TitleShare = 0.4;

    private const double MaximumCardWidth = 240;
    private const double CardTitleWidth = 260;
    private const double ThemeTileWidth = 360;
    private const double RoundPanelPadding = 6;
    private const double RoundPanelGap = 12;

    private readonly PackageViewModel _package;
    private readonly double _width;
    private readonly bool _canAdd;
    private readonly double _tileWidth;
    private readonly List<FlatRowData> _rows = [];

    private FlatLayoutBuilder(PackageViewModel package, double width, bool canAdd)
    {
        _package = package;
        _width = Math.Max(width, MinimumWidth);
        _canAdd = canAdd;
        _tileWidth = GetTileWidth(package);
    }

    /// <summary>
    /// Creates the layout.
    /// </summary>
    /// <param name="package">Package to show.</param>
    /// <param name="scale">Scale: what the smallest tile is.</param>
    /// <param name="mode">Table (a theme is a table row) or list (themes are cards).</param>
    /// <param name="width">Available width. Used to wrap cards in the list layout.</param>
    /// <param name="canAdd">Show buttons which add new items.</param>
    public static FlatLayout Build(PackageViewModel package, FlatScale scale, FlatLayoutMode mode, double width, bool canAdd)
    {
        var builder = new FlatLayoutBuilder(package, width, canAdd);
        builder.AddPackageTitle();

        return (scale, mode) switch
        {
            (FlatScale.Round, FlatLayoutMode.Table) => builder.BuildRoundPanels(),
            (FlatScale.Round, _) => builder.BuildWideRoundPanels(),
            (FlatScale.Question, FlatLayoutMode.Table) => builder.BuildCardTable(),
            (FlatScale.Question, _) => builder.BuildCardList(),
            (_, FlatLayoutMode.Table) => builder.BuildTileTable(),
            _ => builder.BuildTileList(),
        };
    }

    /// <summary>
    /// Tiles have the same width in the whole package. Long prices make them wider.
    /// </summary>
    private static double GetTileWidth(PackageViewModel package)
    {
        var maximum = 0;

        foreach (var round in package.Rounds)
        {
            foreach (var theme in round.Themes)
            {
                foreach (var question in theme.Questions)
                {
                    maximum = Math.Max(maximum, question.Model.Price);
                }
            }
        }

        var width = 40.0;

        for (var limit = 10_000L; maximum >= limit && width < 80; limit *= 10)
        {
            width += 8;
        }

        return width;
    }

    private void AddRow(FlatRowKind kind, int line, IReadOnlyList<FlatBlock> blocks, IReadOnlyList<FlatCell> cells, double top, double bottom, double height) =>
        _rows.Add(new FlatRowData(kind, line, blocks, cells, top, bottom, height));

    private void AddTitle(FlatRowKind kind, FlatCellKind cellKind, IItemViewModel node, double top, double bottom, double height)
    {
        var block = FlatBlock.Whole(node, Margin, _width - 2 * Margin);
        var cells = new List<FlatCell> { new(cellKind, node, Margin, double.NaN, block) };

        if (_canAdd)
        {
            cells.Add(new FlatCell(FlatCellKind.Add, node, double.NaN, AddButtonWidth, block));
        }

        AddRow(kind, 0, [block], cells, top, bottom, height);
    }

    private void AddPackageTitle() => AddTitle(FlatRowKind.Package, FlatCellKind.PackageTitle, _package, Margin, 0, 32);

    private void AddRoundTitle(RoundViewModel round, double bottom) => AddTitle(FlatRowKind.RoundTitle, FlatCellKind.RoundTitle, round, Gap, bottom, 24);

    /// <summary>
    /// Creates neighbour blocks: the space between them is divided equally.
    /// </summary>
    private static FlatBlock[] CreateBlocks(IReadOnlyList<(IItemViewModel Owner, double Left, double Width)> items)
    {
        var blocks = new FlatBlock[items.Count];
        var start = double.NegativeInfinity;

        for (var i = 0; i < blocks.Length; i++)
        {
            var (owner, left, width) = items[i];
            var end = i + 1 < items.Count ? (left + width + items[i + 1].Left) / 2 : double.PositiveInfinity;
            blocks[i] = new FlatBlock(owner, left, width, start, end);
            start = end;
        }

        return blocks;
    }

    private FlatLayout Finish(double width, double frozenWidth = 0)
    {
        // Space below the last row
        if (_rows.Count > 0)
        {
            _rows[^1] = _rows[^1] with { Bottom = _rows[^1].Bottom + Margin };
        }

        return new FlatLayout(_rows, width, frozenWidth);
    }

    #region Themes as table rows

    /// <summary>
    /// Theme names are visible at any scroll position, so in a narrow window they must leave enough space for tiles.
    /// </summary>
    private double GetTitleWidth(double width) => Math.Min(width, Math.Max(MinimumTitleWidth, Math.Round(_width * TitleShare)));

    /// <summary>
    /// Theme scale, table: a title and tiles in one row.
    /// </summary>
    private FlatLayout BuildTileTable()
    {
        const double titleLeft = Margin + 1;

        var titleWidth = GetTitleWidth(ThemeTitleWidth);
        var tilesLeft = titleLeft + titleWidth + 2;
        var width = _width;

        foreach (var round in _package.Rounds)
        {
            AddRoundTitle(round, 5);

            foreach (var theme in round.Themes)
            {
                var block = FlatBlock.Whole(theme, titleLeft, _width - 2 * Margin);
                var cells = new List<FlatCell>(theme.Questions.Count + 2) { new(FlatCellKind.ThemeTitle, theme, titleLeft, titleWidth, block) };
                var left = tilesLeft;

                foreach (var question in theme.Questions)
                {
                    cells.Add(new FlatCell(FlatCellKind.QuestionTile, question, left, _tileWidth, block));
                    left += _tileWidth + 3;
                }

                if (_canAdd)
                {
                    cells.Add(new FlatCell(FlatCellKind.Add, theme, left, _tileWidth, block));
                    left += _tileWidth + 3;
                }

                width = Math.Max(width, left + Margin);
                AddRow(FlatRowKind.ThemeRow, 0, [block], cells, 1, 1, TileHeight);
            }
        }

        return Finish(width, tilesLeft - 1);
    }

    /// <summary>
    /// Question scale, table: a title and cards in one row.
    /// </summary>
    private FlatLayout BuildCardTable()
    {
        const double cardWidth = MaximumCardWidth;

        var titleWidth = GetTitleWidth(CardTitleWidth);
        var cardsLeft = Margin + titleWidth + 3;
        var width = _width;

        foreach (var round in _package.Rounds)
        {
            AddRoundTitle(round, 5);

            foreach (var theme in round.Themes)
            {
                var block = FlatBlock.Whole(theme, Margin, _width - 2 * Margin);
                var cells = new List<FlatCell>(theme.Questions.Count + 2) { new(FlatCellKind.ThemeTitle, theme, Margin, titleWidth, block) };
                var left = cardsLeft;

                foreach (var question in theme.Questions)
                {
                    cells.Add(new FlatCell(FlatCellKind.QuestionCard, question, left, cardWidth, block));
                    left += cardWidth + 3;
                }

                if (_canAdd)
                {
                    cells.Add(new FlatCell(FlatCellKind.Add, theme, left, AddButtonWidth, block));
                    left += AddButtonWidth + 3;
                }

                width = Math.Max(width, left + Margin);
                AddRow(FlatRowKind.CardRow, 0, [block], cells, 2, 2, 60);
            }
        }

        return Finish(width, cardsLeft - 1);
    }

    #endregion

    #region Themes as cards

    /// <summary>
    /// Theme scale, list: cards with a title and five tiles in a row, or with less tiles when the place is too narrow.
    /// </summary>
    private FlatLayout BuildTileList()
    {
        const double padding = 5;

        var tileStep = _tileWidth + Gap;
        var tilesInCard = Math.Clamp((int)((_width - 2 * (Margin + padding)) / tileStep), 1, MaximumTilesInThemeCard);
        var cardWidth = tilesInCard * tileStep + 2 * padding;
        var cardStep = cardWidth + Gap;
        var cardsInRow = Math.Max(1, (int)((_width - 2 * Margin + Gap) / cardStep));

        foreach (var round in _package.Rounds)
        {
            AddRoundTitle(round, 0);

            foreach (var themes in round.Themes.Chunk(cardsInRow))
            {
                var blocks = CreateBlocks([.. themes.Select((theme, i) => ((IItemViewModel)theme, Margin + i * cardStep, cardWidth))]);

                AddRow(
                    FlatRowKind.ThemeTitles,
                    0,
                    blocks,
                    [.. blocks.Select(block => new FlatCell(FlatCellKind.ThemeTitle, block.Owner, block.Left, block.Width, block))],
                    Gap,
                    0,
                    TileHeight);

                var lineCount = themes.Max(theme => (theme.Questions.Count + (_canAdd ? 1 : 0) + tilesInCard - 1) / tilesInCard);

                for (var line = 0; line < lineCount; line++)
                {
                    var cells = new List<FlatCell>();

                    for (var i = 0; i < themes.Length; i++)
                    {
                        AddTiles(cells, themes[i], blocks[i], line, tilesInCard, tileStep);
                    }

                    AddRow(FlatRowKind.ThemeTiles, line, blocks, cells, 3, line + 1 < lineCount ? 3 : 3 + Gap, TileHeight);
                }
            }
        }

        return Finish(_width);
    }

    private void AddTiles(List<FlatCell> cells, ThemeViewModel theme, FlatBlock block, int line, int tilesInCard, double tileStep)
    {
        var itemCount = theme.Questions.Count + (_canAdd ? 1 : 0);

        // An incomplete theme is centered
        var left = block.Left + (block.Width - Math.Min(itemCount, tilesInCard) * tileStep) / 2 + Gap / 2;

        for (var i = line * tilesInCard; i < Math.Min(itemCount, (line + 1) * tilesInCard); i++)
        {
            cells.Add(i < theme.Questions.Count
                ? new FlatCell(FlatCellKind.QuestionTile, theme.Questions[i], left, _tileWidth, block)
                : new FlatCell(FlatCellKind.Add, theme, left, _tileWidth, block));

            left += tileStep;
        }
    }

    /// <summary>
    /// Question scale, list: theme titles above wrapped cards. Small themes are placed side by side.
    /// </summary>
    private FlatLayout BuildCardList()
    {
        const double gap = 5;

        var cardWidth = Math.Min(MaximumCardWidth, _width - 2 * Margin);
        var cardStep = cardWidth + gap;
        var available = _width - 2 * Margin + gap;
        var cardsInRow = Math.Max(1, (int)(available / cardStep));

        foreach (var round in _package.Rounds)
        {
            AddRoundTitle(round, 0);

            var group = new List<(IItemViewModel Owner, double Left, double Width)>();
            var left = Margin;

            foreach (var theme in round.Themes)
            {
                // The button is placed after the last card when there is enough space for it
                var width = Math.Min(available, Math.Clamp(theme.Questions.Count, 1, cardsInRow) * cardStep + (_canAdd ? AddButtonWidth + gap : 0));

                if (group.Count > 0 && left + width > Margin + available)
                {
                    AddCards(group, cardsInRow, cardWidth, cardStep);
                    group.Clear();
                    left = Margin;
                }

                group.Add((theme, left, width - gap));
                left += width;
            }

            if (group.Count > 0)
            {
                AddCards(group, cardsInRow, cardWidth, cardStep);
            }
        }

        return Finish(_width);
    }

    private void AddCards(List<(IItemViewModel Owner, double Left, double Width)> themes, int cardsInRow, double cardWidth, double cardStep)
    {
        var blocks = CreateBlocks(themes);

        AddRow(
            FlatRowKind.CardTitles,
            0,
            blocks,
            [.. blocks.Select(block => new FlatCell(FlatCellKind.ThemeTitle, block.Owner, block.Left, block.Width, block))],
            Gap,
            0,
            24);

        var lines = new List<List<FlatCell>>();

        foreach (var block in blocks)
        {
            var theme = (ThemeViewModel)block.Owner;
            var line = 0;

            for (var i = 0; i < theme.Questions.Count; i++)
            {
                line = i / cardsInRow;
                GetLine(line).Add(new FlatCell(FlatCellKind.QuestionCard, theme.Questions[i], block.Left + i % cardsInRow * cardStep, cardWidth, block));
            }

            if (_canAdd)
            {
                var left = block.Left + (theme.Questions.Count - line * cardsInRow) * cardStep;

                if (left + AddButtonWidth > block.Left + block.Width + 1)
                {
                    line++;
                    left = block.Left;
                }

                GetLine(line).Add(new FlatCell(FlatCellKind.Add, theme, left, AddButtonWidth, block));
            }
        }

        for (var line = 0; line < lines.Count; line++)
        {
            AddRow(FlatRowKind.Cards, line, blocks, lines[line], 5, line + 1 < lines.Count ? 0 : 5, 50);
        }

        List<FlatCell> GetLine(int index)
        {
            while (lines.Count <= index)
            {
                lines.Add([]);
            }

            return lines[index];
        }
    }

    #endregion

    #region Rounds as cards

    /// <summary>
    /// Round scale, table: round cards are placed side by side, themes are one under another.
    /// </summary>
    private FlatLayout BuildRoundPanels()
    {
        var panelWidth = Math.Min(ThemeTileWidth + 2 * RoundPanelPadding, _width - 2 * Margin);
        var step = panelWidth + RoundPanelGap;
        var panelsInRow = Math.Max(1, (int)((_width - 2 * Margin + RoundPanelGap) / step));

        foreach (var rounds in _package.Rounds.Chunk(panelsInRow))
        {
            var blocks = CreateBlocks([.. rounds.Select((round, i) => ((IItemViewModel)round, Margin + i * step, panelWidth))]);
            AddPanelRows(rounds, blocks, 1, panelWidth - 2 * RoundPanelPadding);
        }

        return Finish(_width);
    }

    /// <summary>
    /// Round scale, list: every round occupies the whole width, themes are wrapped.
    /// </summary>
    private FlatLayout BuildWideRoundPanels()
    {
        var panelWidth = _width - 2 * Margin;
        var innerWidth = panelWidth - 2 * RoundPanelPadding;
        var tileWidth = Math.Min(ThemeTileWidth, innerWidth);
        var tilesInRow = Math.Max(1, (int)((innerWidth + Gap) / (tileWidth + Gap)));

        foreach (var round in _package.Rounds)
        {
            AddPanelRows([round], [FlatBlock.Whole(round, Margin, panelWidth)], tilesInRow, tileWidth);
        }

        return Finish(_width);
    }

    private void AddPanelRows(IReadOnlyList<RoundViewModel> rounds, IReadOnlyList<FlatBlock> blocks, int tilesInRow, double tileWidth)
    {
        // A round without themes still has one row: it is a drop target
        var lineCounts = rounds.Select(round => Math.Max(1, (round.Themes.Count + (_canAdd ? 1 : 0) + tilesInRow - 1) / tilesInRow)).ToArray();
        var lineCount = lineCounts.Max();
        var titles = new List<FlatCell>();

        foreach (var block in blocks)
        {
            titles.Add(new FlatCell(FlatCellKind.RoundPanel, block.Owner, block.Left, block.Width, block, FlatPanelPart.Top));
            titles.Add(new FlatCell(FlatCellKind.RoundTitle, block.Owner, block.Left + RoundPanelPadding, block.Width - 2 * RoundPanelPadding, block));
        }

        AddRow(FlatRowKind.RoundPanelTitle, 0, blocks, titles, Gap, 0, 30);

        for (var line = 0; line < lineCount; line++)
        {
            var cells = new List<FlatCell>();

            for (var i = 0; i < rounds.Count; i++)
            {
                if (line >= lineCounts[i])
                {
                    continue;
                }

                var (themes, block) = (rounds[i].Themes, blocks[i]);
                var part = line + 1 == lineCounts[i] ? FlatPanelPart.Bottom : FlatPanelPart.Middle;
                cells.Add(new FlatCell(FlatCellKind.RoundPanel, rounds[i], block.Left, block.Width, block, part));

                var left = block.Left + RoundPanelPadding;

                for (var j = line * tilesInRow; j < (line + 1) * tilesInRow; j++)
                {
                    if (j < themes.Count)
                    {
                        cells.Add(new FlatCell(FlatCellKind.ThemeTile, themes[j], left, tileWidth, block));
                    }
                    else if (j == themes.Count && _canAdd)
                    {
                        cells.Add(new FlatCell(FlatCellKind.Add, rounds[i], left, tilesInRow == 1 ? tileWidth : AddButtonWidth, block));
                    }

                    left += tileWidth + Gap;
                }
            }

            AddRow(FlatRowKind.RoundPanelThemes, line, blocks, cells, 0, line + 1 < lineCount ? 0 : Gap, 31);
        }
    }

    #endregion
}
