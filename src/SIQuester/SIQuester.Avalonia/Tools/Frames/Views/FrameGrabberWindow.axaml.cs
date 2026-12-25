using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using SIPackages;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Films;
using SIQuester.Mac.Tools.Frames.Sources;
using SIQuester.Mac.Tools.Wizards.Views;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;
using System.Globalization;

namespace SIQuester.Mac.Tools.Frames.Views;

/// <summary>
/// Takes frames from films and creates questions from them.
/// </summary>
internal sealed partial class FrameGrabberWindow : ToolWindow
{
    private readonly FrameEngines _engines;

    private FrameGrabberViewModel? ViewModel => DataContext as FrameGrabberViewModel;

    /// <summary>
    /// Creates an engine which opens videos. Replaced in tests.
    /// </summary>
    internal static Func<FrameEngines, IFrameEngine> EngineFactory { get; set; } = engines => engines;

    /// <summary>
    /// Asks for files. Replaced in tests: system dialogs are not available there.
    /// </summary>
    internal Func<FilePickerOpenOptions, Task<IReadOnlyList<string>>> FilePicker { get; set; }

    public FrameGrabberWindow(FrameGrabberViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        FilePicker = PickFilesAsync;
        _engines = new FrameEngines(webView, () => viewModel.Options.Settings);

        openButton.Click += (_, _) => OpenFiles();
        welcomeButton.Click += (_, _) => OpenFiles();
        previousFilmButton.Click += (_, _) => viewModel.GoTo(-1);
        nextFilmButton.Click += (_, _) => viewModel.GoTo(1);
        stopButton.Click += (_, _) => viewModel.Queue.Stop();
        continueButton.Click += (_, _) => _ = viewModel.Queue.StartAsync();
        addButton.Click += (_, _) => Add();
        findFilmButton.Click += (_, _) => Execute(FindFilmAsync);
        undoButton.Click += (_, _) => viewModel.LastOperation.Undo();
        nextFileButton.Click += (_, _) => viewModel.GoTo(1);
        optionsView.FfmpegRequested += SelectFfmpeg;
        optionsButton.Flyout!.Opened += (_, _) => viewModel.Options.UpdateFfmpeg();

        webView.Activated += TakeFocus;
        FileDropBehavior.Attach(dropArea, paths => DropFiles(paths, null));
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ViewModel?.Start(EngineFactory(_engines));
        TakeFocus();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        ViewModel?.Stop();
        _engines.Dispose();
        webView.Close();
        DataContext = null; // The view model lives longer than the window. Its subscribers would keep every closed window in memory
    }

    protected override void FocusContent() => TakeFocus();

    /// <summary>
    /// Moves the focus from fields and the native view to the window, so its keys work.
    /// </summary>
    private void TakeFocus()
    {
        if (ViewModel?.IsList == true)
        {
            listView.FocusFilms();
        }
        else
        {
            dropArea.Focus();
        }
    }

    /// <summary>
    /// Adds other titles of the film to its answers.
    /// </summary>
    private async Task FindFilmAsync()
    {
        if (ViewModel is not { CurrentFilm: { } film } viewModel)
        {
            return;
        }

        var (title, year) = FilmAnswers.GetQuery(film.Answers);
        year ??= FilmTitle.GetYear(film.FileName) is { } fileYear && !title.Contains(fileYear.ToString(CultureInfo.InvariantCulture)) ? fileYear : null;
        var query = title.Length > 0 && year != null ? $"{title} ({year})" : title;

        if (await FilmSearchWindow.AskAsync(this, film.Answers, viewModel.Document?.Package.Model.Language, query) is { } answers)
        {
            film.SetAnswers(answers);
        }
    }

