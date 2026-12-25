using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.ViewModel;
using SIQuester.ViewModel.PlatformSpecific;
using System.Collections.ObjectModel;
using System.Globalization;
using Utils.Commands;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Creates a package from a table: a file or cells copied from a spreadsheet.
/// </summary>
internal sealed class TableImportViewModel : WizardViewModel
{
    private const string Auto = "auto";

    private byte[]? _data;
    private IReadOnlyList<string> _mediaPaths = [];
    private string _text = "";
    private IReadOnlyList<string[]> _rows = [];
    private int _headerRow = -1;
    private int _missingFileCount;
    private bool _areDocumentsSearched;
    private string _sourceName = "";
    private string _sourceInfo = "";
    private string _encoding = Auto;
    private string _delimiter = Auto;
    private bool _hasHeader = true;
    private bool _areColumnsChanged;
    private bool _isClosed;

    public override string Header => Loc.T("Пакет из таблицы", "Package from table");

    #region Source

    /// <summary>
    /// File name or "Clipboard".
    /// </summary>
    public string SourceName
    {
        get => _sourceName;
        private set => Set(ref _sourceName, value);
    }

    /// <summary>
    /// Number of rows and columns.
    /// </summary>
    public string SourceInfo
    {
        get => _sourceInfo;
        private set => Set(ref _sourceInfo, value);
    }

    public bool HasTable => _rows.Count > 0;

    /// <summary>
    /// The table is loaded, but it is not known which columns contain questions.
    /// </summary>
    public bool HasNoQuestions => HasTable && Draft.Rounds.Count == 0;

    /// <summary>
    /// The table has been read from a file, so its encoding can be changed.
    /// </summary>
    public bool IsFile => _data != null;

    public SimpleCommand SelectFile { get; }

    public SimpleCommand PasteTable { get; }

    /// <summary>
    /// Saves an example of a table.
    /// </summary>
    public SimpleCommand SaveTemplate { get; }

    /// <summary>
    /// Field for pasting: the text becomes a table and the field is cleared.
    /// </summary>
    public string PastedText
    {
        get => "";
        set
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                LoadText(value);
            }

