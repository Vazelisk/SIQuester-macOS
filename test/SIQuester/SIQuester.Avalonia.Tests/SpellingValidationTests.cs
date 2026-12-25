using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Validation;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Misprints in the package check.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class SpellingValidationTests
{
    private const string Group = "Правописание";

    private FakeSpellingEngine _engine = null!;

    [SetUp]
    public void SetUp() => _engine = FakeSpellingEngine.Install();

    [TearDown]
    public void TearDown() => FakeSpellingEngine.Uninstall();

    /// <summary>
    /// Creates a package with misprints in all kinds of texts.
    /// </summary>
    private static string CreatePackage()
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "misprints.siq");
        using var stream = File.Create(path);
        using var document = SIDocument.Create("Любимый филльм", "Превет Малчик", stream);
        var package = document.Package;
        package.ID = Guid.NewGuid().ToString();
        package.Tags.Add("превет");
        package.Info.Comments.Text = "Превет всем игрокам!";

        var round = new Round { Name = "Раунд" };
        var theme = new Theme { Name = "Васья и малчик" };
        theme.Questions.Add(TestPackages.CreateQuestion(100, "Какой филльм начинается словом «превет»?", "Большая карова"));
        theme.Questions.Add(TestPackages.CreateQuestion(200, "Обычный вопрос про кадр film_превет.jpg", "Васья"));

        var select = TestPackages.CreateQuestion(300, "Кто это?", "A");
        select.Parameters[QuestionParameterNames.AnswerType] = new StepParameter { Type = StepParameterTypes.Simple, SimpleValue = StepParameterValues.SetAnswerTypeType_Select };

        select.Parameters[QuestionParameterNames.AnswerOptions] = new StepParameter
        {
            Type = StepParameterTypes.Group,
            GroupValue = new StepParameters { ["A"] = CreateOption("ведмедь"), ["B"] = CreateOption("Васья") }
        };

        theme.Questions.Add(select);
        round.Themes.Add(theme);
        package.Rounds.Add(round);
        document.Save();
        return path;

        static StepParameter CreateOption(string text) =>
            new() { Type = StepParameterTypes.Content, ContentValue = [new ContentItem { Type = ContentTypes.Text, Value = text }] };
    }

    private static async Task<(ValidationWindow Window, ValidationViewModel ViewModel)> OpenAsync(AppHost host)
    {
        PackageTools.OpenValidation(host.Document);
        var window = host.Window.OwnedWindows.OfType<ValidationWindow>().Single();
        var viewModel = (ValidationViewModel)window.DataContext!;
        await WaitAsync(host, viewModel);
        return (window, viewModel);
    }

    private static async Task WaitAsync(AppHost host, ValidationViewModel viewModel)
    {
        await host.WaitAsync(() => !viewModel.IsBusy);
        await host.LayoutAsync();
    }

    private static ValidationFindingRow[] GetRows(ValidationViewModel viewModel) =>
        [.. viewModel.Rows.OfType<ValidationFindingRow>().Where(row => row.Finding.RuleId == "S01")];

    private static string[] GetWords(ValidationViewModel viewModel) => [.. GetRows(viewModel).Select(row => row.Finding.UnknownWord!.Word)];

    /// <summary>
    /// Opens the menu with corrections of the word.
    /// </summary>
    private static async Task OpenMenuAsync(AppHost host, ValidationWindow window, string word)
    {
        var row = GetRows((ValidationViewModel)window.DataContext!).Single(row => row.Finding.UnknownWord!.Word == word);
        window.list.ScrollIntoView(row);
        await host.LayoutAsync();
        ToolInput.Click(window, window.list.ContainerFromItem(row)!.FindDescendant<Button>(button => button.Classes.Contains("fix"))!);
        await host.LayoutAsync();
    }

    [AvaloniaTest]
    public async Task EveryWord_IsReportedOnce()
    {
        using var host = await AppHost.StartAsync(CreatePackage());
        await host.WaitForDictionariesAsync();
        _engine.UnknownWords.Add("Васья");
        var (window, viewModel) = await OpenAsync(host);

        Assert.That(viewModel.Rows.OfType<ValidationGroupRow>().Last().ToString(), Is.EqualTo($"{Group}, 5"), "The group is the last one");

        Assert.That(GetRows(viewModel).Select(row => (row.Message, row.Details)), Is.EqualTo(new[]
        {
            ("Возможная опечатка: «филльм»", "Пакет и ещё в 1 месте"),
            ("Возможная опечатка: «превет»", "Пакет и ещё в 1 месте"),
            ("Возможная опечатка: «малчик»", "Раунд › Васья и малчик"),
            ("Возможная опечатка: «карова»", "Раунд › Васья и малчик › 100"),
            ("Возможная опечатка: «ведмедь»", "Раунд › Васья и малчик › 300"),
        }), "Names, authors, tags and names of files are not checked");

        Assert.That(GetRows(viewModel).All(row => row.IsInfo && row.CanFix && row.CanNavigate), Is.True);
        Assert.That(viewModel.FixCount, Is.Zero, "Misprints are never corrected automatically");
        Assert.That(window.fixAllButton.IsVisible, Is.False);
        Assert.That(viewModel.Conclusion, Is.EqualTo("Ошибок и предупреждений нет: пакет готов к игре"));
        Assert.That(viewModel.GetText(), Does.Contain("[S01] Правописание: Возможная опечатка: «малчик» (Раунд › Васья и малчик)"));

        window.list.ScrollIntoView(viewModel.Rows[^1]);
        await host.ScreenshotAsync("spelling-check", window);
        await ToolInput.DarkScreenshotAsync(host, "spelling-check-dark", window);

        viewModel.FilterText = "300";
        Assert.That(GetWords(viewModel), Is.EqualTo(new[] { "ведмедь" }));
    }

    [AvaloniaTest]
    public async Task SelectedCorrection_ReplacesWordEverywhere()
    {
        using var host = await AppHost.StartAsync(CreatePackage());
        await host.WaitForDictionariesAsync();
        var (window, viewModel) = await OpenAsync(host);
        var (package, theme) = (host.Document.Package, host.Document.Package.Rounds[0].Themes[0]);
        var before = PackageAssert.GetXml(host.Document);

        await OpenMenuAsync(host, window, "превет");
        await host.ScreenshotAsync("spelling-check-menu", window);
        await host.ClickMenuAsync(window, "привет");
        await WaitAsync(host, viewModel);

        Assert.Multiple(() =>
        {
            Assert.That(package.Info.Comments.Text, Is.EqualTo("Привет всем игрокам!"), "The capital letter is kept");
            Assert.That(theme.Questions[0].Model.GetText(), Is.EqualTo("Какой филльм начинается словом «привет»?"));
            Assert.That(theme.Questions[1].Model.GetText(), Does.Contain("film_превет.jpg"), "It is not a word");
            Assert.That(package.Info.Authors[0], Is.EqualTo("Превет Малчик"));
            Assert.That(viewModel.ResultText, Is.EqualTo("Исправлено: 2"));
            Assert.That(GetWords(viewModel), Is.EqualTo(new[] { "филльм", "малчик", "карова", "ведмедь" }));
        });

        PackageAssert.IsSingleStep(host.Document, before);
        host.Document.OperationsManager.Undo.Execute(null);
        await host.WaitAsync(() => GetWords(viewModel).Contains("превет"));
    }

    [AvaloniaTest]
    public async Task AcceptedWords_AreNotReported()
    {
        using var host = await AppHost.StartAsync(CreatePackage());
        await host.WaitForDictionariesAsync();
        var (window, viewModel) = await OpenAsync(host);

        await OpenMenuAsync(host, window, "ведмедь");
        await host.ClickMenuAsync(window, "Добавить в словарь");
        await WaitAsync(host, viewModel);
        Assert.That(GetWords(viewModel), Is.EqualTo(new[] { "филльм", "превет", "малчик", "карова" }));

        await OpenMenuAsync(host, window, "карова");
        await host.ClickMenuAsync(window, "Пропустить");
        await WaitAsync(host, viewModel);
        Assert.That(GetWords(viewModel), Is.EqualTo(new[] { "филльм", "превет", "малчик" }));

        Assert.That((_engine.Learned.Single(), _engine.Ignored.Single(), host.Document.Changed), Is.EqualTo(("ведмедь", "карова", false)));
    }

    [AvaloniaTest]
    public async Task FirstPlace_IsOpened()
    {
        using var host = await AppHost.StartAsync(CreatePackage());
        await host.WaitForDictionariesAsync();
        var (_, viewModel) = await OpenAsync(host);
        var question = host.Document.Package.Rounds[0].Themes[0].Questions[2];

        viewModel.Navigate(GetRows(viewModel).Single(row => row.Finding.UnknownWord!.Word == "ведмедь"));
        await host.WaitAsync(() => host.Document.ActiveNode == question && host.Document.ActiveItem is ContentItemsViewModel { CurrentItem.Model.Value: "ведмедь" });
    }

    [AvaloniaTest]
    public async Task SafeCorrections_DoNotChangeWords()
    {
        using var host = await AppHost.StartAsync(CreatePackage());
        await host.WaitForDictionariesAsync();
        host.Document.Package.Model.ID = "";
        var (window, viewModel) = await OpenAsync(host);
        Assert.That(viewModel.FixCount, Is.EqualTo(1));

        ToolInput.Click(window, window.fixAllButton);
        await WaitAsync(host, viewModel);
        Assert.That((viewModel.FixCount, GetRows(viewModel).Length), Is.EqualTo((0, 5)));
        Assert.That(host.Document.Package.Model.Name, Is.EqualTo("Любимый филльм"));
    }

    [AvaloniaTest]
    public async Task Check_CanBeTurnedOff()
    {
        using var host = await AppHost.StartAsync(CreatePackage());
        await host.WaitForDictionariesAsync();
        var (window, viewModel) = await OpenAsync(host);
        Assert.That((window.spellingBox.IsVisible, window.spellingBox.IsChecked), Is.EqualTo((true, true)));

        ToolInput.Click(window, window.spellingBox);
        await WaitAsync(host, viewModel);
        Assert.That(viewModel.Rows.OfType<ValidationGroupRow>().Select(row => row.Title), Does.Not.Contain(Group));

        ToolInput.Click(window, window.spellingBox);
        await WaitAsync(host, viewModel);
        Assert.That(GetRows(viewModel), Has.Length.EqualTo(5));

        // The setting of the application
        AppSettings.Default.SpellChecking = false;
        await WaitAsync(host, viewModel);
        Assert.That((window.spellingBox.IsVisible, GetRows(viewModel).Length), Is.EqualTo((false, 0)));
    }

    [AvaloniaTest]
    public async Task Group_DoesNotExist_WithoutDictionaries()
    {
        FakeSpellingEngine.Uninstall();
        using var host = await AppHost.StartAsync(CreatePackage());
        var (window, viewModel) = await OpenAsync(host);
        Assert.That(viewModel.Rows.OfType<ValidationGroupRow>().Select(row => row.Title), Does.Not.Contain(Group));
        Assert.That(window.spellingBox.IsVisible, Is.False);
    }

    [AvaloniaTest]
    public async Task FileOnDisk_IsCheckedToo()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        await host.WaitForDictionariesAsync();
        var (window, viewModel) = await OpenAsync(host);
        Assert.That(GetRows(viewModel), Is.Empty);

        viewModel.ShowFile(CreatePackage());
        await WaitAsync(host, viewModel);
        Assert.That(GetWords(viewModel), Has.Length.EqualTo(5));
        Assert.That(GetRows(viewModel).Any(row => row.CanFix || row.CanNavigate), Is.False, "The package is not opened");
        await host.ScreenshotAsync("spelling-check-file", window);

        window.backButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(host, viewModel);
        Assert.That(GetRows(viewModel), Is.Empty);
    }

    /// <summary>
    /// Dictionaries can be slow, but other results must not wait for them.
    /// </summary>
    [AvaloniaTest]
    public async Task UsualResults_AreShownFirst()
    {
        using var host = await AppHost.StartAsync(CreatePackage());
        await host.WaitForDictionariesAsync();
        _engine.Requesting = _ => Thread.Sleep(2);
        PackageTools.OpenValidation(host.Document);
        var viewModel = (ValidationViewModel)host.Window.OwnedWindows.OfType<ValidationWindow>().Single().DataContext!;
        var states = new List<(bool IsBusy, int WordCount)>();

        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ValidationViewModel.Rows))
            {
                states.Add((viewModel.IsBusy, GetRows(viewModel).Length));
            }
        };

        await WaitAsync(host, viewModel);
        Assert.That(states, Is.EqualTo(new[] { (true, 0), (true, 5) }));

        // The next check has nothing to ask
        states.Clear();
        _engine.Requests.Clear();
        viewModel.Refresh();
        await WaitAsync(host, viewModel);
        Assert.That(states, Is.All.EqualTo((true, 5)));
        Assert.That(_engine.Requests, Is.Empty);

        // Known misprints do not disappear while new words are being checked
        states.Clear();
        host.Document.Package.Rounds[0].Info.Comments.Text = "Шесть новых слов и ещё один превет для медленного словаря";
        await host.WaitAsync(() => states.Count > 0);
        await WaitAsync(host, viewModel);
        Assert.That(states, Is.EqualTo(new[] { (true, 5), (true, 5) }));
    }

    /// <summary>
    /// The list is created again after every check, but the user goes through it with the keyboard and edits the package at the same time.
    /// </summary>
    [AvaloniaTest]
    public async Task Focus_StaysInList([Values] bool isDictionarySlow)
    {
        using var host = await AppHost.StartAsync(CreatePackage());
        await host.WaitForDictionariesAsync();
        _engine.Requesting = _ => Thread.Sleep(isDictionarySlow ? 2 : 0);
        var (window, viewModel) = await OpenAsync(host);
        Assert.That(GetFocusedWord(), Is.EqualTo("филльм"), "The list is ready for the keyboard at once");
        ToolInput.Press(window, Key.Down);
        Assert.That(GetFocusedWord(), Is.EqualTo("превет"));

        host.Document.Package.Rounds[0].Info.Comments.Text = "Другой текст, в котором есть корова, молоко, сметана, творог";
        await viewModel.WaitAsync();
        await host.LayoutAsync();
        Assert.That(GetFocusedWord(), Is.EqualTo("превет"));

        // The misprint has been corrected in the document: the next one is waiting
        host.Document.Package.Info.Comments.Text = "Добрый день, уважаемые игроки, желаем удачи";
        host.Document.Package.Rounds[0].Themes[0].Questions[0].Parameters[0].Value.ContentValue![0].Model.Value = "Какой филльм?";
        await viewModel.WaitAsync();
        await host.LayoutAsync();
        Assert.That(GetWords(viewModel), Does.Not.Contain("превет"));
        Assert.That(GetFocusedWord(), Is.EqualTo("малчик"));

        string? GetFocusedWord() => (window.FocusManager?.GetFocusedElement() as ListBoxItem)?.DataContext is ValidationFindingRow row ? row.Finding.UnknownWord?.Word : null;
    }
}
