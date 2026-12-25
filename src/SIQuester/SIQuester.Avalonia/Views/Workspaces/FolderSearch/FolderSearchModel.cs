using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using System.Collections.ObjectModel;

namespace SIQuester.Mac.Views.Workspaces.FolderSearch;

/// <summary>
/// Searches for a text in packages of a folder. The search starts by itself when the text or the folder is changed.
/// </summary>
/// <remarks>
/// The folder is stored by the view model of the original editor. Its own search is not used: it cannot be stopped,
/// fails on folders without access and does not tell where the text has been found.
/// </remarks>
public sealed class FolderSearchModel : ModelViewBase
{
    /// <summary>
    /// Maximum number of found texts. A shorter text gives too many matches to be useful.
    /// </summary>
    internal const int MaximumResultCount = 1000;

    /// <summary>
    /// The search waits until the user stops typing.
    /// </summary>
    private static readonly TimeSpan TypingDelay = TimeSpan.FromMilliseconds(350);

    private readonly MainViewModel _main;
    private CancellationTokenSource? _searching;
    private string _text = "";
    private bool _isSearching;
    private bool _isCounting;
    private double _progress;
    private string _status = "";
    private string? _unreadableFiles;

    internal FolderSearchModel(SearchFolderViewModel source, MainViewModel main)
    {
        Source = source;
        _main = main;

        // The folder of the last package is a better start than an empty field
        if (source.FolderPath.Length == 0 && main.Settings.History.Files.Count > 0)
        {
            source.FolderPath = Path.GetDirectoryName(main.Settings.History.Files[0]) ?? "";
        }

        ShowHint();
    }

    /// <summary>
    /// View model of the original page.
    /// </summary>
    public SearchFolderViewModel Source { get; }

    public string FolderPath
    {
        get => Source.FolderPath;
        set
        {
            if (Source.FolderPath != value)
            {
                Source.FolderPath = value;
                OnPropertyChanged();
                Restart();
            }
        }
    }

    public bool SearchSubfolders
    {
        get => Source.SubfoldersSearch;
        set
        {
            if (Source.SubfoldersSearch != value)
            {
                Source.SubfoldersSearch = value;
                OnPropertyChanged();
                Restart();
            }
        }
    }

    /// <summary>
    /// Text to search.
    /// </summary>
    public string Text
    {
        get => _text;
        set
        {
            if (_text != value)
            {
                _text = value;
                OnPropertyChanged();
                Restart();
            }
        }
    }

    public ObservableCollection<FoundText> Results { get; } = [];

