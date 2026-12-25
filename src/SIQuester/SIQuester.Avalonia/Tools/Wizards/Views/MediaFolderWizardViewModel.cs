using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Frames.Sources;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.ViewModel.PlatformSpecific;
using Utils.Commands;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Creates a package from a folder with pictures, sound or video and a list of answers.
/// </summary>
internal sealed class MediaFolderWizardViewModel : WizardViewModel
{
    private static readonly string[] TextExtensions = ["csv", "tsv", "txt"];

    /// <summary>
    /// A longer video is a film, not a fragment for a question.
    /// </summary>
    private const long MinFilmLength = 200L * 1024 * 1024;

    private MediaGroupingViewModel _grouping = new();
    private MediaAnswersViewModel _answers = new();
    private MediaDisplayViewModel _display = new();
    private IReadOnlyList<string> _paths = [];
    private MediaScanResult _source = MediaScanResult.Empty;
    private string _sourceName = "";
    private string _sourceInfo = "";

    public override string Header => Loc.T("Пакет из папки с медиа", "Package from media folder");

    /// <inheritdoc />
    public override bool HasUnfinishedWork => HasFiles || Answers.Text.Length > 0;

    #region Files

    /// <summary>
    /// Selected folder or files.
    /// </summary>
    public string SourceName
    {
        get => _sourceName;
        private set => Set(ref _sourceName, value);
    }

    /// <summary>
    /// Number and size of found files.
    /// </summary>
    public string SourceInfo
    {
        get => _sourceInfo;
        private set => Set(ref _sourceInfo, value);
    }

    public bool HasFiles => _source.Files.Count > 0;

    /// <summary>
    /// Files are found but cannot be divided into questions in the selected way.
    /// </summary>
    public bool HasNoQuestions => HasFiles && Draft.Rounds.Count == 0;

    public SimpleCommand SelectFolder { get; }

    public SimpleCommand SelectFiles { get; }

    /// <summary>
    /// Division of files into questions.
    /// </summary>
    public MediaGroupingViewModel Grouping
    {
        get => _grouping;
        private set => SetGroup(ref _grouping, value);
    }

    /// <summary>
    /// Excludes the selected file.
    /// </summary>
    public SimpleCommand ExcludeFile { get; }

    /// <summary>
    /// Moves the selected file to the previous question.
    /// </summary>
    public SimpleCommand MoveBack { get; }

    /// <summary>
    /// Moves the selected file to the next question.
    /// </summary>
    public SimpleCommand MoveForward { get; }

    public string MoveBackHint => $"{Loc.T("Перенести в предыдущий вопрос", "Move to the previous question")} (⌥←){ShiftHint}";

    public string MoveForwardHint => $"{Loc.T("Перенести в следующий вопрос", "Move to the next question")} (⌥→){ShiftHint}";

    private string ShiftHint => Grouping.Result.Mode == GroupingMode.FixedCount
        ? Loc.T(".\nФайлы идут подряд, поэтому сдвинутся и все следующие вопросы", ".\nFiles go one after another, so all next questions are shifted too")
        : "";

    #endregion

    #region Answers and display

    public MediaAnswersViewModel Answers
    {
        get => _answers;
        private set => SetGroup(ref _answers, value);
    }

    public SimpleCommand PasteAnswers { get; }

    public SimpleCommand LoadAnswers { get; }

    public MediaDisplayViewModel Display
    {
        get => _display;
        private set => SetGroup(ref _display, value);
    }

    public SimpleCommand SelectSound { get; }

    public SimpleCommand RemoveSound { get; }

    #endregion

    #region Last state

    /// <summary>
    /// Returns everything that was entered in the last wizard.
    /// </summary>
    public SimpleCommand RestoreLast { get; }

    /// <summary>
    /// Can the last state be returned. The offer disappears when the user starts filling the wizard.
    /// </summary>
    public bool CanRestoreLast => MediaWizardState.Last != null && !HasFiles && Answers.Text.Length == 0;

    #endregion

