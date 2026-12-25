using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel.Helpers;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Options of a package created from a table.
/// </summary>
internal sealed record TableImportOptions
{
    /// <summary>
    /// Used when the table has no columns with rounds, themes or prices.
    /// </summary>
    public StructureOptions Structure { get; init; } = new();

    /// <summary>
    /// Index of the row with headers. Rows above it are skipped. -1 means that the table has no headers.
    /// </summary>
    public int HeaderRow { get; init; }

    /// <summary>
    /// Duration of pictures which have no duration in the table. Zero means the time set in the game.
    /// </summary>
    public TimeSpan ImageDuration { get; init; }

    /// <summary>
    /// Will the package have quality control.
    /// </summary>
    public bool HasQualityControl { get; init; }

    /// <summary>
    /// Will the description of the package written in the table be used. It is not needed when questions are added to other ones.
    /// </summary>
    public bool UseDescription { get; init; } = true;

    /// <summary>
    /// Size of media files which the package already has.
    /// </summary>
    public long ExistingLength { get; init; }
}

/// <summary>
/// Creates a package draft from a table: one row is one question.
/// </summary>
/// <remarks>
/// <para>Names of rounds and themes can be written only in the first row of a group, as in merged cells.</para>
/// <para>Rows without a question describe a theme, a round or the whole package: author, source, comments.</para>
/// </remarks>
internal sealed partial class TableImporter
{
    /// <summary>
    /// Results of wrong formulas. Excel considers texts which begin with "-", "+" or "=" as formulas when it opens a CSV file.
    /// </summary>
    [GeneratedRegex(@"^#(?:ИМЯ\?|NAME\?|ССЫЛКА!|REF!|ЗНАЧ!|VALUE!|ДЕЛ/0!|DIV/0!|Н/Д|N/A|ЧИСЛО!|NUM!|ПУСТО!|NULL!|ERROR!)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FormulaErrorPattern { get; }

    /// <summary>
    /// Separates parts of keys. Names cannot contain it, so different rounds and themes always have different keys.
    /// </summary>
    private const char KeySeparator = '\n';

    private readonly IReadOnlyList<TableColumnKind> _kinds;
    private readonly TableImportOptions _options;
    private readonly TableMedia _media;
    private readonly TableQuestionReader _reader;
    private readonly DraftChecker _checker;
    private readonly StructureSource _source = new();
    private readonly List<DraftQuestion> _questions = [];

    private Package? _package;
    private string? _roundKey;
    private string? _themeKey;

    private TableImporter(IReadOnlyList<string[]> rows, IReadOnlyList<TableColumnKind> kinds, TableImportOptions options, IReadOnlyList<MediaLibrary> libraries)
    {
        _kinds = kinds;
        _options = options;
        _media = new TableMedia(libraries, !options.HasQualityControl);
        _checker = new DraftChecker(options.HasQualityControl) { ExistingLength = options.ExistingLength };

        string[] labels = options.HeaderRow >= 0 && options.HeaderRow < rows.Count
            ? [.. rows[options.HeaderRow].Index().Where(cell => cell.Index < kinds.Count && kinds[cell.Index] == TableColumnKind.Option).Select(cell => cell.Item.Trim().Split(' ')[^1])]
            : [];

        _reader = new TableQuestionReader(_media, new TableAnswerReader(_media, labels), options.ImageDuration);
    }

    /// <summary>
    /// Creates a draft.
    /// </summary>
    /// <param name="rows">Table rows including the header.</param>
    /// <param name="kinds">Meaning of columns.</param>
    /// <param name="options">Import options.</param>
    /// <param name="libraries">Places to look for media files.</param>
    public static PackageDraft Import(
        IReadOnlyList<string[]> rows,
        IReadOnlyList<TableColumnKind> kinds,
        TableImportOptions options,
        params IReadOnlyList<MediaLibrary> libraries)
    {
        var importer = new TableImporter(rows, kinds, options, libraries);

        for (var i = options.HeaderRow + 1; i < rows.Count; i++)
        {
            if (!rows[i].All(string.IsNullOrWhiteSpace))
            {
                importer.ReadRow(new TableRow(rows[i], kinds, i + 1));
            }
        }

        return importer.CreateDraft();
    }

    private PackageDraft CreateDraft()
    {
        var rounds = StructureBuilder.Build(_questions, _options.Structure, _source);

        if (_media.Missing.Count > 0)
        {
            var names = WizardText.Join(_media.Missing.Select(file => $"{file.Key} ({Loc.T("строка", "row")} {file.Value})").ToArray(), 4);

            _checker.Add(
                ProblemSeverity.Error,
                Loc.T($"Не найдено: {WizardText.Files(_media.Missing.Count)}: {names}", $"Not found: {WizardText.Files(_media.Missing.Count)}: {names}"),
                _questions.Find(question => question.Number == _media.Missing.First().Value));
        }

        _checker.CheckMedia(_media.Files);
        _checker.CheckStructure(rounds);

        return new PackageDraft(rounds, _media.Files, _checker.Problems) { Info = _package, MissingFileCount = _media.Missing.Count };
    }

    private void ReadRow(TableRow row)
    {
        CheckFormulas(row);
        ReadRound(row);
        ReadTheme(row);

        if (!TableQuestionReader.IsQuestion(row))
        {
            ReadDescription(row);
            ReportProblems(row, null);
            return;
        }

        var model = _reader.Read(row, out var hasPrice);
        ReadInfo(row, model.Info);

        var question = new DraftQuestion(model)
        {
            Number = row.Number,
            IsTableRow = true,
            RoundKey = _roundKey,
            ThemeKey = _themeKey,
            HasOwnPrice = hasPrice
        };

        _questions.Add(question);
        ReportProblems(row, question);
        AddOrder();
    }

    /// <summary>
    /// The text has been lost in the spreadsheet, and the user must know about it.
    /// </summary>
    private static void CheckFormulas(TableRow row)
    {
        foreach (var (index, kind) in row.Kinds.Index())
        {
            // A wrong price is reported anyway
            if (kind is not (TableColumnKind.Ignore or TableColumnKind.Price) && FormulaErrorPattern.IsMatch(row.GetCell(index)))
            {
                row.AddError(Loc.T(
                    $"в столбце «{TableColumn.GetTitle(kind)}» вместо текста стоит ошибка таблицы «{row.GetCell(index)}»",
                    $"the column \"{TableColumn.GetTitle(kind)}\" contains a spreadsheet error \"{row.GetCell(index)}\" instead of a text"));
            }
        }
    }

    private void ReportProblems(TableRow row, DraftQuestion? question)
    {
        foreach (var problem in row.Problems)
        {
            question?.Problems.Add(problem with { Question = question });
            _checker.Add(new WizardProblem(problem.Severity, $"{Loc.T("Строка", "Row")} {row.Number}: {problem.Message}", question));
        }

        foreach (var name in row.MissingFiles)
        {
            question?.Problems.Add(new WizardProblem(ProblemSeverity.Error, Loc.T($"не найден файл «{name}»", $"file \"{name}\" is not found"), question));
        }
    }

    private void AddOrder()
    {
        if (_roundKey != null || _themeKey != null)
        {
            _source.Order.Add((_roundKey, _themeKey));
        }
    }

    #region Rounds and themes

    private void ReadRound(TableRow row)
    {
        var (name, number) = (CellFormats.NormalizeName(row.Get(TableColumnKind.Round)), row.Get(TableColumnKind.RoundNumber));

        if (name.Length == 0 && number.Length == 0)
        {
            return;
        }

        var key = CreateKey(null, name, number);

        if (!string.Equals(key, _roundKey, StringComparison.OrdinalIgnoreCase))
        {
            _roundKey = key;
            _themeKey = null;
        }

        if (!_source.Rounds.TryGetValue(key, out var round))
        {
            _source.Rounds[key] = round = new Round { Name = name };

            // The final round is usually recognized by its name when there is no special column
            if (!_kinds.Contains(TableColumnKind.RoundType) && NamedValues.RoundTypes.TryGetKey(name) == RoundTypes.Final)
            {
                round.Type = RoundTypes.Final;
            }
        }

        if (row.Get(TableColumnKind.RoundType) is { Length: > 0 } typeName)
        {
            if (NamedValues.RoundTypes.TryGetKey(typeName) is { } type)
            {
                round.Type = type;
            }
            else
            {
                row.AddWarning(Loc.T($"неизвестный тип раунда «{typeName}»", $"unknown round type \"{typeName}\""));
                round.Type = typeName;
            }
        }
    }

    private void ReadTheme(TableRow row)
    {
        var (name, number) = (CellFormats.NormalizeName(row.Get(TableColumnKind.Theme)), row.Get(TableColumnKind.ThemeNumber));

        if (name.Length > 0 || number.Length > 0)
        {
            _themeKey = CreateKey(_roundKey, name, number);
            _source.Themes.TryAdd(_themeKey, new Theme { Name = name });
        }
    }

    /// <summary>
    /// The number is more important than the name: rounds and themes with equal names can be distinguished only by numbers.
    /// </summary>
    private static string CreateKey(string? parent, string name, string number) =>
        string.Join(KeySeparator, parent, number.Length > 0 ? KeySeparator + number : name);

    #endregion

    #region Descriptions

    /// <summary>
    /// Reads a row without a question.
    /// </summary>
    private void ReadDescription(TableRow row)
    {
        if (row.Has(TableColumnKind.Theme) || row.Has(TableColumnKind.ThemeNumber))
        {
            ReadInfo(row, _source.Themes[_themeKey!].Info);
            AddOrder();
        }
        else if (row.Has(TableColumnKind.Round) || row.Has(TableColumnKind.RoundNumber))
        {
            ReadInfo(row, _source.Rounds[_roundKey!].Info);
            AddOrder();
        }
        else if (_roundKey != null || _themeKey != null || _questions.Count > 0 || !ReadPackage(row))
        {
            row.AddWarning(Loc.T("пропущена, в ней нет ни вопроса, ни ответа", "skipped, it has neither a question nor an answer"));
        }
    }

    /// <summary>
    /// Reads the description of the package from the first row. Returns false if there is nothing in it.
    /// </summary>
    private bool ReadPackage(TableRow row)
    {
        var package = _package ?? new Package();
        var hasInfo = ReadInfo(row, package.Info);
        var properties = TableQuestionReader.ReadPairs(row);

        foreach (var (name, value) in properties)
        {
            if (!PackageProperties.TryRead(package, name, value))
            {
                row.AddWarning(Loc.T($"неизвестное свойство пакета «{name}» или его значение «{value}»", $"unknown package property \"{name}\" or its value \"{value}\""));
            }
        }

        if (package.Logo.Length > 0)
        {
            var logo = _options.UseDescription ? _media.Find(row, package.Logo, ContentTypes.Image).First() : ContentCell.CreateFile(package.Logo);
            package.Logo = logo.IsRef ? $"@{logo.Value}" : logo.Value;
        }

        if (!hasInfo && properties.Count == 0)
        {
            return false;
        }

        _package = package;
        return true;
    }

    /// <summary>
    /// Reads authors, sources and comments. Returns false if there is nothing in the row.
    /// </summary>
    private static bool ReadInfo(TableRow row, Info info)
    {
        info.Authors.AddRange(CellFormats.NormalizeList(row.GetAll(TableColumnKind.Author).SelectMany(CellFormats.ParseList)));
        info.Sources.AddRange(CellFormats.NormalizeList(row.GetAll(TableColumnKind.Source).SelectMany(CellFormats.ParseList)));

        var comments = CellFormats.NormalizeText(string.Join('\n', row.GetAll(TableColumnKind.Comment)));
        var showmanComments = CellFormats.NormalizeText(string.Join('\n', row.GetAll(TableColumnKind.ShowmanComment)));

        if (comments.Length > 0)
        {
            info.Comments.Text = comments;
        }

        if (showmanComments.Length > 0)
        {
            info.ShowmanComments = new Comments { Text = showmanComments };
        }

        return info.Authors.Count > 0 || info.Sources.Count > 0 || comments.Length > 0 || showmanComments.Length > 0;
    }

    #endregion
}
