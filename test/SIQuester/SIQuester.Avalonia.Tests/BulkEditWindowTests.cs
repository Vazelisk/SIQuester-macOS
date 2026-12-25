using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// The window of bulk operations.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class BulkEditWindowTests
{
    private static Task<AppHost> StartAsync(int rounds = 2, int themes = 2, int questions = 4) =>
        AppHost.StartAsync(TestPackages.CreateSimple(rounds, themes, questions));

    private static async Task<(BulkEditWindow Window, BulkEditViewModel ViewModel)> OpenAsync(AppHost host)
    {
        PackageTools.OpenBulkEdit(host.Document);
        var window = host.Window.OwnedWindows.OfType<BulkEditWindow>().Single();
        await host.LayoutAsync();
        return (window, (BulkEditViewModel)window.DataContext!);
    }

    /// <summary>
    /// Gets the row of a question or of a theme by the answer or the name.
    /// </summary>
    private static Control GetRow(BulkEditWindow window, BulkEditViewModel viewModel, string name) => window.rows.ContainerFromItem(viewModel.Table.VisibleRows.First(row => row switch
    {
        BulkRow question => question.Answer == name,
        BulkGroupRow group => group.Theme == name,
        _ => false
    }))!;

    /// <summary>
    /// Gets answers of selected questions.
    /// </summary>
    private static string[] GetChecked(BulkEditViewModel viewModel) => [.. viewModel.Table.SelectedRows.OfType<BulkRow>().Select(row => row.Answer)];

    private static string[] GetVisible(BulkEditViewModel viewModel) => [.. viewModel.Table.VisibleRows.OfType<BulkRow>().Select(row => row.Answer)];

    [AvaloniaTest]
    public async Task ActiveTheme_IsSelected()
    {
        using var host = await StartAsync();
        host.Document.ActiveNode = host.Document.Package.Rounds[0].Themes[1];

        var (window, viewModel) = await OpenAsync(host);

        Assert.That(GetVisible(viewModel), Has.Length.EqualTo(16));
        Assert.That(GetChecked(viewModel), Is.EqualTo(new[] { "R1T2Q1", "R1T2Q2", "R1T2Q3", "R1T2Q4" }));
        Assert.That(viewModel.Table.SelectionText, Is.EqualTo("Отмечено 4 из 16 вопросов"));
        Assert.That(viewModel.CanApply, Is.False, "There is nothing to apply yet");
        Assert.That(GetRow(window, viewModel, "R1T2").IsFocused, Is.True, "The selected theme must be visible and ready for the keyboard");
        ToolInput.Press(window, Key.Escape);
        Assert.That(window.IsVisible, Is.False);
    }

    [AvaloniaTest]
    public async Task Rows_AreSelected_ByMouseAndKeyboard()
    {
        using var host = await StartAsync(1, 3, 3);
        var (window, viewModel) = await OpenAsync(host);
        ToolInput.Click(window, window.noneButton);
        Assert.That(GetChecked(viewModel), Is.Empty);

        ToolInput.Click(window, GetRow(window, viewModel, "R1T1Q2"));
        ToolInput.Click(window, GetRow(window, viewModel, "R1T2Q2"), RawInputModifiers.Shift);
        Assert.That(GetChecked(viewModel), Is.EqualTo(new[] { "R1T1Q2", "R1T1Q3", "R1T2Q1", "R1T2Q2" }), "The title of the second theme inside the range does not select the whole theme");

        ToolInput.Click(window, GetRow(window, viewModel, "R1T1Q3"));
        ToolInput.Click(window, GetRow(window, viewModel, "R1T1Q2"), RawInputModifiers.Shift);
        Assert.That(GetChecked(viewModel), Is.EqualTo(new[] { "R1T2Q1", "R1T2Q2" }), "The range gets the state of its first row");

        ToolInput.Press(window, Key.Down);
        ToolInput.Press(window, Key.Space);
        Assert.That(GetChecked(viewModel), Is.EqualTo(new[] { "R1T1Q3", "R1T2Q1", "R1T2Q2" }));

        ToolInput.Press(window, Key.A, RawInputModifiers.Control);
        Assert.That(GetChecked(viewModel), Has.Length.EqualTo(9));

        ToolInput.Click(window, window.invertButton);
        Assert.That(GetChecked(viewModel), Is.Empty);
        window.Close();
    }

    [AvaloniaTest]
    public async Task ThemeTitle_SelectsAllItsQuestions()
    {
        using var host = await StartAsync(1, 3, 3);
        host.Document.Package.Rounds[0].Themes[2].Questions.Clear();
        var (window, viewModel) = await OpenAsync(host);
        var themes = viewModel.Table.VisibleRows.OfType<BulkGroupRow>().ToArray();
        Assert.That(themes.Select(theme => theme.QuestionCount), Is.EqualTo(new[] { "3 вопроса", "3 вопроса", "нет вопросов" }));
        Assert.That(themes.Select(theme => theme.IsChecked), Is.All.True);

        ToolInput.Click(window, GetRow(window, viewModel, "R1T1Q2"));
        Assert.That(themes[0].IsChecked, Is.Null, "A part of questions is selected");

        ToolInput.Click(window, GetRow(window, viewModel, "R1T1"));
        Assert.That(GetChecked(viewModel), Has.Length.EqualTo(6));
        ToolInput.Click(window, GetRow(window, viewModel, "R1T1"));
        Assert.That(GetChecked(viewModel), Is.EqualTo(new[] { "R1T2Q1", "R1T2Q2", "R1T2Q3" }));

        ToolInput.Click(window, GetRow(window, viewModel, "R1T2"), RawInputModifiers.Shift);
        Assert.That(GetChecked(viewModel), Is.Empty, "A theme in the end of a range is taken completely");

        // An empty theme can be renamed, so it has its own mark
        ToolInput.Click(window, GetRow(window, viewModel, "R1T3"));
        Assert.That((themes[2].IsChecked, viewModel.Table.SelectedRows.Any()), Is.EqualTo(((bool?)false, false)));
        window.Close();
    }

    [AvaloniaTest]
    public async Task Filter_HidesQuestions_AndTheyAreNotChanged()
    {
        using var host = await StartAsync();
        var document = host.Document;
        var themes = document.Package.Rounds[0].Themes;
        themes[0].Questions[1].Right[0] = "";
        themes[0].Questions[2].Parameters[0].Value.ContentValue![0].Model.Value = "";
        themes[0].Questions[3].TypeName = QuestionTypes.Stake;
        var (window, viewModel) = await OpenAsync(host);
        var table = viewModel.Table;

        string[] getPrices() => [.. table.VisibleRows.OfType<BulkRow>().Select(row => row.Price)];

        table.OnlyWithoutAnswer = true;
        Assert.That(getPrices(), Is.EqualTo(new[] { "200" }));
        table.OnlyWithoutAnswer = false;
        table.OnlyWithoutContent = true;
        Assert.That(getPrices(), Is.EqualTo(new[] { "300" }));
        Assert.That(table.VisibleRows.OfType<BulkGroupRow>().Select(row => row.Theme), Is.EqualTo(new[] { "R1T1" }), "Titles of other themes are not required");
        table.OnlyWithoutContent = false;

        Assert.That(table.Types.Select(type => type.Title), Is.EqualTo(new[] { "Тип: любой", "По умолчанию", "Со ставкой" }), "Only existing types are offered");
        table.Type = table.Types[2];
        Assert.That(getPrices(), Is.EqualTo(new[] { "400" }));
        table.Type = table.Types[0];

        table.Round = table.Rounds[2];
        Assert.That(table.Themes, Has.Count.EqualTo(3), "Themes of the selected round");
        table.Theme = table.Themes[1];
        Assert.That(GetVisible(viewModel), Is.EqualTo(new[] { "R2T1Q1", "R2T1Q2", "R2T1Q3", "R2T1Q4" }));

        ToolInput.Press(window, Key.F, RawInputModifiers.Control);
        window.KeyTextInput("q3");
        Assert.That(GetVisible(viewModel), Is.EqualTo(new[] { "R2T1Q3" }));
        Assert.That(table.HiddenText, Does.StartWith("Ещё 15 отмечены, но скрыты"));

        viewModel.Options.IsPriceEnabled = true;
        viewModel.Options.PriceMode = 2;
        viewModel.Options.Price = 777;
        await viewModel.ApplyAsync();

        var prices = document.Package.Rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions).Select(question => question.Model.Price);
        Assert.That(prices.Count(price => price == 777), Is.EqualTo(1), "Hidden questions must not be changed");
        Assert.That(GetVisible(viewModel), Is.EqualTo(new[] { "R2T1Q3" }), "The filter is kept after the change");
        window.Close();
    }

    [AvaloniaTest]
    public async Task Enter_AppliesOperations_OnlyOnce()
    {
        using var host = await StartAsync();
        var document = host.Document;
        var theme = document.Package.Rounds[1].Themes[0];
        var before = PackageAssert.GetXml(document);
        var (window, viewModel) = await OpenAsync(host);

        BulkRow getLastRow() => viewModel.Table.VisibleRows.OfType<BulkRow>().Last();

        ToolInput.Click(window, window.priceCheck);
        viewModel.Options.PriceMode = 1;
        viewModel.Options.PriceFactor = "1,5";
        await host.WaitAsync(() => viewModel.Changes.Count > 0);
        Assert.That(viewModel.PreviewText, Is.EqualTo("Изменится: 16 вопросов"));
        Assert.That(viewModel.Changes.OfType<PreviewGroupRow>().Select(row => (row.Round, row.Theme)), Is.EqualTo(new[] { ("R1", "R1T1"), ("R1", "R1T2"), ("R2", "R2T1"), ("R2", "R2T2") }));
        Assert.That(getLastRow().NewPrice, Is.EqualTo("1200"));
        Assert.That(PackageAssert.GetXml(document), Is.EqualTo(before), "The preview must not change the document");

        // The focus is in the check box of the operation. Enter must apply it instead of turning it off
        ToolInput.Press(window, Key.Enter);
        await host.WaitAsync(() => viewModel.CanUndo);

        Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 300, 600, 900, 1200 }));
        Assert.That(viewModel.ResultText, Is.EqualTo("Готово. Изменено: 16 вопросов"));
        Assert.That(viewModel.Options.IsPriceEnabled, Is.False, "The second Enter must not multiply prices again");
        await host.ScreenshotAsync("bulk-applied", window);

        ToolInput.Press(window, Key.Enter);
        await host.LayoutAsync();
        Assert.That(theme.Questions[0].Model.Price, Is.EqualTo(300));

        ToolInput.Click(window, window.result.undoButton);
        Assert.That(PackageAssert.GetXml(document), Is.EqualTo(before));
        Assert.That((viewModel.CanUndo, getLastRow().Price), Is.EqualTo((false, "800")));

        ToolInput.Press(window, Key.Z, RawInputModifiers.Control | RawInputModifiers.Shift);
        Assert.That((viewModel.CanUndo, theme.Questions[0].Model.Price), Is.EqualTo((true, 300)));
        ToolInput.Press(window, Key.Z, RawInputModifiers.Control);
        Assert.That(PackageAssert.GetXml(document), Is.EqualTo(before));
        window.Close();
    }

    [AvaloniaTest]
    public async Task EnterInNumberField_ConfirmsNumber_AndThenApplies()
    {
        using var host = await StartAsync(1, 1, 3);
        var theme = host.Document.Package.Rounds[0].Themes[0];
        var (window, viewModel) = await OpenAsync(host);
        viewModel.Options.IsPriceEnabled = true;
        await host.LayoutAsync();

        window.firstPrice.Focus();
        window.firstPrice.SelectAll();
        window.KeyTextInput("10");
        ToolInput.Press(window, Key.Enter);
        Assert.That(viewModel.Options.FirstPrice, Is.EqualTo(10));
        Assert.That(theme.Questions[0].Model.Price, Is.EqualTo(100), "The user has not seen the result yet");

        ToolInput.Press(window, Key.Enter);
        await host.WaitAsync(() => viewModel.CanUndo);
        Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 10, 110, 210 }));
        window.Close();
    }

    /// <summary>
    /// A secret question has two prices: its own one and the price which is announced to players.
    /// </summary>
    [AvaloniaTest]
    public async Task SecretType_AndPrices_AreChangedTogether()
    {
        using var host = await StartAsync(1, 1, 3);
        var (window, viewModel) = await OpenAsync(host);
        var rows = viewModel.Table.VisibleRows.OfType<BulkRow>().ToArray();

        viewModel.Options.IsQuestionTypeEnabled = true;
        viewModel.Options.QuestionType = QuestionTypes.Secret;
        await viewModel.WaitPreviewAsync();
        Assert.That(rows.Select(row => row.HasNewPrice), Is.All.False, "Prices of questions stay the same");
        Assert.That(viewModel.Changes.OfType<PreviewItem>().Take(4).Select(change => change.Property), Is.EqualTo(new[] { "Тип вопроса", "Режим передачи", "Стоимость секрета", "Тема секрета" }));

        viewModel.Options.IsPriceEnabled = true;
        viewModel.Options.FirstPrice = viewModel.Options.PriceStep = 200;
        await viewModel.WaitPreviewAsync();
        Assert.That(rows.Select(row => row.NewPrice), Is.EqualTo(new[] { "200", "400", "600" }));

        ToolInput.Click(window, window.applyButton);
        await host.LayoutAsync();
        Assert.That(host.Document.Package.Rounds[0].Themes[0].Questions.Select(question => (question.TypeName, question.Model.Price)), Is.EqualTo(new[] { (QuestionTypes.Secret, 200), (QuestionTypes.Secret, 400), (QuestionTypes.Secret, 600) }));

        // The secret is removed
        viewModel.Options.IsQuestionTypeEnabled = viewModel.Options.IsPriceEnabled = true;
        viewModel.Options.QuestionType = QuestionTypes.Simple;
        viewModel.Options.PriceStep = 100;
        await viewModel.WaitPreviewAsync();
        Assert.That(viewModel.Table.VisibleRows.OfType<BulkRow>().Select(row => row.NewPrice), Is.EqualTo(new[] { null, "300", "400" }));
        Assert.That(host.Messages, Is.Empty);
    }

    [AvaloniaTest]
    public async Task WrongParameters_AreExplained()
    {
        using var host = await StartAsync();
        var (window, viewModel) = await OpenAsync(host);
        var options = viewModel.Options;

        options.IsPriceEnabled = true;
        options.PriceMode = 1;
        options.PriceFactor = "два";
        Assert.That((viewModel.CanApply, viewModel.ErrorText), Is.EqualTo((false, "Множитель должен быть числом больше нуля, например 1,5")));
        options.IsPriceEnabled = false;

        options.InfoFields[0].IsEnabled = true;
        Assert.That(viewModel.ErrorText, Is.EqualTo("Заполните поле «Авторы»"));
        options.InfoFields[0].Text = "Иванов";
        Assert.That((viewModel.CanApply, viewModel.ErrorText), Is.EqualTo((true, (string?)null)));

        options.IsDurationEnabled = true;
        options.HasImages = false;
        Assert.That(viewModel.ErrorText, Is.EqualTo("Отметьте, к какому содержимому применять операции"));
        window.Close();
    }

    /// <summary>
    /// Titles of films with the same name are written with the year, but players do not name it.
    /// </summary>
    [AvaloniaTest]
    public async Task Answers_AreAdded_ByCheckBox()
    {
        using var host = await StartAsync(1, 1, 3);
        var questions = host.Document.Package.Rounds[0].Themes[0].Questions;
        questions[0].Right[0] = "Муха (1986)";
        questions[1].Right[0] = "Рио / RIO";
        var (window, viewModel) = await OpenAsync(host);

        var box = window.GetVisualDescendants().OfType<CheckBox>().Single(box => Equals(box.Content, "Дополнительные правильные ответы"));
        box.BringIntoView();
        await host.LayoutAsync();
        ToolInput.Click(window, box);
        await viewModel.WaitPreviewAsync();
        await host.ScreenshotAsync("bulk-answers", window);
        Assert.That(viewModel.Changes.OfType<PreviewItem>().Select(change => (change.OldValue, change.NewValue)), Is.EqualTo(new[] { ("Муха (1986)", "Муха (1986), Муха"), ("Рио / RIO", "Рио, RIO") }));

        viewModel.Options.AnswersWithoutYear = viewModel.Options.SeparateAnswers = false;
        Assert.That((viewModel.CanApply, viewModel.ErrorText), Is.EqualTo((false, "Отметьте, какие ответы добавить")));
        viewModel.Options.AnswersWithoutYear = true;
        await viewModel.WaitPreviewAsync();

        ToolInput.Click(window, window.applyButton);
        await host.LayoutAsync();
        Assert.That(questions.Select(question => string.Join('|', question.Right)), Is.EqualTo(new[] { "Муха (1986)|Муха", "Рио / RIO", "R1T1Q3" }));
        host.Document.OperationsManager.Undo.Execute(null);
        Assert.That(questions[0].Right, Is.EqualTo(new[] { "Муха (1986)" }));
        window.Close();
    }

    /// <summary>
    /// The most frequent operation of an author of "guess by frames" packages.
    /// </summary>
    [AvaloniaTest]
    public async Task TotalTime_IsDistributed_ForSelectedTheme()
    {
        using var host = await AppHost.StartAsync(await TestImages.CreatePackageAsync(("1.png", TestPackages.Picture), ("2.png", TestPackages.Picture)));
        var document = host.Document;
        var theme = document.Package.Rounds[0].Themes[0];

        foreach (var question in theme.Questions)
        {
            foreach (var name in new[] { "1.png", "2.png", "1.png", "2.png", "1.png" })
            {
                question.Parameters[0].Value.ContentValue!.Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = name }));
            }
        }

        document.ActiveNode = theme.Questions[1];
        var (window, viewModel) = await OpenAsync(host);
        Assert.That(GetChecked(viewModel), Is.EqualTo(new[] { "2.png" }), "Only the active question is selected");
        ToolInput.Click(window, GetRow(window, viewModel, theme.Model.Name));

        ToolInput.Click(window, window.durationCheck);
        await host.LayoutAsync();
        window.durationMode.Focus();
        ToolInput.Press(window, Key.Down);
        await host.LayoutAsync();
        ToolInput.Click(window, window.totalDuration);
        window.totalDuration.SelectAll();
        window.KeyTextInput("20");
        ToolInput.Press(window, Key.Enter);
        await viewModel.WaitPreviewAsync();
        Assert.That(viewModel.Changes.OfType<PreviewItem>().Select(change => (change.Element, change.Property, change.OldValue, change.NewValue)), Is.EqualTo(new[]
        {
            ("100", "Длительность", "5, авто с", "2 × 4, 4 × 3 с"),
            ("100", "Длительность", "5, авто с", "2 × 4, 4 × 3 с")
        }));

        ToolInput.Press(window, Key.Enter);
        await host.WaitAsync(() => viewModel.CanUndo);
        Assert.That(theme.Questions.Select(question => question.GetContent().Sum(item => item.Model.Duration.TotalSeconds)), Is.All.EqualTo(20));
        window.Close();
        await PackageAssert.IsSavedAsync(host);
    }

    [Test]
    [TestCase("200", "150", "200", "150")]
    [TestCase("", "Автор", "—", "Автор")]
    [TestCase(" Ответ  ", "Ответ", "·Ответ··", "Ответ")]
    [TestCase("  ", "", "··", "—")]
    [TestCase("Две\nстроки", "Две строки", "Две¶ строки", "Две строки")]
    [TestCase("Назовите фильм, который получил премию.", "Назовите фильм, который получил премию", "…лучил премию.", "…лучил премию")]
    public void Difference_IsVisible_InNarrowColumn(string oldValue, string newValue, string oldText, string newText) =>
        Assert.That(PreviewItem.Shorten(oldValue, newValue), Is.EqualTo((oldText, newText)));

    [AvaloniaTest]
    public async Task UserPackage_IsShown()
    {
        using var host = await AppHost.StartAsync(ToolInput.GetSample("full.siq"));
        var (window, viewModel) = await OpenAsync(host);
        await host.ScreenshotAsync("bulk-start", window);

        viewModel.Options.IsPriceEnabled = true;
        viewModel.Options.PriceStep = 50;
        viewModel.Options.IsDurationEnabled = true;
        viewModel.Options.DurationMode = 1;
        viewModel.Options.TotalDuration = 40;
        await host.WaitAsync(() => viewModel.Changes.Count > 0);
        await host.ScreenshotAsync("bulk-preview", window);
        await ToolInput.DarkScreenshotAsync(host, "bulk-dark", window);

        window.operations.Offset = new Vector(0, 5000);
        viewModel.Options.IsCleanupEnabled = viewModel.Options.IsThemeNamesEnabled = viewModel.Options.IsRoundNamesEnabled = true;
        viewModel.Options.InfoFields[0].IsEnabled = viewModel.Options.IsAnswerTypeEnabled = true;
        await host.LayoutAsync();
        window.operations.Offset = new Vector(0, 5000);
        await host.ScreenshotAsync("bulk-operations", window);
        window.Close();
    }
}
