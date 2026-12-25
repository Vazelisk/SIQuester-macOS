using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.ViewModel;
using System.ComponentModel;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Package check: findings, navigation to them and automatic corrections.
/// </summary>
public sealed class ValidationViewModel : PackageToolViewModel
{
    /// <summary>
    /// Pause after the last edit before the package is checked again.
    /// </summary>
    private static readonly TimeSpan CheckDelay = TimeSpan.FromMilliseconds(700);

    private readonly DelayedOperation _check;
    private readonly SpellingService? _spelling = App.Current?.Spelling;

    private PackageSnapshot? _snapshot;
    private ValidationReport? _report;

    /// <summary>
    /// Last found misprints. They are shown until new ones are ready, so rows of the list do not disappear for a while after every edit.
    /// </summary>
    private IReadOnlyList<Finding> _misprints = [];

    /// <summary>
    /// Checks external links. Replaced in tests: they must not use the network.
    /// </summary>
    internal Func<Uri, CancellationToken, Task<string?>> LinkCheck { get; set; } = LinkChecker.CheckAsync;

    public ValidationViewModel(QDocument document) : base(document)
    {
        _check = new DelayedOperation(CheckDelay, CheckAsync, exc => MainViewModel.ShowError(exc));
        document.Package.PropertyChanged += Package_PropertyChanged;

        if (_spelling != null)
        {
            _spelling.Changed += Spelling_Changed;
        }

        Refresh();
    }

    #region Source

    /// <summary>
    /// Path to the checked file when it is not the opened document.
    /// </summary>
    public string? FilePath
    {
        get;
        private set
        {
            if (Set(ref field, value))
            {
                OnPropertyChanged(nameof(IsFile));
                OnPropertyChanged(nameof(Title));
            }
        }
    }

    /// <summary>
    /// Is a file on the disk being checked instead of the opened document.
    /// </summary>
    public bool IsFile => FilePath != null;

    /// <summary>
    /// Window title.
    /// </summary>
    public string Title => $"{Loc.T("Проверка пакета", "Package check")} — {(FilePath == null ? Document.FileName : Path.GetFileName(FilePath))}";

    /// <summary>
    /// Name of the opened document.
    /// </summary>
    public string DocumentName => Document.FileName;

