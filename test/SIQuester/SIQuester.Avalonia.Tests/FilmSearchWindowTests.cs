using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Films;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Window which finds a film and writes its titles to right answers.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FilmSearchWindowTests
{
    private static FakeFilmDirectory Directory => (FakeFilmDirectory)FilmSearchWindow.Directory;

    private static async Task<(AppHost Host, TestUser User, QuestionViewModel Question)> StartAsync(string answer = "Муха", string? language = null)
    {
        var path = TestPackages.CreateSimple(1, 1, 3);

        using (var document = SIDocument.Load(File.Open(path, FileMode.Open, FileAccess.ReadWrite), false))
        {
            document.Package.Rounds[0].Themes[0].Questions[0].Right[0] = answer;
            document.Save();
        }

        var host = await AppHost.StartAsync(path, language: language);
        var question = host.Document.Package.Rounds[0].Themes[0].Questions[0];
        host.Document.Navigate.Execute(question);
        question.IsExpanded = true;
        await host.LayoutAsync(150);
        return (host, new TestUser(host), question);
    }

    /// <summary>
    /// Opens the window from the menu and waits for films.
    /// </summary>
    private static async Task<(FilmSearchWindow Window, FilmSearchViewModel ViewModel)> OpenAsync(AppHost host, TestUser user)
    {
        await user.PressAsync(Key.L, command: true);
        var window = host.Window.OwnedWindows.OfType<FilmSearchWindow>().Single();
        var viewModel = (FilmSearchViewModel)window.DataContext!;
        await host.WaitAsync(() => !viewModel.IsSearching);
        await host.LayoutAsync(150);
        return (window, viewModel);
    }

    private static string Describe(FilmSearchViewModel viewModel) => string.Join('|', viewModel.Answers.Select(answer => (answer.IsChecked ? "" : "-") + answer.Text));

    /// <summary>
    /// The shortest way: open the window and press Enter.
    /// </summary>
    [AvaloniaTest]
    public async Task Titles_AreAdded_ByTwoKeys()
    {
        var (host, user, question) = await StartAsync("муха");
        using var _ = host;
        var (window, viewModel) = await OpenAsync(host, user);

        Assert.That(Directory.Requests, Is.EqualTo(new[] { ("муха", (int?)null, "ru") }));
        Assert.That(viewModel.Films.Select(film => film.ToString()), Is.EqualTo(new[] { "Муха, 1986, The Fly · фильм Дэвида Кроненберга", "Муха, 1958, The Fly · фильм Курта Ньюманна" }));
        Assert.That(Describe(viewModel), Is.EqualTo("Муха (1986)|Муха|The Fly"), "There is another known film with the same title");
        await host.ScreenshotAsync("film-search", window);

        await user.PressAsync(Key.Enter);
        Assert.That(host.Window.OwnedWindows, Is.Empty);
        Assert.That(question.Right, Is.EqualTo(new[] { "Муха (1986)", "Муха", "The Fly" }));

        await user.PressAsync(Key.Z, command: true);
        Assert.That(question.Right, Is.EqualTo(new[] { "муха" }), "All answers are one step");
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);
        await user.PressAsync(Key.Z, command: true, shift: true);
        Assert.That(question.Right, Has.Count.EqualTo(3));
        Assert.That(host.Messages, Is.Empty);
    }

    [AvaloniaTest]
    public async Task AnotherFilm_IsSelected_ByArrow()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        var (_, viewModel) = await OpenAsync(host, user);
        await user.PressAsync(Key.Down);
        Assert.That(Describe(viewModel), Is.EqualTo("Муха (1958)|Муха|The Fly"));

        await user.PressAsync(Key.Enter);
        Assert.That(question.Right, Is.EqualTo(new[] { "Муха (1958)", "Муха", "The Fly" }));
    }

    /// <summary>
    /// The button near the answer uses the text which has not been written yet.
    /// </summary>
    [AvaloniaTest]
    public async Task Button_UsesTypedText([Values] ViewMode view)
    {
        var (host, user, question) = await StartAsync("Рио");
        using var _ = host;
        AppSettings.Default.View = view;
        await host.LayoutAsync(300);

        if (view == ViewMode.Flat)
        {
            await user.PressAsync(Key.Enter); // Opens the panel
        }

        var editor = host.Window.FindDescendant<AnswersView>(item => item.DataContext == question && item.IsEffectivelyVisible)!;
        var box = editor.Editor!.GetVisualDescendants().OfType<TextBox>().Single();
        await user.ClickAsync(box);
        box.SelectAll();
        await user.TypeAsync("Мой сосед Тоторо");
        Assert.That(question.Right, Is.EqualTo(new[] { "Рио" }), "The text is still being typed");

        await host.ScreenshotAsync($"film-button-{view}");
        await user.ClickAsync(editor.FilmButton!);
        var window = host.Window.OwnedWindows.OfType<FilmSearchWindow>().Single();
        var viewModel = (FilmSearchViewModel)window.DataContext!;
        await host.WaitAsync(() => viewModel.Films.Count > 0);
        await host.LayoutAsync(100);
        Assert.That(Describe(viewModel), Is.EqualTo("Мой сосед Тоторо|My Neighbor Totoro|-Наш сосед Тоторо|-Тоторо 3D"), "The year is not necessary");

        await user.ClickAsync("Наш сосед Тоторо");
        await user.ClickAsync("Записать ответы");
        Assert.That(question.Right, Is.EqualTo(new[] { "Мой сосед Тоторо", "My Neighbor Totoro", "Наш сосед Тоторо" }));
    }

    [AvaloniaTest]
    public async Task Answers_AreChosen()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        var (window, viewModel) = await OpenAsync(host, user);

        await user.ClickAsync("год в первом ответе");
        Assert.That(Describe(viewModel), Is.EqualTo("Муха|The Fly"));
        await user.ClickAsync(window.films.ContainerFromIndex(1)!);
        Assert.That(Describe(viewModel), Is.EqualTo("Муха|The Fly"), "The choice of the author is kept for other films");

        await user.ClickAsync("The Fly");
        Assert.That((Describe(viewModel), viewModel.CanApply), Is.EqualTo(("Муха|-The Fly", true)));
        await user.ClickAsync(window.films.ContainerFromIndex(0)!);
        Assert.That(Describe(viewModel), Is.EqualTo("Муха|-The Fly"));

        viewModel.Answers[0].IsChecked = false;
        await host.LayoutAsync();
        Assert.That(window.applyButton.IsEffectivelyEnabled, Is.False, "A question must have an answer");
        await user.PressAsync(Key.Enter);
        Assert.That(window.IsVisible, Is.True);

        viewModel.Answers[1].IsChecked = true;
        await host.LayoutAsync();
        await user.ClickAsync("Записать ответы");
        Assert.That(question.Right, Is.EqualTo(new[] { "The Fly" }));
    }

    [AvaloniaTest]
    public async Task Nothing_IsChanged_AfterRefusal()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        await OpenAsync(host, user);
        await user.PressAsync(Key.Escape);
        Assert.That(host.Window.OwnedWindows, Is.Empty);
        Assert.That(question.Right, Is.EqualTo(new[] { "Муха" }));
        Assert.That(host.Document.OperationsManager.Undo.CanExecute(null), Is.False);

        await OpenAsync(host, user);
        await user.ClickAsync("Отмена");
        Assert.That((question.Right[0], host.Document.OperationsManager.Undo.CanExecute(null)), Is.EqualTo(("Муха", false)));
    }

    [AvaloniaTest]
    public async Task Title_IsTyped_InTheWindow()
    {
        var (host, user, question) = await StartAsync("");
        using var _ = host;
        var (window, viewModel) = await OpenAsync(host, user);
        Assert.That((Directory.Requests.Count, viewModel.Message, window.query.IsFocused), Is.EqualTo((0, (string?)null, true)));

        await user.TypeAsync("нет такого");
        await user.PressAsync(Key.Enter);
        await host.WaitAsync(() => !viewModel.IsSearching);
        Assert.That(viewModel.Message, Is.EqualTo("В Wikidata нет фильма «нет такого». Проверьте название или введите его на другом языке."));
        await host.ScreenshotAsync("film-search-nothing", window);

        await user.PressAsync(Key.A, command: true);
        await user.TypeAsync("муха (1958)");
        await user.PressAsync(Key.Enter);
        await host.WaitAsync(() => viewModel.Films.Count > 0);
        await host.LayoutAsync(100);
        Assert.That(Directory.Requests[^1], Is.EqualTo(("муха", (int?)1958, "ru")));
        Assert.That(Describe(viewModel), Is.EqualTo("Муха (1958)|Муха|The Fly"));

        await user.PressAsync(Key.Enter);
        Assert.That(question.Right, Is.EqualTo(new[] { "Муха (1958)", "Муха", "The Fly" }));
    }

    [AvaloniaTest]
    public async Task Error_IsShown_AndSearchIsRepeated()
    {
        var (host, user, _) = await StartAsync();
        using var _ = host;
        Directory.Error = "Нет связи с Wikidata. Проверьте подключение к интернету.";
        var (window, viewModel) = await OpenAsync(host, user);
        Assert.That((viewModel.Message, viewModel.CanApply), Is.EqualTo((Directory.Error, false)));
        await host.ScreenshotAsync("film-search-error", window);

        Directory.Error = null;
        await user.ClickAsync("Найти");
        await host.WaitAsync(() => viewModel.Films.Count > 0);
        Assert.That((viewModel.Message, viewModel.CanApply), Is.EqualTo(((string?)null, true)));
        Assert.That(host.Messages, Is.Empty);
    }

    /// <summary>
    /// The answer to the first request comes after the second one has been sent.
    /// </summary>
    [AvaloniaTest]
    public async Task OldSearch_IsForgotten()
    {
        var (host, user, _) = await StartAsync();
        using var _ = host;
        var gate = new TaskCompletionSource();
        Directory.Gate = gate.Task;
        await user.PressAsync(Key.L, command: true);
        var window = host.Window.OwnedWindows.OfType<FilmSearchWindow>().Single();
        var viewModel = (FilmSearchViewModel)window.DataContext!;
        Assert.That((viewModel.IsSearching, viewModel.Message), Is.EqualTo((true, "Ищу в Wikidata…")));
        await host.ScreenshotAsync("film-search-waiting", window);

        Directory.Gate = Task.CompletedTask;
        await user.TypeAsync("Левиафан");
        await user.PressAsync(Key.Enter);
        await host.WaitAsync(() => viewModel.Films.Count > 0);
        gate.SetResult();
        await host.LayoutAsync(100);
        Assert.That(viewModel.Films.Single().Title, Is.EqualTo("Левиафан"));
        Assert.That(Describe(viewModel), Is.EqualTo("Муха|Левиафан|-Leviathan"), "The answer of the author stays");
    }

    /// <summary>
    /// On a Mac the main window is not blocked while a web page is active.
    /// </summary>
    [AvaloniaTest]
    public async Task SecondWindow_IsNotOpened()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        var (window, _) = await OpenAsync(host, user);
        Assert.That(await FilmSearchWindow.AskAsync(host.Window, ["Рио"], null), Is.Null);
        Assert.That(host.Window.OwnedWindows, Is.EqualTo(new[] { window }));

        await user.PressAsync(Key.Enter);
        Assert.That(question.Right, Has.Count.EqualTo(3));
        await OpenAsync(host, user);
    }

    [AvaloniaTest]
    public async Task Window_IsClosed_DuringSearch()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        var gate = new TaskCompletionSource();
        Directory.Gate = gate.Task;
        await user.PressAsync(Key.L, command: true);
        await user.PressAsync(Key.Escape);
        gate.SetResult();
        await host.LayoutAsync(100);
        Assert.That((host.Window.OwnedWindows.Count, question.Right[0], host.Messages.Count), Is.EqualTo((0, "Муха", 0)));
    }

    /// <summary>
    /// Options, numbers and points are not titles.
    /// </summary>
    [AvaloniaTest]
    public async Task Search_IsAvailable_OnlyForTexts()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        AnswersView GetEditor() => host.Window.FindDescendant<AnswersView>(item => item.DataContext == question && item.IsEffectivelyVisible)!;
        Assert.That(GetEditor().FilmButton!.IsVisible, Is.True);

        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Number);
        await host.LayoutAsync(100);
        Assert.That(GetEditor().FilmButton!.IsVisible, Is.False);
        await user.PressAsync(Key.L, command: true);
        Assert.That(host.Window.OwnedWindows, Is.Empty);

        host.Document.Navigate.Execute(host.Document.Package.Rounds[0].Themes[0]);
        await host.LayoutAsync();
        await user.PressAsync(Key.L, command: true);
        Assert.That(host.Window.OwnedWindows, Is.Empty, "A theme has no answers");
    }

    [AvaloniaTest]
    [SetUICulture("en-US")]
    public async Task EnglishPackage_GetsEnglishTitles()
    {
        var (host, user, question) = await StartAsync("Leviathan", "en-US");
        using var _ = host;
        host.Document.Package.Model.Language = "en-US";
        var (window, viewModel) = await OpenAsync(host, user);
        Assert.That(Directory.Requests.Single(), Is.EqualTo(("Leviathan", (int?)null, "en")));
        await host.ScreenshotAsync("film-search-en", window);
        await user.ClickAsync("Set answers");
        Assert.That(question.Right[0], Is.EqualTo("Leviathan"));
    }

    /// <summary>
    /// The main window is not blocked while WebKit is active, so the question can be changed there.
    /// </summary>
    [AvaloniaTest]
    public async Task AnswersChangedDuringSearch_AreKept()
    {
        var (host, user, question) = await StartAsync();
        using var _ = host;
        await OpenAsync(host, user);
        question.Right.Add("Насекомое");
        await user.PressAsync(Key.Enter);
        Assert.That(question.Right, Is.EqualTo(new[] { "Муха", "Насекомое", "Муха (1986)", "The Fly" }));

        await user.PressAsync(Key.Z, command: true);
        Assert.That(question.Right, Is.EqualTo(new[] { "Муха", "Насекомое" }));
    }

    /// <summary>
    /// The user corrects the title with the keyboard while films are being searched for.
    /// </summary>
    [AvaloniaTest]
    public async Task Field_KeepsFocus_WhenTheCaretWasMoved()
    {
        var (host, user, _) = await StartAsync();
        using var _ = host;
        var gate = new TaskCompletionSource();
        Directory.Gate = gate.Task;
        await user.PressAsync(Key.L, command: true);
        var window = host.Window.OwnedWindows.OfType<FilmSearchWindow>().Single();
        var viewModel = (FilmSearchViewModel)window.DataContext!;
        await user.PressAsync(Key.End);
        gate.SetResult();
        await host.WaitAsync(() => !viewModel.IsSearching);
        await host.LayoutAsync(100);
        await user.TypeAsync(" 2");
        Assert.That((window.query.IsFocused, viewModel.Query), Is.EqualTo((true, "Муха 2")));
    }

    /// <summary>
    /// Enter in the empty field stops the search.
    /// </summary>
    [AvaloniaTest]
    public async Task Message_Disappears_WhenTheTitleIsCleared()
    {
        var (host, user, _) = await StartAsync();
        using var _ = host;
        Directory.Gate = new TaskCompletionSource().Task;
        await user.PressAsync(Key.L, command: true);
        var viewModel = (FilmSearchViewModel)host.Window.OwnedWindows.OfType<FilmSearchWindow>().Single().DataContext!;
        await user.PressAsync(Key.Back);
        await user.PressAsync(Key.Enter);
        await host.LayoutAsync(100);
        Assert.That((viewModel.Query, viewModel.IsSearching, viewModel.Message), Is.EqualTo(("", false, (string?)null)));
    }

    [AvaloniaTest]
    public async Task Window_FitsLongTexts([Values] bool isDark)
    {
        var (host, user, _) = await StartAsync();
        using var _ = host;
        AppSettings.Default.Theme = isDark ? ThemeOption.Dark : ThemeOption.Light;
        const string longTitle = "Доктор Стрейнджлав, или Как я научился не волноваться и полюбил атомную бомбу";
        Directory.Films.InsertRange(0, Enumerable.Range(0, 9).Select(index => new Film
        {
            LocalTitle = $"Муха {index}. {longTitle}",
            OriginalTitle = "Dr. Strangelove or: How I Learned to Stop Worrying and Love the Bomb",
            Description = "сатирическая чёрная комедия американского режиссёра о маниакальном генерале, который развязывает войну",
            OtherTitles = [.. Enumerable.Range(0, 5).Select(number => $"{longTitle} {number}")],
            Year = 1964
        }));

        var (window, viewModel) = await OpenAsync(host, user);
        (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
        await host.LayoutAsync(200);
        await host.ScreenshotAsync($"film-search-small-{(isDark ? "dark" : "light")}", window);
        Assert.That(viewModel.Films, Has.Count.EqualTo(11));
        ToolInput.AssertVisible(window, window.query, window.searchButton, window.films, window.hasYear, window.answersScroll, window.closeButton, window.applyButton);
    }
}
