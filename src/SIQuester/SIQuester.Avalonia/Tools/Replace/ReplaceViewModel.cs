using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.ViewModel;
using System.ComponentModel;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Replace;

/// <summary>
/// Find and replace in the whole package.
/// </summary>
public sealed class ReplaceViewModel : PackageToolViewModel
{
    /// <summary>
    /// Maximum number of fragments in the list.
    /// </summary>
    private const int MaxRowCount = 5000;

    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(250);

    private readonly DelayedOperation _search;

    private IReadOnlyList<TextMatch> _matches = [];
    private ReplaceOptions? _lastOptions;
    private bool _isUpdating;

    public ReplaceViewModel(QDocument document) : base(document) =>
        _search = new DelayedOperation(SearchDelay, SearchAsync, exc => MainViewModel.ShowError(exc));

    /// <summary>
    /// Window title.
    /// </summary>
    public string Title => $"{Loc.T("Найти и заменить", "Find and replace")} — {Document.FileName}";

    /// <summary>
    /// Searches in another document.
    /// </summary>
    internal void ShowDocument(QDocument document)
    {
        SetDocument(document);
        OnPropertyChanged(nameof(Title));
        _search.Run();
    }

    /// <inheritdoc />
    protected override void OnDocumentPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QDocument.FileName))
        {
            OnPropertyChanged(nameof(Title));
        }
    }

    /// <inheritdoc />
    protected override void OnPackageChanged() => _search.Request();

    #region Options

    public string Query { get; set => SetOption(ref field, value ?? ""); } = "";

    public string Replacement { get; set => SetOption(ref field, value ?? ""); } = "";

    public bool MatchCase { get; set => SetOption(ref field, value); }

    public bool WholeWords { get; set => SetOption(ref field, value); }

    public bool IsRegex { get; set => SetOption(ref field, value); }

    public bool InNames { get; set => SetOption(ref field, value); } = true;

    public bool InQuestions { get; set => SetOption(ref field, value); } = true;

    public bool InAnswers { get; set => SetOption(ref field, value); } = true;

    public bool InComments { get; set => SetOption(ref field, value); } = true;

    public bool InSources { get; set => SetOption(ref field, value); } = true;

    private void SetOption<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (Set(ref field, value, propertyName))
        {
            _search.Request();
        }
    }

    private ReplaceOptions CreateOptions() => new()
    {
        Query = Query,
        Replacement = PackageText.RemoveInvalidCharacters(Replacement),
        MatchCase = MatchCase,
        WholeWords = WholeWords,
        IsRegex = IsRegex,
        Kinds = (InNames ? PackageTextKinds.Names : 0)
            | (InQuestions ? PackageTextKinds.Questions : 0)
            | (InAnswers ? PackageTextKinds.Answers : 0)
            | (InComments ? PackageTextKinds.Comments : 0)
            | (InSources ? PackageTextKinds.Sources : 0)
    };

    #endregion

    #region Search

    /// <summary>
    /// Found fragments.
    /// </summary>
    public IReadOnlyList<ReplaceRow> Rows { get; private set => Set(ref field, value); } = [];

    /// <summary>
    /// Number of found fragments.
    /// </summary>
    public string FoundText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Explains what is wrong with the query.
    /// </summary>
    public string? ErrorText { get; private set => Set(ref field, value); }

    /// <summary>
    /// Text shown instead of an empty list.
    /// </summary>
    public string? EmptyText { get; private set => Set(ref field, value); } = StartText;

    private static string StartText => Loc.T(
        "Введите текст, который нужно найти. Пакет изменится только после нажатия кнопки «Заменить».",
        "Enter a text to find. The package is changed only after you press Replace.");

    /// <summary>
    /// Number of all found fragments.
    /// </summary>
    public int MatchCount { get; private set => Set(ref field, value); }

    /// <summary>
    /// Number of marked fragments.
    /// </summary>
    public int CheckedCount { get; private set => Set(ref field, value); }

    /// <summary>
    /// Waits until the list corresponds to the query and the document.
    /// </summary>
    internal async Task WaitAsync()
    {
        while (_search.IsActive)
        {
            _search.Run();
            await _search.Current;
        }
    }

    private async Task SearchAsync(CancellationToken cancellationToken)
    {
        var options = CreateOptions();
        string? error = null;
        IReadOnlyList<TextMatch> matches = [];

        if (options.Query.Length > 0)
        {
            var texts = TextReplacer.Capture(Document, options.Kinds);

            try
            {
                matches = await Task.Run(() => TextReplacer.Find(texts, options, cancellationToken), cancellationToken);
            }
            catch (RegexParseException exc)
            {
                error = GetErrorText(exc);
            }
            catch (RegexMatchTimeoutException)
            {
                error = Loc.T("Регулярное выражение слишком сложное", "The regular expression is too complex");
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        ShowMatches(matches, options, error);
    }

    /// <summary>
    /// Describes an error of a regular expression. Messages of the platform are not localized.
    /// </summary>
    private static string GetErrorText(RegexParseException exception)
    {
        var reason = exception.Error switch
        {
            RegexParseError.InsufficientClosingParentheses => Loc.T("не хватает закрывающей скобки", "a closing parenthesis is missing"),
            RegexParseError.InsufficientOpeningParentheses => Loc.T("лишняя закрывающая скобка", "there is an extra closing parenthesis"),
            RegexParseError.UnterminatedBracket => Loc.T("не закрыта квадратная скобка", "a square bracket is not closed"),
            RegexParseError.QuantifierAfterNothing or RegexParseError.NestedQuantifiersNotParenthesized =>
                Loc.T("перед знаком повторения нет символа", "there is nothing to repeat"),
            RegexParseError.UnescapedEndingBackslash => Loc.T("в конце стоит обратная косая черта", "there is a backslash at the end"),
            _ => Loc.T("неверная запись", "the syntax is wrong")
        };

        return Loc.T(
            $"Ошибка в регулярном выражении: {reason} (символ {exception.Offset})",
            $"Error in the regular expression: {reason} (character {exception.Offset})");
    }

    private void ShowMatches(IReadOnlyList<TextMatch> matches, ReplaceOptions options, string? error)
    {
        // Marks are kept when the document is edited or only the replacement is changed
        var skipped = _lastOptions != null && _lastOptions with { Replacement = "" } == options with { Replacement = "" }
            ? Rows.Where(row => !row.IsChecked).Select(row => row.Key).ToHashSet()
            : [];

        _lastOptions = options;
        _matches = matches;

        var rows = new List<ReplaceRow>(Math.Min(matches.Count, MaxRowCount));

        foreach (var match in matches.Take(MaxRowCount))
        {
            var row = new ReplaceRow(match);
            row.IsChecked = !skipped.Contains(row.Key);
            row.PropertyChanged += Row_PropertyChanged;
            rows.Add(row);
        }

        Rows = rows;
        MatchCount = matches.Count;
        ErrorText = error;
        UpdateCheckedCount();

        FoundText = matches.Count == 0
            ? ""
            : Loc.T($"Найдено {CountText.Matches(matches.Count)}", $"{CountText.Matches(matches.Count)} found")
                + (matches.Count > MaxRowCount ? Loc.T($", показаны первые {MaxRowCount}", $", the first {MaxRowCount} are shown") : "");

        EmptyText = matches.Count > 0 || error != null
            ? null
            : options.Query.Length == 0
                ? StartText
                : options.Kinds == PackageTextKinds.None ? Loc.T("Отметьте, где искать", "Select where to search") : Loc.T("Ничего не найдено", "Nothing is found");
    }

    private void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_isUpdating)
        {
            UpdateCheckedCount();
        }
    }

    private void UpdateCheckedCount() => CheckedCount = Rows.Count(row => row.IsChecked);

    /// <summary>
    /// Marks or clears all found fragments.
    /// </summary>
    internal void CheckAll(bool isChecked)
    {
        _isUpdating = true;

        try
        {
            foreach (var row in Rows)
            {
                row.IsChecked = isChecked;
            }
        }
        finally
        {
            _isUpdating = false;
        }

        UpdateCheckedCount();
    }

    #endregion

    #region Replacement

    /// <summary>
    /// Replaces marked fragments.
    /// </summary>
    internal Task ReplaceCheckedAsync() => ReplaceAsync(() => Rows.Where(row => row.IsChecked).Select(row => row.Match));

    /// <summary>
    /// Replaces all found fragments.
    /// </summary>
    internal Task ReplaceAllAsync() => ReplaceAsync(() => _matches);

    private async Task ReplaceAsync(Func<IEnumerable<TextMatch>> selector)
    {
        // The user could press the button before the last changes have been taken into account
        EditCommands.Flush();
        await WaitAsync();
        var matches = selector().ToArray();

        if (matches.Length == 0 || ErrorText != null)
        {
            return;
        }

        if (matches.All(match => match.Replacement.Length == 0) && !ConfirmRemoval(matches.Length))
        {
            return;
        }

        Change(() => $"{Loc.T("Заменено", "Replaced")}: {TextReplacer.Replace(Document, matches)}");
        await WaitAsync();
    }

    /// <summary>
    /// An empty replacement removes found texts. Usually this means that the user has forgotten to fill in the field.
    /// </summary>
    private static bool ConfirmRemoval(int count) => App.Current?.PlatformManager.Confirm(Loc.T(
        $"Поле «Заменить на» пустое: найденный текст будет удалён ({count}). Продолжить?",
        $"The replacement is empty: found texts will be removed ({count}). Continue?")) != false;

    #endregion

    /// <summary>
    /// Shows the fragment in the document.
    /// </summary>
    internal void Navigate(ReplaceRow row) => NavigateTo((object?)row.Match.Text.ContentItem ?? row.Match.Text.Owner);

    protected override void Dispose(bool disposing)
    {
        _search.Dispose();
        base.Dispose(disposing);
    }
}