    /// <summary>
    /// Shows results for the document.
    /// </summary>
    internal void ShowDocument(QDocument document)
    {
        Document.Package.PropertyChanged -= Package_PropertyChanged;
        document.Package.PropertyChanged += Package_PropertyChanged;
        SetDocument(document);
        FilePath = null;
        _misprints = [];
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(DocumentName));
        Refresh();
    }

    /// <summary>
    /// Checks a file without opening it.
    /// </summary>
    internal void ShowFile(string path)
    {
        FilePath = path;
        _misprints = [];
        Refresh();
    }

    /// <inheritdoc />
    protected override void OnPackageChanged()
    {
        if (!IsFile)
        {
            _check.Request();
        }
    }

    /// <inheritdoc />
    protected override void OnDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Problems of the file disappear after saving
        if (e.PropertyName is nameof(QDocument.Changed) or nameof(QDocument.Path))
        {
            OnPackageChanged();
        }
        else if (e.PropertyName == nameof(QDocument.FileName))
        {
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(DocumentName));
        }
    }

    private void Package_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // This property is not a part of the undo history
        if (e.PropertyName == nameof(PackageViewModel.HasQualityControl))
        {
            OnPackageChanged();
        }
    }

    #endregion

    #region Check

    /// <summary>
    /// Is the check being performed.
    /// </summary>
    public bool IsBusy { get; private set => Set(ref field, value); }

    /// <summary>
    /// Check that external links are available. Requires the internet, so it is turned off by default.
    /// </summary>
    public bool CheckLinks
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                Refresh();
            }
        }
    }

    /// <summary>
    /// Are there dictionaries for the check of spelling.
    /// </summary>
    public bool CanCheckSpelling => _spelling?.IsEnabled == true;

    /// <summary>
    /// Look for misprints.
    /// </summary>
    public bool CheckSpelling
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                Refresh();
            }
        }
    } = true;

    /// <summary>
    /// The dictionary or the setting of the application has been changed.
    /// </summary>
    private void Spelling_Changed()
    {
        OnPropertyChanged(nameof(CanCheckSpelling));
        Refresh();
    }

    /// <summary>
    /// Checks the package immediately.
    /// </summary>
    public void Refresh() => _check.Run();

    /// <summary>
    /// Waits until results correspond to the current state of the document.
    /// </summary>
    internal async Task WaitAsync()
    {
        while (_check.IsActive)
        {
            _check.Run();
            await _check.Current;
        }
    }

    private async Task CheckAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            var path = FilePath;
            var snapshot = path == null ? PackageSnapshot.Create(Document) : null;

            var report = await Task.Run(
                () => snapshot == null ? PackageValidator.CheckFile(path!, cancellationToken) : PackageValidator.Check(snapshot, cancellationToken),
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            var misprints = CanCheckSpelling && CheckSpelling
                ? PackageSpelling.CheckAsync(report.Texts, _spelling!, cancellationToken)
                : Task.FromResult<IReadOnlyList<Finding>>([]);

            // Main results are shown at once: dictionaries and especially servers can answer for a long time.
            // Usually all words are already known. Then the list is not created twice, because it could not restore the focus in between
            if (!misprints.IsCompleted)
            {
                Show(report, snapshot, cancellationToken);
            }

            _misprints = await misprints;
            Show(report, snapshot, cancellationToken);

            if (CheckLinks && snapshot != null)
            {
                var links = await Task.Run(() => PackageValidator.CheckLinksAsync(snapshot, LinkCheck, cancellationToken), cancellationToken);
                Show(report with { Findings = [.. report.Findings, .. links] }, snapshot, cancellationToken);
            }
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested) // Otherwise a newer check has been started
            {
                IsBusy = false;
            }
        }
    }

    private void Show(ValidationReport report, PackageSnapshot? snapshot, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        report = report with { Findings = PackageValidator.Sort([.. report.Findings, .. _misprints]) };
        _report = report;
        _snapshot = snapshot;

        Conclusion = ReportText.GetConclusion(report.Findings);
        ErrorCount = report.Findings.Count(finding => finding.Severity == Severity.Error);
        WarningCount = report.Findings.Count(finding => finding.Severity == Severity.Warning);
        InfoCount = report.Findings.Count(finding => finding.Severity == Severity.Info);
        IsReady = ErrorCount == 0 && WarningCount == 0;
        HasErrors = ErrorCount > 0;
        HasOnlyWarnings = ErrorCount == 0 && WarningCount > 0;
        ShowTotals(report.Totals);
        UpdateRows();
    }

    #endregion

    #region Results

    /// <summary>
    /// Short conclusion: is the package ready.
    /// </summary>
    public string Conclusion { get; private set => Set(ref field, value); } = Loc.T("Идёт проверка…", "Checking…");

    /// <summary>
    /// Are there no errors and warnings.
    /// </summary>
    public bool IsReady { get; private set => Set(ref field, value); }

    public bool HasErrors { get; private set => Set(ref field, value); }

    public bool HasOnlyWarnings { get; private set => Set(ref field, value); }

    public int ErrorCount { get; private set => Set(ref field, value); }

    public int WarningCount { get; private set => Set(ref field, value); }

    public int InfoCount { get; private set => Set(ref field, value); }

    /// <summary>
    /// Are general numbers known. They are not if the package cannot be loaded.
    /// </summary>
    public bool HasTotals { get; private set => Set(ref field, value); }

    public int RoundCount { get; private set => Set(ref field, value); }

    public int ThemeCount { get; private set => Set(ref field, value); }

    public int QuestionCount { get; private set => Set(ref field, value); }

    public string PlayTime { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Explains the play time.
    /// </summary>
    public string PlayTimeDetails { get; private set => Set(ref field, value); } = "";

    public string MediaSize { get; private set => Set(ref field, value); } = "";

    public string MediaSizeDetails { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Used part of the maximum package size in percents.
    /// </summary>
    public double SizePercent { get; private set => Set(ref field, value); }

    public bool IsSizeExceeded { get; private set => Set(ref field, value); }

    private void ShowTotals(PackageTotals? totals)
    {
        HasTotals = totals != null;

        if (totals == null)
        {
            return;
        }

        RoundCount = totals.Rounds;
        ThemeCount = totals.Themes;
        QuestionCount = totals.Questions;
        PlayTime = $"≈ {ReportText.FormatTime(totals.PlayTime)}";

        PlayTimeDetails = Loc.T(
            $"Показ вопросов — {ReportText.FormatTime(totals.ContentTime)}, ещё примерно по 20 секунд на выбор вопроса и ответ",
            $"Showing questions takes {ReportText.FormatTime(totals.ContentTime)} plus about 20 seconds for choosing and answering each of them");

        MediaSize = $"{FileSize.Format(totals.MediaSize)} {Loc.T("из", "of")} {FileSize.Format(totals.SizeLimit)}";

        MediaSizeDetails = Loc.T(
            $"Файлов: {totals.FileCount}. Пакет больше {FileSize.Format(totals.SizeLimit)} не загрузится на игровой сервер",
            $"Files: {totals.FileCount}. A package larger than {FileSize.Format(totals.SizeLimit)} cannot be uploaded to the game server");

        SizePercent = Math.Min(100, 100.0 * totals.MediaSize / totals.SizeLimit);
        IsSizeExceeded = totals.MediaSize > totals.SizeLimit;
    }

    /// <summary>
    /// Groups and findings which match the filter.
    /// </summary>
    public IReadOnlyList<ValidationRow> Rows { get; private set => Set(ref field, value); } = [];

    /// <summary>
    /// Text shown instead of an empty list.
    /// </summary>
    public string? EmptyText { get; private set => Set(ref field, value); }

    /// <summary>
    /// Number of findings which can be corrected automatically.
    /// </summary>
    public int FixCount { get; private set => Set(ref field, value); }

    /// <summary>
    /// 0 - by rounds and themes, 1 - by importance.
    /// </summary>
    public int Grouping
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                UpdateRows();
            }
        }
    }

    public bool ShowErrors
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                UpdateRows();
            }
        }
    } = true;

    public bool ShowWarnings
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                UpdateRows();
            }
        }
    } = true;

    public bool ShowInfo
    {
        get;
        set
        {
            if (Set(ref field, value))
            {
                UpdateRows();
            }
        }
    } = true;

    public string FilterText
    {
        get;
        set
        {
            if (Set(ref field, value ?? ""))
            {
                UpdateRows();
            }
        }
    } = "";

    private void UpdateRows()
    {
        if (_report == null)
        {
            return;
        }

        var text = FilterText.Trim();

        var findings = _report.Findings.Where(finding => IsVisible(finding.Severity) && (text.Length == 0 || new[]
        {
            finding.Message, finding.Details, finding.Place, finding.RuleId, ReportText.GetGroup(finding)
        }.Any(value => value?.Contains(text, StringComparison.CurrentCultureIgnoreCase) == true))).ToArray();

        var groups = Grouping == 0
            ? findings.GroupBy(ReportText.GetGroup)
            : findings.OrderBy(finding => finding.Severity).GroupBy(finding => ReportText.GetTitle(finding.Severity));

        var rows = new List<ValidationRow>();

        foreach (var group in groups)
        {
            rows.Add(new ValidationGroupRow(group.Key, group.Count()));
            rows.AddRange(group.Select(CreateRow));
        }

        Rows = rows;
        FixCount = _report.Findings.Select(finding => finding.Fix).OfType<FindingFix>().Where(CanFix).Distinct().Count();

        EmptyText = findings.Length > 0
            ? null
            : _report.Findings.Count > 0
                ? Loc.T("Нет замечаний, которые подходят под фильтр", "No findings match the filter")
                : ReportText.GetConclusion([]);
    }

    private bool IsVisible(Severity severity) => severity switch
    {
        Severity.Error => ShowErrors,
        Severity.Warning => ShowWarnings,
        _ => ShowInfo
    };

    private bool CanFix(FindingFix? fix) => fix != null && _snapshot != null;

    private bool CanFix(Finding finding) => CanFix(finding.Fix) || finding.UnknownWord != null && _snapshot != null;

    private ValidationFindingRow CreateRow(Finding finding)
    {
        // The title of the group already contains the round and the theme
        var place = Grouping == 0 && finding.Area == FindingArea.Content ? finding.Element : finding.Place;
        return new ValidationFindingRow(finding, GetSource(finding), place, CanFix(finding));
    }

    /// <summary>
    /// Finds the element of the document.
    /// </summary>
    private object? GetSource(Finding finding)
    {
        if (_snapshot == null)
        {
            return null;
        }

        return _snapshot.GetSource(finding.Target) ?? finding.Path?.Find(Document.Package);
    }

    /// <summary>
    /// Gets a text of the report.
    /// </summary>
    internal string GetText() => _report == null ? "" : ReportText.Create(_report);

    #endregion

    #region Actions

    /// <summary>
    /// Shows the element in the document.
    /// </summary>
    internal void Navigate(ValidationFindingRow row) => NavigateTo(row.Source);

    /// <summary>
    /// Corrects the problem automatically.
    /// </summary>
    internal void Fix(ValidationFindingRow row) => Fix([row.Finding]);

    /// <summary>
    /// Corrects all problems which have a safe automatic correction. The document gets a single undo step.
    /// </summary>
    internal void FixAll()
    {
        if (_report != null)
        {
            Fix(_report.Findings);
        }
    }

    private void Fix(IReadOnlyList<Finding> findings)
    {
        if (_snapshot == null)
        {
            return;
        }

        var snapshot = _snapshot;

        Change(() =>
        {
            var fileCount = MediaFile.GetAll(Document).Count;
            var count = PackageFixer.Fix(Document, snapshot, findings);
            var removedCount = fileCount - MediaFile.GetAll(Document).Count;

            return count == 0
                ? Loc.T("Ничего не исправлено: пакет уже изменился", "Nothing is corrected: the package has already been changed")
                : $"{Loc.T("Исправлено", "Corrected")}: {count}{(removedCount > 0 ? Loc.T($", удалено файлов: {removedCount}", $", files removed: {removedCount}") : "")}";
        });

        // Results are refreshed at once instead of waiting for the end of editing
        Refresh();
    }

    /// <summary>
    /// Replaces an unknown word in the whole package.
    /// </summary>
    internal void ReplaceWord(UnknownWord word, string correction)
    {
        Change(() => $"{Loc.T("Исправлено", "Corrected")}: {(_spelling == null ? 0 : PackageSpelling.Replace(Document, word, correction, _spelling))}");
        Refresh();
    }

    #endregion

    protected override void Dispose(bool disposing)
    {
        Document.Package.PropertyChanged -= Package_PropertyChanged;

        if (_spelling != null)
        {
            _spelling.Changed -= Spelling_Changed;
        }

        _check.Dispose();
        base.Dispose(disposing);
    }
}