    public bool IsSearching
    {
        get => _isSearching;
        private set
        {
            if (_isSearching != value)
            {
                _isSearching = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Is the number of packages still unknown.
    /// </summary>
    public bool IsCounting
    {
        get => _isCounting;
        private set
        {
            if (_isCounting != value)
            {
                _isCounting = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Search progress in percents.
    /// </summary>
    public double Progress
    {
        get => _progress;
        private set
        {
            _progress = value;
            OnPropertyChanged();
        }
    }

    public string Status
    {
        get => _status;
        private set
        {
            _status = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Files which cannot be read.
    /// </summary>
    public string? UnreadableFiles
    {
        get => _unreadableFiles;
        private set
        {
            _unreadableFiles = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Asks the user for a folder.
    /// </summary>
    public void SelectFolder()
    {
        Source.SelectFolderPath.Execute(null);
        OnPropertyChanged(nameof(FolderPath));
        Restart();
    }

    /// <summary>
    /// Stops the search. Found texts stay in the list.
    /// </summary>
    public void Stop()
    {
        if (IsSearching)
        {
            Cancel();
            Status = $"{Loc.T("Поиск остановлен", "The search is stopped")}. {FormatFound()}";
        }
    }

    private void Cancel()
    {
        _searching?.Cancel();
        _searching = null;
        IsSearching = IsCounting = false;
    }

    /// <summary>
    /// Starts the search again.
    /// </summary>
    public async void Restart()
    {
        Cancel();
        Results.Clear();
        UnreadableFiles = null;
        Progress = 0;

        var folder = ExpandHome(FolderPath.Trim());
        var text = _text.Trim();

        if (text.Length == 0 || !Directory.Exists(folder))
        {
            ShowHint();
            return;
        }

        var cancellation = _searching = new CancellationTokenSource();

        try
        {
            await SearchAsync(folder, text, cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            // Another search has been started, or the user has stopped this one
        }
        catch (UnauthorizedAccessException)
        {
            Status = Loc.T(
                "Нет доступа к этой папке. Разрешите его в Системных настройках: Конфиденциальность и безопасность → Файлы и папки",
                "Access to this folder is denied. Allow it in System Settings: Privacy & Security → Files and Folders");
        }
        catch (Exception exc)
        {
            FileLog.Write("Warning", nameof(FolderSearchModel), exc.ToString());
            Status = $"{Loc.T("Не удалось выполнить поиск", "The search has failed")}: {exc.GetDescription()}";
        }
        finally
        {
            if (_searching == cancellation)
            {
                _searching = null;
                IsSearching = IsCounting = false;
            }

            cancellation.Dispose();
        }
    }

    private async Task SearchAsync(string folder, string text, CancellationToken cancellationToken)
    {
        Status = Loc.T("Поиск пакетов…", "Looking for packages…");
        IsSearching = IsCounting = true;
        await Task.Delay(TypingDelay, cancellationToken);

        var searchSubfolders = SearchSubfolders;
        var files = await Task.Run(() => PackageSearch.FindPackages(folder, searchSubfolders, cancellationToken), cancellationToken);
        var unreadable = new List<string>();
        IsCounting = false;

        for (var i = 0; i < files.Count && Results.Count < MaximumResultCount; i++)
        {
            Status = $"{Loc.T("Просмотрено", "Checked")} {i} {Loc.T("из", "of")} {files.Count}. {FormatFound()}";

            try
            {
                var path = files[i];
                var found = await Task.Run(() => PackageSearch.Search(path, text, cancellationToken), cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                foreach (var item in found.Take(MaximumResultCount - Results.Count))
                {
                    Results.Add(item);
                }
            }
            catch (Exception exc) when (exc is not OperationCanceledException)
            {
                FileLog.Write("Warning", nameof(FolderSearchModel), $"{files[i]}: {exc.Message}");
                unreadable.Add(files[i]);
            }

            cancellationToken.ThrowIfCancellationRequested();
            Progress = 100.0 * (i + 1) / files.Count;
        }

        UnreadableFiles = unreadable.Count > 0 ? string.Join(Environment.NewLine, unreadable) : null;
        Status = FormatResult(files.Count, unreadable.Count);
    }

    private string FormatFound() => $"{Loc.T("Найдено", "Found")}: {CountText.Matches(Results.Count)}";

    private string FormatResult(int fileCount, int unreadableCount)
    {
        if (fileCount == 0)
        {
            return Loc.T("В этой папке нет пакетов (*.siq)", "There are no packages (*.siq) in this folder");
        }

        var result = Results.Count switch
        {
            0 => $"{Loc.T("Ничего не найдено. Просмотрено", "Nothing is found. Checked")}: {CountText.Packages(fileCount)}",
            >= MaximumResultCount => Loc.T(
                $"Показаны первые {MaximumResultCount} совпадений. Уточните текст",
                $"The first {MaximumResultCount} matches are shown. Make the text more specific"),
            _ => $"{FormatFound()} ({CountText.Packages(Results.Select(item => item.Path).Distinct().Count())} {Loc.T("из", "of")} {fileCount})"
        };

        return unreadableCount == 0 ? result : $"{result}. {Loc.T("Не удалось прочитать файлов", "Files which cannot be read")}: {unreadableCount}";
    }

    private void ShowHint()
    {
        var folder = ExpandHome(FolderPath.Trim());

        Status = folder.Length == 0
            ? Loc.T("Выберите папку с пакетами", "Select a folder with packages")
            : !Directory.Exists(folder)
                ? Loc.T("Папка не найдена", "The folder is not found")
                : Loc.T(
                    "Введите текст: он ищется в названиях, вопросах, ответах, комментариях, авторах и источниках",
                    "Enter a text: it is searched in names, questions, answers, comments, authors and sources");
    }

    /// <summary>
    /// Mac users often write the home folder as "~".
    /// </summary>
    private static string ExpandHome(string path) => path == "~" || path.StartsWith("~/", StringComparison.Ordinal)
        ? Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[1..])
        : path;

    /// <summary>
    /// Opens the package and shows the found text.
    /// </summary>
    public async Task OpenAsync(FoundText item)
    {
        var text = _text.Trim();
        var document = await _main.OpenFileAsync(item.Path);

        if (document == null)
        {
            return;
        }

        document.SearchText = text;

        // The document looks for the text itself and shows the first match. The selected one is activated after that
        if (GetNode(document, item) is { } node && await WaitForSearchAsync(document, text) && document.SearchResults is { } found)
        {
            var index = found.Results.IndexOf(node);

            if (index > -1 && index != found.Index)
            {
                found.Index = index;
                document.Navigate.Execute(node);
            }
        }
    }

    private static IItemViewModel? GetNode(QDocument document, FoundText item)
    {
        if (item.Round == null)
        {
            return document.Package;
        }

        var round = document.Package.Rounds.ElementAtOrDefault(item.Round.Value);
        var theme = item.Theme == null ? null : round?.Themes.ElementAtOrDefault(item.Theme.Value);

        return item.Theme == null ? round : item.Question == null ? theme : theme?.Questions.ElementAtOrDefault(item.Question.Value);
    }

    private static async Task<bool> WaitForSearchAsync(QDocument document, string text)
    {
        const int MaximumAttemptCount = 100;

        for (var i = 0; i < MaximumAttemptCount && !document.SearchFailed; i++)
        {
            if (document.SearchResults is { Results.Count: > 0 } found && found.Query == text && document.ActiveNode == found.Results[found.Index])
            {
                return true;
            }

            await Task.Delay(30);
        }

        return false;
    }

    protected override void Dispose(bool disposing)
    {
        Cancel();
        base.Dispose(disposing);
    }
}