            OnPropertyChanged();
        }
    }

    public IReadOnlyDictionary<string, string> Encodings { get; } = new Dictionary<string, string>
    {
        [Auto] = Loc.T("автоматически", "automatically"),
        ["utf-8"] = "UTF-8",
        ["utf-16"] = "UTF-16",
        ["utf-16BE"] = "UTF-16 BE",
        ["windows-1251"] = "Windows-1251",
        ["x-mac-cyrillic"] = Loc.T("Кириллица (macOS)", "Cyrillic (macOS)"),
        ["cp866"] = "DOS (CP866)",
        ["koi8-r"] = "KOI8-R",
    };

    public string Encoding
    {
        get => _encoding;
        set
        {
            if (Set(ref _encoding, value))
            {
                ReadTable(true);
            }
        }
    }

    public IReadOnlyDictionary<string, string> Delimiters { get; } = new Dictionary<string, string>
    {
        [Auto] = Loc.T("автоматически", "automatically"),
        [";"] = Loc.T("точка с запятой", "semicolon"),
        [","] = Loc.T("запятая", "comma"),
        ["\t"] = Loc.T("табуляция", "tab"),
        ["|"] = Loc.T("вертикальная черта", "vertical bar"),
    };

    public string Delimiter
    {
        get => _delimiter;
        set
        {
            if (Set(ref _delimiter, value))
            {
                ReadTable(true);
            }
        }
    }

    /// <summary>
    /// The table has a row with names of columns.
    /// </summary>
    public bool HasHeader
    {
        get => _hasHeader;
        set
        {
            if (Set(ref _hasHeader, value))
            {
                CreateColumns();
                UpdateNow();
            }
        }
    }

    /// <summary>
    /// Columns of the table.
    /// </summary>
    public ObservableCollection<ColumnViewModel> Columns { get; } = [];

    #endregion

    /// <summary>
    /// Media files.
    /// </summary>
    public TableMediaViewModel Media { get; } = new();

    public SimpleCommand SelectMediaFolder { get; }

    public SimpleCommand RemoveMediaFolder { get; }

    public TableImportViewModel(WizardContext context) : base(context, true, false)
    {
        Attach(Media);

        SelectFile = CreateCommand(SelectFileAsync);
        PasteTable = CreateCommand(PasteAsync);
        SaveTemplate = new SimpleCommand(_ => SaveTemplateFile());
        SelectMediaFolder = CreateCommand(SelectMediaFolderAsync);
        RemoveMediaFolder = new SimpleCommand(_ => SetMedia([], MediaLibrary.Empty));
        Media.Show(0);
    }

    #region Loading

    private async Task SelectFileAsync()
    {
        var files = await Dialogs.SelectFilesAsync(Loc.T("Выберите таблицу", "Select a table"), false, WizardDialogs.TextFilter, WizardDialogs.AllFiles);

        if (files.Count > 0)
        {
            await LoadFileAsync(files[0]);
        }
    }

    /// <summary>
    /// Reads a table from a text file.
    /// </summary>
    public async Task LoadFileAsync(string path)
    {
        if (TableFile.IsDocument(path))
        {
            PlatformManager.Instance.Inform(Loc.T(
                "Файлы Numbers, Excel и Word напрямую не читаются. Скопируйте ячейки и нажмите «Вставить», либо сохраните таблицу в формате CSV.",
                "Numbers, Excel and Word files cannot be read directly. Copy cells and press \"Paste\" or save the table as CSV."), true);

            return;
        }

        if (await TableFile.TryReadTextAsync(path) is not { } data)
        {
            return;
        }

        (_data, SourceName) = (data, path);
        Load(Path.GetFileNameWithoutExtension(path));

        // Files are usually kept near the table
        if (_missingFileCount > 0 && !Media.HasFolder && Path.GetDirectoryName(path) is { Length: > 0 } folder)
        {
            await LoadMediaAsync(folder, true);
        }
    }

    /// <summary>
    /// Accepts files and folders dropped or copied by the user: folders, pictures and sounds are mentioned in the table, any other file is a table.
    /// </summary>
    public async Task DropAsync(IReadOnlyList<string> paths)
    {
        var media = paths.Where(path => !TableFile.IsDocument(path) && (Directory.Exists(path) || MediaFormats.IsMediaName(path))).ToArray();

        if (paths.Except(media).FirstOrDefault() is { } file)
        {
            await LoadFileAsync(file);
        }

        if (media.Length > 0)
        {
            // Separate files complete the selected folder
            await LoadMediaAsync(media.Any(Directory.Exists) ? media : [.. _mediaPaths.Union(media)], false);
        }
    }

    /// <inheritdoc />
    public override async Task PasteAsync()
    {
        if (await Dialogs.GetClipboardFilesAsync() is { Count: > 0 } files)
        {
            await DropAsync(files);
        }
        else if (await Dialogs.GetClipboardTextAsync() is { } text && !string.IsNullOrWhiteSpace(text))
        {
            LoadText(text);
        }
        else
        {
            PlatformManager.Instance.Inform(Loc.T(
                "В буфере обмена нет таблицы. Выделите ячейки в Numbers, Excel или Google Таблицах и скопируйте их.",
                "There is no table in the clipboard. Select cells in Numbers, Excel or Google Sheets and copy them."));
        }
    }

    /// <summary>
    /// Reads copied cells.
    /// </summary>
    public void LoadText(string text)
    {
        (_data, _text) = (null, text);
        SourceName = Loc.T("Из буфера обмена", "From the clipboard");
        Load("");
    }

    /// <summary>
    /// Shows a new table.
    /// </summary>
    /// <param name="name">Name for the new package.</param>
    private void Load(string name)
    {
        (_encoding, _delimiter) = (Auto, Auto);
        (_areColumnsChanged, _areDocumentsSearched) = (false, false);
        OnPropertyChanged(nameof(Encoding));
        OnPropertyChanged(nameof(Delimiter));
        OnPropertyChanged(nameof(IsFile));
        ReadTable(false);
        Info.Suggest(name, Draft.Info);
    }

    /// <summary>
    /// Divides the text into cells.
    /// </summary>
    /// <param name="keepHeader">Keep the option which tells that the table has headers.</param>
    private void ReadTable(bool keepHeader)
    {
        if (_data != null)
        {
            _text = TextDecoder.Decode(_data, _encoding == Auto ? TextDecoder.Detect(_data) : _encoding);
        }

        var directive = DelimitedText.TryReadDirective(_text);
        var text = directive?.Text ?? _text;
        var delimiter = _delimiter != Auto ? _delimiter[0] : directive?.Delimiter ?? (text.Contains('\t') && _data == null ? '\t' : DelimitedText.DetectDelimiter(text));

        _rows = DelimitedText.Parse(text, delimiter);

        if (!keepHeader)
        {
            _hasHeader = ColumnRecognizer.FindHeader(_rows) >= 0;
            OnPropertyChanged(nameof(HasHeader));
        }

        CreateColumns();
        OnPropertyChanged(nameof(HasTable));
        UpdateNow();
    }

    /// <summary>
    /// Recognizes the meaning of columns. Columns set by the user are kept while their number is the same.
    /// </summary>
    private void CreateColumns()
    {
        _headerRow = HasHeader ? Math.Max(ColumnRecognizer.FindHeader(_rows), _rows.Index().FirstOrDefault(row => row.Item.Any(cell => !string.IsNullOrWhiteSpace(cell))).Index) : -1;

        var count = _rows.Count == 0 ? 0 : _rows.Max(row => row.Length);
        var header = _headerRow >= 0 && _headerRow < _rows.Count ? _rows[_headerRow] : [];
        var body = _rows.Skip(_headerRow + 1).ToArray();

        var kinds = _areColumnsChanged && Columns.Count == count
            ? [.. Columns.Select(column => column.KindValue)]
            : header.Length > 0 ? ColumnRecognizer.RecognizeHeader(header) : ColumnRecognizer.Guess(body);

        var options = EnumOptions.Create(TableColumn.All.Select(column => column.Kind));

        Columns.Clear();

        for (var i = 0; i < count; i++)
        {
            var column = new ColumnViewModel(
                i < header.Length ? header[i].Trim() : "",
                body.Select(row => i < row.Length ? row[i].Trim() : "").FirstOrDefault(value => value.Length > 0, ""),
                i < kinds.Length ? kinds[i] : TableColumnKind.Ignore,
                options);

            column.Changed += () =>
            {
                _areColumnsChanged = true;
                ScheduleUpdate();
            };

            Columns.Add(column);
        }
    }

    #endregion

    #region Media

    private async Task SelectMediaFolderAsync()
    {
        if (await Dialogs.SelectFolderAsync(Loc.T("Выберите папку с файлами из таблицы", "Select the folder with files from the table")) is { } folder)
        {
            await LoadMediaAsync(folder, false);
        }
    }

    /// <summary>
    /// Finds files in the folder.
    /// </summary>
    /// <param name="folder">Folder with media files.</param>
    /// <param name="isGuess">The folder has been guessed: it is used only if it contains files mentioned in the table.</param>
    public Task LoadMediaAsync(string folder, bool isGuess) => LoadMediaAsync([folder], isGuess);

    private async Task LoadMediaAsync(IReadOnlyList<string> paths, bool isGuess)
    {
        var library = MediaLibrary.Empty;

        var isFinished = await RunAsync(
            Loc.T("Поиск файлов…", "Searching for files…"),
            async cancellationToken => library = new MediaLibrary((await Task.Run(() => MediaFolderScanner.Scan(paths, true, cancellationToken), cancellationToken)).Files));

        if (isFinished && (!isGuess || Import([library]).Media.Files.Count > 0))
        {
            SetMedia(paths, library);
            UpdateNow();
        }
    }

    private void SetMedia(IReadOnlyList<string> paths, MediaLibrary library)
    {
        _mediaPaths = paths;
        Media.SetFolder(WizardText.Paths(paths), library);
    }

    /// <summary>
    /// Looks for missing files in opened packages: an exported table refers to files of its package.
    /// </summary>
    private async Task SearchInDocumentsAsync()
    {
        _areDocumentsSearched = true;

        foreach (var document in Documents.OrderByDescending(document => document == Target.Document).ToArray())
        {
            if (Media.Contains(document))
            {
                continue;
            }

            await Media.AddAsync(document);

            if (_isClosed)
            {
                return;
            }

            UpdateNow();

            if (_missingFileCount == 0)
            {
                return;
            }
        }
    }

    #endregion

    #region Draft

    protected override PackageDraft CreateDraft()
    {
        if (_rows.Count == 0)
        {
            SourceInfo = "";
            return PackageDraft.Empty;
        }

        var kinds = Columns.Select(column => column.KindValue).ToArray();

        Structure.SetSource(
            kinds.Contains(TableColumnKind.Theme) || kinds.Contains(TableColumnKind.ThemeNumber),
            kinds.Contains(TableColumnKind.Round) || kinds.Contains(TableColumnKind.RoundNumber));

        var rowCount = _rows.Skip(_headerRow + 1).Count(row => !row.All(string.IsNullOrWhiteSpace));
        var columnCount = Columns.Count(column => !column.IsEmpty);

        SourceInfo = Loc.T($"Строк: {rowCount}, столбцов: {columnCount}", $"Rows: {rowCount}, columns: {columnCount}")
            + (_headerRow > 0 ? Loc.T($". Заголовки — в строке {_headerRow + 1}, строки выше не используются", $". Headers are in the row {_headerRow + 1}, rows above it are not used") : "");

        return Import(Media.Libraries);
    }

    private PackageDraft Import(IReadOnlyList<MediaLibrary> libraries) => TableImporter.Import(
        _rows,
        [.. Columns.Select(column => column.KindValue)],
        new TableImportOptions
        {
            Structure = Target.Adjust(Structure.CreateOptions()),
            HeaderRow = _headerRow,
            ImageDuration = TimeSpan.FromSeconds(Media.ImageSeconds),
            HasQualityControl = IsQualityRequired,
            UseDescription = Target.IsNew || Target.Selected.Placement == DraftPlacement.Replace && Info.AreChangesAccepted,
            ExistingLength = Target.ExistingLength,
        },
        libraries);

    protected override void OnDraftUpdated()
    {
        OnPropertyChanged(nameof(HasNoQuestions));
        _missingFileCount = Draft.MissingFileCount;
        Media.Show(_missingFileCount);

        // The table which has been exported from the opened package is usually returned to it
        TargetHint = Target is { IsNew: true, Document: { } document } && Draft.Info is { Name.Length: > 0 } info && info.Name == document.Package.Model.Name
            ? Loc.T("Таблица сохранена из этого пакета. Чтобы вернуть в него исправления, выберите «Заменить все раунды»", "The table is saved from this package. To return corrections to it, select \"Replace all rounds\"")
            : "";

        var changes = Target is { Selected.Placement: DraftPlacement.Replace, Document: { } target } && Draft.Info is { } description
            ? PackageDescription.GetChanges(target.Document, description)
            : [];

        Info.Changes = changes.Count > 0 ? $"{Loc.T("Обновить описание пакета", "Update the package description")}: {string.Join(", ", changes).ToLower(CultureInfo.CurrentCulture)}" : "";

        if (_missingFileCount > 0 && !_areDocumentsSearched)
        {
            Execute(SearchInDocumentsAsync);
        }
    }

    protected override void OnDocumentClosed(QDocument document) => Media.Remove(document);

    /// <summary>
    /// The table and the selected columns are not kept anywhere, so an accidental Cmd+W must not remove them.
    /// </summary>
    protected override Task Close_Executed(object? arg) =>
        !HasTable || PlatformManager.Instance.Confirm(Loc.T("Пакет из таблицы ещё не создан. Закрыть мастер?", "The package has not been created yet. Close the wizard?"))
            ? base.Close_Executed(arg)
            : Task.CompletedTask;

    protected override void OnDocumentOpened()
    {
        if (_missingFileCount > 0)
        {
            _areDocumentsSearched = false;
            ScheduleUpdate();
        }
    }

    #endregion

    private void SaveTemplateFile()
    {
        var path = Dialogs.SelectFileToSave(
            Loc.T("Сохранить пример таблицы", "Save an example of a table"),
            Loc.T("Пример таблицы", "Table example"),
            TableFile.Extension,
            Loc.T("Таблица CSV", "CSV table"));

        if (path == null)
        {
            return;
        }

        try
        {
            TableFile.Save(path, TableTemplate.Create());
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            OnError(exc);
        }
    }

    protected override void Dispose(bool disposing)
    {
        _isClosed = true;
        base.Dispose(disposing);
    }
}