    /// <summary>
    /// Executes an operation started by the user.
    /// </summary>
    private static async void Execute(Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (OperationCanceledException)
        {
            // The window has been closed
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    #region Files

    private async Task<IReadOnlyList<string>> PickFilesAsync(FilePickerOpenOptions options)
    {
        if (ViewModel?.Options.Folder is { } folder && Directory.Exists(folder))
        {
            options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(folder);
        }

        return [.. (await StorageProvider.SelectFilesAsync(options)).Select(file => file.TryGetLocalPath()).OfType<string>()];
    }

    private void OpenFiles() => Execute(async () =>
    {
        var files = await FilePicker(new FilePickerOpenOptions
        {
            Title = Loc.T("Выберите фильмы", "Select films"),
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType(Loc.T("Видео", "Video")) { Patterns = [.. VideoFormats.Extensions.Select(extension => $"*{extension}")] },
                WizardDialogs.AllFiles
            ]
        });

        await OpenAsync(files);
    });

    private async Task OpenAsync(IReadOnlyList<string> files)
    {
        if (files.Count > 0 && ViewModel is { } viewModel)
        {
            var opening = viewModel.OpenAsync(files);
            await Task.WhenAny(opening, Task.Delay(TimeSpan.FromMilliseconds(300))); // Films are in the list, their frames will be taken later
            TakeFocus();
            await opening;
        }
    }

    /// <summary>
    /// Accepts files dropped from Finder: videos and folders are films, pictures are posters.
    /// </summary>
    /// <param name="paths">Files.</param>
    /// <param name="film">Film whose poster is under the pointer.</param>
    public void DropFiles(IReadOnlyList<string> paths, FilmViewModel? film)
    {
        var pictures = paths.Where(path => MediaFiles.GetStorageName(path) == CollectionNames.ImagesStorageName).ToArray();

        if (pictures.Length > 0)
        {
            ViewModel?.SetPosters(pictures, film);
        }

        if (paths.Except(pictures).ToArray() is { Length: > 0 } films)
        {
            Execute(() => OpenAsync(films));
        }
    }

    /// <summary>
    /// Asks for a poster of the film.
    /// </summary>
    public void SelectPoster(FilmViewModel film) => Execute(async () =>
    {
        var files = await FilePicker(new FilePickerOpenOptions
        {
            Title = Loc.T("Выберите постер", "Select a poster"),
            FileTypeFilter = [WizardDialogs.CreateMediaFilter(SIPackages.Core.ContentTypes.Image)]
        });

        if (files.Count > 0)
        {
            film.Poster = files[0];
        }
    });

    /// <summary>
    /// Asks where ffmpeg is installed.
    /// </summary>
    public void SelectFfmpeg() => Execute(async () =>
    {
        var files = await FilePicker(new FilePickerOpenOptions { Title = Loc.T("Выберите программу ffmpeg", "Select the ffmpeg program") });

        if (files.Count > 0 && ViewModel is { } viewModel && viewModel.Options.SetFfmpeg(files[0]))
        {
            viewModel.Retry();
        }
    });

    /// <summary>
    /// Opens videos in the browser of the user.
    /// </summary>
    public void UseBrowser()
    {
        webView.IsExternal = true;
        _engines.Restart();
        ViewModel?.Retry();
    }

    #endregion

    #region Clipboard

    public void CopyText(string text) => Execute(() => Clipboard?.SetTextAsync(text) ?? Task.CompletedTask);

    /// <summary>
    /// Sets titles from the copied list.
    /// </summary>
    public void PasteTitles() => Execute(async () => ViewModel?.SetTitles(Clipboard == null ? "" : await Clipboard.TryGetTextAsync() ?? ""));

    /// <summary>
    /// Uses a copied picture or a picture file as a poster of the current film.
    /// </summary>
    /// <param name="isTextAllowed">Can a copied text be a list of titles. Otherwise, it is being pasted to a field.</param>
    private async Task PasteAsync(bool isTextAllowed)
    {
        if (Clipboard is not { } clipboard || ViewModel is not { CurrentFilm: { } film } viewModel)
        {
            return;
        }

        var files = (await clipboard.TryGetFilesAsync())?.Select(file => file.TryGetLocalPath()).OfType<string>().ToArray() ?? [];

        if (files.Length > 0)
        {
            DropFiles(files, film);
            return;
        }

        using var picture = await clipboard.TryGetBitmapAsync();

        if (picture != null)
        {
            var path = viewModel.CreatePicturePath();
            picture.Save(path, PngBitmapEncoderOptions.Default);
            film.Poster = path;
        }
        else if (isTextAllowed && viewModel.IsList && await clipboard.TryGetTextAsync() is { Length: > 0 } text)
        {
            viewModel.SetTitles(text);
        }
    }

    #endregion

    private void Add() => Execute(async () =>
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.AddAsync();
            TakeFocus();
        }
    });

    #region Keyboard

    private bool IsTyping => FocusManager?.GetFocusedElement() is TextBox;

    /// <summary>
    /// Leaves the field after Enter or Escape, so keys control the film again.
    /// </summary>
    /// <returns>Has the key been processed.</returns>
    private bool FinishTyping(KeyEventArgs e)
    {
        var field = FocusManager?.GetFocusedElement();

        var isFinished = (e.Key, e.KeyModifiers) switch
        {
            // The field itself reverts a number which has been typed by mistake
            (Key.Escape, KeyModifiers.None) => field is not NumberBox box || box.Text == box.Value.ToString(CultureInfo.InvariantCulture),

            // In the list of films Enter goes to the next title
            (Key.Enter, KeyModifiers.None) => field is NumberBox || field == answers,
            _ => false
        };

        if (isFinished)
        {
            TakeFocus();
        }

        return isFinished;
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } viewModel || IsPopupOpened)
        {
            return;
        }

        if (ProcessCommand(viewModel, e))
        {
            e.Handled = true;
        }
        else if (IsTyping)
        {
            e.Handled = FinishTyping(e);
        }
        else if (viewModel.IsDetail ? filmView.ProcessKey(e) : viewModel.IsList && listView.ProcessKey(e))
        {
            e.Handled = true;
        }
        else if (e is { Key: Key.Escape, KeyModifiers: KeyModifiers.None })
        {
            e.Handled = true;

            // One film returns to the list, the list closes the window
            if (viewModel is { IsList: false, HasSeveralFilms: true })
            {
                viewModel.IsList = true;
                TakeFocus();
            }
            else
            {
                Close();
            }
        }
    }

    /// <summary>
    /// Drop-down lists and flyouts process keys themselves.
    /// </summary>
    private bool IsPopupOpened => optionsButton.Flyout is { IsOpen: true } || target.structureButton.Flyout is { IsOpen: true } || FocusManager?.GetFocusedElement() is ComboBox { IsDropDownOpen: true } or ComboBoxItem;

    /// <summary>
    /// Processes shortcuts with Cmd. The menu bar belongs to the main window, so standard shortcuts are processed here too.
    /// </summary>
    private bool ProcessCommand(FrameGrabberViewModel viewModel, KeyEventArgs e)
    {
        if (!e.KeyModifiers.IsCommand())
        {
            return false;
        }

        // The typed number must be used by the command, except the ones which edit the text itself
        if (e.Key is not (Key.A or Key.C or Key.V or Key.X or Key.Z or Key.Back) && FocusManager?.GetFocusedElement() is ICommitEditor editor)
        {
            editor.Commit();
        }

        switch (e.Key)
        {
            case Key.Enter:
                Add();
                return true;

            case Key.O:
                OpenFiles();
                return true;

            case Key.S:
                EditCommands.Execute(viewModel.Document?.Save);
                return true;

            case Key.W:
                Close();
                return true;

            case Key.L when viewModel.HasSeveralFilms:
                viewModel.IsList = !viewModel.IsList;
                TakeFocus();
                return true;

            case Key.R when viewModel.CurrentFilm is { } film:
                viewModel.SelectAgain(film);
                return true;

            case Key.OemCloseBrackets:
                viewModel.GoTo(1);
                return true;

            case Key.OemOpenBrackets:
                viewModel.GoTo(-1);
                return true;

            case Key.V:
                var isTextAllowed = !IsTyping; // A text is pasted by the field itself, but it cannot paste a picture
                Execute(() => PasteAsync(isTextAllowed));
                return isTextAllowed;

            case Key.Z when !IsTyping:
                return viewModel.Undo();

            case Key.Back when !IsTyping && viewModel.CurrentFilm is { } film:
                if (viewModel.IsList)
                {
                    viewModel.Remove(film);
                    TakeFocus();
                }
                else
                {
                    film.Clear();
                }

                return true;

            default:
                return false;
        }
    }

    #endregion
}