    public MediaFolderWizardViewModel(WizardContext context) : base(context, false, true)
    {
        Attach(_grouping);
        Attach(_answers);
        Attach(_display);

        SelectFolder = CreateCommand(SelectFolderAsync);
        SelectFiles = CreateCommand(SelectFilesAsync);
        PasteAnswers = CreateCommand(PasteAsync);
        LoadAnswers = CreateCommand(SelectAnswersAsync);
        SelectSound = CreateCommand(SelectSoundAsync);
        RemoveSound = new SimpleCommand(_ => Display.Sound = null);
        RestoreLast = CreateCommand(RestoreLastAsync);

        ExcludeFile = new SimpleCommand(_ => CorrectSelected(file => Grouping.Exclude(file))) { CanBeExecuted = false };
        MoveBack = new SimpleCommand(_ => CorrectSelected(file => Grouping.Move(file, -1))) { CanBeExecuted = false };
        MoveForward = new SimpleCommand(_ => CorrectSelected(file => Grouping.Move(file, 1))) { CanBeExecuted = false };

        Preview.FrameDropped += (file, neighbour, isAfter) =>
        {
            Grouping.Place(file, neighbour, isAfter);
            ShowCorrection(file);
        };

        Preview.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PreviewViewModel.SelectedFrame))
            {
                UpdateCorrectionCommands();
            }
        };
    }

    #region Loading

    private async Task SelectFolderAsync()
    {
        if (await Dialogs.SelectFolderAsync(Loc.T("Выберите папку с картинками, звуком или видео", "Select a folder with pictures, sound or video")) is { } folder)
        {
            await LoadAsync([folder]);
        }
    }

    private async Task SelectFilesAsync()
    {
        var files = await Dialogs.SelectFilesAsync(
            Loc.T("Выберите файлы", "Select files"),
            true,
            WizardDialogs.CreateMediaFilter(ContentTypes.Image, ContentTypes.Audio, ContentTypes.Video),
            WizardDialogs.AllFiles);

        if (files.Count > 0)
        {
            await LoadAsync(files);
        }
    }

    /// <summary>
    /// Finds media files in folders. Replaces previously selected files.
    /// </summary>
    public async Task LoadAsync(IReadOnlyList<string> paths)
    {
        var source = MediaScanResult.Empty;

        var isFinished = await RunAsync(
            Loc.T("Поиск файлов…", "Searching for files…"),
            async cancellationToken => source = await Task.Run(() => MediaFolderScanner.Scan(paths, false, cancellationToken), cancellationToken));

        if (!isFinished)
        {
            return;
        }

        // The work of the user must not be lost because of a wrong file
        if (HasFiles && source.Files.Count == 0)
        {
            PlatformManager.Instance.Inform($"{Describe(source)}.\n\n{Loc.T("Загруженные раньше файлы остались на месте", "Previously loaded files are kept")}.", true);
            return;
        }

        // The same folder is read again when files have been added to it
        var isExtended = _paths.All(paths.Contains);

        if (!isExtended && (Grouping.HasMoves || Grouping.HasExcludedFiles) && !PlatformManager.Instance.Confirm(Loc.T(
            "Загрузить другие файлы? Вы исключали или переносили картинки, эти исправления пропадут.",
            "Load other files? You have excluded or moved pictures, these corrections will be lost.")))
        {
            return;
        }

        if (!isExtended)
        {
            Grouping.ClearCorrections();
        }

        (_paths, _source) = (paths, source);
        SourceName = WizardText.Paths(paths);
        SourceInfo = Describe(source);

        // The name of the folder is usually the name of the future package
        if (paths.Count == 1 && Directory.Exists(paths[0]) && source.Files.Count > 0)
        {
            Info.Suggest(Path.GetFileName(Path.TrimEndingDirectorySeparator(paths[0])));
        }

        OnPropertyChanged(nameof(HasFiles));
        UpdateNow();
        Answers.SuggestNames(Grouping.Result.Groups);
        UpdateNow();
    }

    /// <summary>
    /// Describes found files or explains why nothing is found.
    /// </summary>
    private static string Describe(MediaScanResult source) => source switch
    {
        { Files.Count: > 0 } => $"{WizardText.Files(source.Files.Count)}, {FileSize.Format(source.Files.Sum(file => file.Length))}",
        { NotDownloaded.Count: > 0 } => Loc.T("Файлы ещё не загружены из iCloud. Загрузите их в Finder и выберите папку ещё раз", "Files are not downloaded from iCloud yet. Download them in Finder and select the folder again"),
        _ when source.Skipped.Any(VideoFormats.IsVideo) => $"{Loc.T("Фильмы в таком формате в пакет не добавляются", "Films of this format cannot be added to a package")}. {FramesAdvice}",
        _ => Loc.T("Здесь нет картинок, звука или видео", "There are no pictures, sound or video here"),
    };

    private static string FramesAdvice => Loc.T(
        "Чтобы взять кадры из фильмов, откройте или создайте пакет и выберите «Инструменты → Кадры из видео»",
        "To take frames from films, open or create a package and select \"Tools → Frames from video\"");

    /// <summary>
    /// Accepts dropped or copied files: a text file is a list of answers, anything else is media.
    /// </summary>
    /// <remarks>
    /// Separate files are added to the loaded ones: usually it is a frame which has been forgotten. A folder replaces them.
    /// </remarks>
    public async Task DropAsync(IReadOnlyList<string> paths)
    {
        var documents = paths.Where(TableFile.IsDocument).ToArray();
        var texts = paths.Where(IsText).ToArray();
        var media = paths.Except(documents).Except(texts).ToArray();

        if (documents.Length > 0)
        {
            RefuseDocument();
        }

        if (texts.Length > 0)
        {
            await LoadAnswersAsync(texts[0]);
        }

        if (media.Length > 0)
        {
            await LoadAsync(HasFiles && !media.Any(Directory.Exists) ? [.. _paths.Union(media)] : media);
        }
    }

    private static void RefuseDocument() => PlatformManager.Instance.Inform(Loc.T(
        "Документы Word, Pages, Excel и Numbers напрямую не читаются. Скопируйте в документе список ответов и нажмите «Вставить».",
        "Documents of Word, Pages, Excel and Numbers cannot be read directly. Copy the list of answers from the document and press \"Paste\"."), true);

    private static bool IsText(string path) => TextExtensions.Contains(Path.GetExtension(path).TrimStart('.').ToLowerInvariant());

    /// <inheritdoc />
    /// <remarks>
    /// A copied list replaces the previous one.
    /// </remarks>
    public override async Task PasteAsync()
    {
        if (await GetPastedTextAsync() is { Length: > 0 } text)
        {
            Answers.SetList(text);
            UpdateNow();
        }
    }

    /// <summary>
    /// Gets copied answers. If files have been copied, loads them and returns null.
    /// </summary>
    public async Task<string?> GetPastedTextAsync()
    {
        if (await Dialogs.GetClipboardFilesAsync() is { Count: > 0 } files)
        {
            await DropAsync(files);
            return null;
        }

        return await Dialogs.GetClipboardTextAsync() is { } text ? MediaAnswersViewModel.Prepare(text) : null;
    }

    private async Task SelectAnswersAsync()
    {
        var files = await Dialogs.SelectFilesAsync(Loc.T("Выберите список ответов", "Select a list of answers"), false, WizardDialogs.TextFilter, WizardDialogs.AllFiles);

        if (files.Count == 0)
        {
            return;
        }

        if (TableFile.IsDocument(files[0]))
        {
            RefuseDocument();
            return;
        }

        await LoadAnswersAsync(files[0]);
    }

    private async Task LoadAnswersAsync(string path)
    {
        await Answers.LoadAsync(path);
        UpdateNow();
    }

    private async Task SelectSoundAsync()
    {
        var files = await Dialogs.SelectFilesAsync(Loc.T("Выберите фоновую музыку", "Select background music"), false, WizardDialogs.CreateMediaFilter(ContentTypes.Audio));

        if (files.Count > 0 && MediaFormats.TryGetContentType(files[0]) == ContentTypes.Audio)
        {
            Display.Sound = new MediaFile(files[0], ContentTypes.Audio, new FileInfo(files[0]).Length);
        }
    }

    #endregion

    #region Corrections

    private void UpdateCorrectionCommands()
    {
        var file = Preview.SelectedFrame?.File;

        ExcludeFile.CanBeExecuted = file != null && Grouping.Result.Groups.Any(group => group.Files.Contains(file) || group.Poster == file);
        MoveBack.CanBeExecuted = file != null && Grouping.CanMove(file, -1);
        MoveForward.CanBeExecuted = file != null && Grouping.CanMove(file, 1);
        OnPropertyChanged(nameof(MoveBackHint));
        OnPropertyChanged(nameof(MoveForwardHint));
    }

    private void CorrectSelected(Action<MediaFile> correct)
    {
        if (Preview.SelectedFrame?.File is { } file)
        {
            correct(file);
            ShowCorrection(file);
        }
    }

    private void ShowCorrection(MediaFile file)
    {
        UpdateNow();
        Preview.ShowFile(file);
    }

    #endregion

    #region Draft

    protected override PackageDraft CreateDraft()
    {
        var answers = Answers.Read();
        var groups = Grouping.Divide(_source.Files, Answers.UseNames ? 0 : Answers.ExpectedCount).Groups;

        Structure.SetSource(
            groups.Any(group => group.ThemeFolder != null) || answers.Lines.Any(line => line.Theme != null),
            groups.Any(group => group.RoundFolder != null) || answers.Lines.Any(line => line.Round != null));

        Answers.Compare(answers, groups);
        return MediaPackagePlanner.Build(groups, answers, CreateOptions(), GetSourceProblems(answers));
    }

    protected override void OnDraftUpdated()
    {
        UpdateCorrectionCommands();
        OnPropertyChanged(nameof(HasNoQuestions));
        OnPropertyChanged(nameof(CanRestoreLast));
    }

    private MediaPackageOptions CreateOptions() => Display.Apply(new MediaPackageOptions
    {
        Structure = Target.Adjust(Structure.CreateOptions()),
        UseNamesAsAnswers = Answers.UseNames,
        Matching = Answers.MatchingValue,
        CreateWithoutFiles = Answers.CreateWithoutFiles,
        MissingFilesText = Answers.MissingFilesText,
        ReverseFrames = Grouping.ReverseFrames,
        HasQualityControl = IsQualityRequired,
        ReducePictures = Pictures.IsEnabled,
        ExistingLength = Target.ExistingLength,
    });

    private List<WizardProblem> GetSourceProblems(AnswerList answers)
    {
        var result = new List<WizardProblem>();

        if (answers.SkippedLines.Count > 0)
        {
            var lines = WizardText.Join(answers.SkippedLines.Select(line => $"«{line}»").ToArray(), 4);

            result.Add(new WizardProblem(
                ProblemSeverity.Information,
                Loc.T($"В списке ответов пропущены строки без номера: {lines}", $"Lines without a number are skipped in the list of answers: {lines}")));
        }

        if (_source.Skipped.Count > 0)
        {
            result.Add(new WizardProblem(
                ProblemSeverity.Information,
                Loc.T($"Пропущено, формат не поддерживается: {WizardText.Join(_source.Skipped, 4)}", $"Skipped, the format is not supported: {WizardText.Join(_source.Skipped, 4)}")));
        }

        if (_source.NotDownloaded.Count > 0)
        {
            var names = WizardText.Join(_source.NotDownloaded, 4);

            result.Add(new WizardProblem(
                ProblemSeverity.Warning,
                Loc.T(
                    $"Не загружены из iCloud: {WizardText.Files(_source.NotDownloaded.Count)}: {names}. Загрузите их в Finder и выберите папку ещё раз",
                    $"Are not downloaded from iCloud: {WizardText.Files(_source.NotDownloaded.Count)}: {names}. Download them in Finder and select the folder again")));
        }

        if (_source.Files.Any(file => file.ContentType == ContentTypes.Video && file.Length > MinFilmLength))
        {
            result.Add(new WizardProblem(ProblemSeverity.Information, FramesAdvice));
        }

        if (_source.IsLimited)
        {
            result.Add(new WizardProblem(
                ProblemSeverity.Warning,
                Loc.T($"Файлов слишком много: взяты первые {MediaFolderScanner.MaxFileCount}", $"Too many files: only the first {MediaFolderScanner.MaxFileCount} are taken")));
        }

        if (Grouping.Result.Unused.Count > 0)
        {
            var names = WizardText.Join(Grouping.Result.Unused.Select(file => file.Name).ToArray(), 4);
            result.Add(new WizardProblem(ProblemSeverity.Warning, Loc.T($"Лежат вне папок с вопросами и не использованы: {names}", $"Are outside of question folders and not used: {names}")));
        }

        return result;
    }

    #endregion

    #region Last state

    private async Task RestoreLastAsync()
    {
        if (MediaWizardState.Last is not { } state)
        {
            return;
        }

        MediaWizardState.Last = null; // Two wizards must not use the same objects
        _paths = state.Paths;
        (Grouping, Answers, Display) = (state.Grouping, state.Answers, state.Display);
        (Structure, Info, Pictures) = (state.Structure, state.Info, state.Pictures);

        if (state.Paths.Count > 0)
        {
            await LoadAsync(state.Paths);
        }
        else
        {
            UpdateNow();
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        // An empty wizard must not replace useful data
        if (HasUnfinishedWork)
        {
            MediaWizardState.Last = new MediaWizardState(_paths, Grouping, Answers, Display, Structure, Info, Pictures);
        }
    }

    #endregion
}
