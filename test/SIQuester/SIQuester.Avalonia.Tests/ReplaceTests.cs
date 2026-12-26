using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Replace;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Search and replacement without the window.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ReplaceTests
{
    private static Task<AppHost> StartAsync(int themes = 1, int questions = 2) =>
        AppHost.StartAsync(TestPackages.CreateSimple(1, themes, questions));

    private static IReadOnlyList<TextMatch> Find(QDocument document, ReplaceOptions options) =>
        TextReplacer.Find(TextReplacer.Capture(document, options.Kinds), options);

    private static IReadOnlyList<TextMatch> Find(QDocument document, string query, PackageTextKinds kinds = PackageTextKinds.All) =>
        Find(document, new ReplaceOptions { Query = query, Kinds = kinds });

    [AvaloniaTest]
    public async Task AllTexts_AreFound_ExceptTechnicalValues()
    {
        using var host = await StartAsync(1, 4);
        var package = host.Document.Package;
        var (round, theme) = (package.Rounds[0], package.Rounds[0].Themes[0]);

        package.Model.Name = round.Model.Name = theme.Model.Name = "цель";
        package.Info.Authors[0] = "цель";
        package.Info.Sources.Add("@цель");
        host.Document.Document.Package.Global.Sources.Add(new SourceInfo { Id = "цель" });
        theme.Info.Authors.Add("@цель");
        round.Info.Sources.Add("цель");
        theme.Info.Comments.Text = "цель";

        var question = theme.Questions[0];
        question.TypeName = QuestionTypes.Secret;
        question.Model.Parameters[QuestionParameterNames.Theme].SimpleValue = "цель";
        question.Parameters.First(parameter => parameter.Key == QuestionParameterNames.Question).Value.ContentValue![0].Model.Value = "цель и цель";
        question.Right[0] = "цель";
        question.Wrong.Add("цель");
        question.Info.ShowmanComments.Text = "цель";
        question.AddComplexAnswer.Execute(null);
        question.Parameters.First(parameter => parameter.Key == QuestionParameterNames.Answer).Value.ContentValue![0].Model.Value = "цель";

        theme.Questions[1].SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        theme.Questions[1].AnswerOptions!.GroupValue![1].Value.ContentValue![0].Model.Value = "цель";
        theme.Questions[1].Right[0] = "B";

        // A file name is not a text
        theme.Questions[2].Parameters[0].Value.ContentValue!.Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "цель.jpg" }));

        Assert.That(Find(host.Document, "ЦЕЛЬ", PackageTextKinds.Names), Has.Count.EqualTo(4));
        Assert.That(Find(host.Document, "цель", PackageTextKinds.Questions), Has.Count.EqualTo(2));
        Assert.That(Find(host.Document, "цель", PackageTextKinds.Answers), Has.Count.EqualTo(4));
        Assert.That(Find(host.Document, "цель", PackageTextKinds.Comments), Has.Count.EqualTo(2));
        Assert.That(Find(host.Document, "цель", PackageTextKinds.Sources), Has.Count.EqualTo(3), "A link to a card must not be changed, a nickname is a usual text");
        Assert.That(Find(host.Document, "цель"), Has.Count.EqualTo(15));
        Assert.That(Find(host.Document, "B", PackageTextKinds.Answers), Is.Empty, "A label of the right option is not a text");
    }

    [AvaloniaTest]
    public async Task Case_AndWholeWords_AreTakenIntoAccount()
    {
        using var host = await StartAsync();
        var question = host.Document.Package.Rounds[0].Themes[0].Questions[0];
        question.Right[0] = "Кот, котик, КОТ";

        var options = new ReplaceOptions { Query = "кот", Kinds = PackageTextKinds.Answers };

        Assert.That(Find(host.Document, options), Has.Count.EqualTo(3));
        Assert.That(Find(host.Document, options with { MatchCase = true }), Has.Count.EqualTo(1));
        Assert.That(Find(host.Document, options with { WholeWords = true }).Select(match => match.Start), Is.EqualTo(new[] { 0, 12 }));
        Assert.That(Find(host.Document, options with { Query = "" }), Is.Empty);
    }

    [AvaloniaTest]
    public async Task SelectedFragments_AreReplaced_AsOneStep()
    {
        using var host = await StartAsync(2);
        var document = host.Document;
        var themes = document.Package.Rounds[0].Themes;
        var question = themes[0].Questions[0];
        question.Right[0] = "a-a-a";
        document.Package.Model.Name = "a";
        var before = PackageAssert.GetXml(document);

        var matches = Find(document, new ReplaceOptions { Query = "a", Replacement = "$1 цена", MatchCase = true });
        Assert.That(matches, Has.Count.EqualTo(4));

        // The second letter of the answer is left as is
        var count = TextReplacer.Replace(document, matches.Where(match => match.Start != 2));

        Assert.That(count, Is.EqualTo(3));
        Assert.That(question.Right[0], Is.EqualTo("$1 цена-a-$1 цена"), "Special symbols are used only in regular expressions");
        Assert.That(document.Package.Model.Name, Is.EqualTo("$1 цена"));
        PackageAssert.IsSingleStep(document, before);
        await PackageAssert.IsSavedAsync(host);
    }

    [AvaloniaTest]
    public async Task RegularExpression_UsesGroups()
    {
        using var host = await StartAsync();
        var document = host.Document;
        var theme = document.Package.Rounds[0].Themes[0];
        theme.Questions[0].Right[0] = "Дюна (2021)";
        theme.Questions[1].Right[0] = "Матрица";

        var options = new ReplaceOptions { Query = @"^(.+) \((\d{4})\)$", Replacement = "$2: $1", IsRegex = true, Kinds = PackageTextKinds.Answers };
        TextReplacer.Replace(document, Find(document, options));

        Assert.That(theme.Questions.Select(question => question.Right[0]), Is.EqualTo(new[] { "2021: Дюна", "Матрица" }));

        Assert.That(Find(document, options with { Query = "x*" }), Is.Empty, "Empty fragments must be ignored");
        Assert.That(() => Find(document, options with { Query = "(" }), Throws.InstanceOf<RegexParseException>());
    }

    [AvaloniaTest]
    public async Task ChangedText_IsNotReplaced()
    {
        using var host = await StartAsync();
        var document = host.Document;
        var question = document.Package.Rounds[0].Themes[0].Questions[0];
        var matches = Find(document, "R1T1Q1");

        question.Right[0] = "Новый ответ R1T1Q1";

        Assert.That(TextReplacer.Replace(document, matches), Is.Zero, "Positions of the fragments are out of date");
        Assert.That(question.Right[0], Is.EqualTo("Новый ответ R1T1Q1"));
    }

    [AvaloniaTest]
    public async Task InvalidCharacters_AreRemoved()
    {
        using var host = await StartAsync();
        var document = host.Document;

        // Such characters appear when a text is copied from office applications. A package with them cannot be saved
        TextReplacer.Replace(document, Find(document, new ReplaceOptions { Query = "R1T1Q1", Replacement = "a\vb\ud800c😀" }));

        Assert.That(document.Package.Rounds[0].Themes[0].Questions[0].Right[0], Is.EqualTo("abc😀"));
        await PackageAssert.IsSavedAsync(host);
    }
}

/// <summary>
/// The window of find and replace.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ReplaceWindowTests
{
    private static async Task<(ReplaceWindow Window, ReplaceViewModel ViewModel)> OpenAsync(AppHost host)
    {
        var window = (ReplaceWindow)await ToolWindows.OpenAsync(host, ToolKind.Replace);
        return (window, (ReplaceViewModel)window.DataContext!);
    }

    /// <summary>
    /// Waits for the end of the search and gets a visible row.
    /// </summary>
    private static async Task<Control> GetRowAsync(AppHost host, ReplaceWindow window, int index)
    {
        await ToolWindows.WaitAsync(host, window);
        return window.list.ContainerFromIndex(index)!;
    }

    [AvaloniaTest]
    public async Task Text_IsReplaced_ByKeyboard()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(1, 1, 3));
        var document = host.Document;
        var questions = document.Package.Rounds[0].Themes[0].Questions;
        var before = PackageAssert.GetXml(document);
        var (window, viewModel) = await OpenAsync(host);

        window.KeyTextInput("T1Q");
        await host.WaitAsync(() => viewModel.Rows.Count == 3);
        Assert.That(window.foundText.Text, Is.EqualTo("Найдено 3 совпадения"));

        ToolInput.Press(window, Key.Enter);
        Assert.That(PackageAssert.GetXml(document), Is.EqualTo(before), "Enter in the first field only moves the focus");
        window.KeyTextInput("-");
        await host.WaitAsync(() => viewModel.Rows is [{ Replacement: "-" }, ..]);

        // The second fragment must not be replaced
        ToolInput.Click(window, (await GetRowAsync(host, window, 1)).FindDescendant<CheckBox>()!);
        Assert.That(viewModel.CheckedCount, Is.EqualTo(2));
        window.replacement.Focus();
        ToolInput.Press(window, Key.Enter);
        await host.WaitAsync(() => viewModel is { CanUndo: true, Rows.Count: 1 }); // Texts are searched again after the replacement

        Assert.That(questions.Select(question => question.Right[0]), Is.EqualTo(new[] { "R1-1", "R1T1Q2", "R1-3" }));
        Assert.That((viewModel.ResultText, viewModel.Rows.Count, viewModel.Rows[0].IsChecked), Is.EqualTo(("Заменено: 2", 1, false)), "The skipped fragment stays unmarked");

        ToolInput.Click(window, window.result.undoButton);
        Assert.That(PackageAssert.GetXml(document), Is.EqualTo(before));
        window.Close();
    }

    [AvaloniaTest]
    public async Task FoundTexts_AreShown_InDocument()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(2, 2, 3));
        var document = host.Document;
        var (window, viewModel) = await OpenAsync(host);
        viewModel.Query = "вопрос 2-1-3";
        ToolInput.Click(window, await GetRowAsync(host, window, 0));
        ToolInput.Press(window, Key.Enter);
        var questions = document.Package.Rounds[1].Themes[0].Questions;
        await host.WaitAsync(() => document.ActiveNode == questions[2]);

        // The found text gets the keyboard focus too, so it can be corrected at once
        await host.WaitAsync(() => host.Window.FocusManager?.GetFocusedElement() is TextBox { Text: "Вопрос 2-1-3" });
        ToolInput.Press(host.Window, Key.Back);
        host.Window.FlushEditing();
        Assert.That((questions.Count, questions[2].GetContent().First().Model.Value), Is.EqualTo((3, "Вопрос 2-1-")));
        document.OperationsManager.Undo.Execute(null);

        // The user returns to the list and marks the row with the space bar
        window.Activate();
        await host.LayoutAsync();
        ToolInput.Press(window, Key.Space);
        Assert.That(viewModel.CheckedCount, Is.Zero);

        viewModel.Query = "R1T2";
        ToolInput.Click(window, (await GetRowAsync(host, window, 0)).FindDescendant<Button>(button => button.Classes.Contains("navigate"))!);
        Assert.That(viewModel.Rows, Has.Count.EqualTo(4));
        await host.WaitAsync(() => document.ActiveNode == document.Package.Rounds[0].Themes[1]);
        await host.LayoutAsync();
        Assert.That(document.ActiveNode, Is.SameAs(document.Package.Rounds[0].Themes[1]), "The previous row gets the focus again, but it must not become active");
        window.Close();
    }

    [AvaloniaTest]
    public async Task SelectedText_IsSearched_InCurrentDocument()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var (window, viewModel) = await OpenAsync(host);
        Assert.That(viewModel.Query, Is.Empty);

        host.Main.Open.Execute(TestPackages.CreateSimple(1, 1, 7));
        await host.WaitAsync(() => host.Main.DocList.Count == 2 && host.Main.ActiveDocument?.Package.Rounds[0].Themes[0].Questions.Count == 7);
        await host.LayoutAsync();

        // A fragment of any text field of the main window
        var field = host.Window.GetVisualDescendants().OfType<TextBox>().First(box => box.IsEffectivelyVisible && box.Text == "R1T1");
        field.Focus();
        (field.SelectionStart, field.SelectionEnd) = (2, 4);
        Assert.That((await OpenAsync(host)).Window, Is.SameAs(window), "The opened window is used");

        Assert.That((viewModel.Query, viewModel.Title), Is.EqualTo(("T1", "Найти и заменить — simple")));
        Assert.That(viewModel.Rows, Has.Count.EqualTo(8), "The theme and answers of the second document");
        window.Close();
    }

    [AvaloniaTest]
    public async Task Removal_IsConfirmed()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var document = host.Document;
        var before = PackageAssert.GetXml(document);
        var (window, viewModel) = await OpenAsync(host);
        viewModel.Query = "R1T1Q";
        await viewModel.WaitAsync();
        await host.LayoutAsync();

        host.Answer = (_, buttons) => buttons.First(button => !button.IsDefault).Result;
        ToolInput.Click(window, window.replaceAllButton);
        Assert.That((host.Messages.Count, PackageAssert.GetXml(document)), Is.EqualTo((1, before)), "The field could be left empty by mistake");

        host.Answer = null;
        ToolInput.Click(window, window.replaceAllButton);
        await host.WaitAsync(() => viewModel.CanUndo);
        Assert.That(document.Package.Rounds[0].Themes[0].Questions.Select(question => question.Right[0]), Is.EqualTo(new[] { "1", "2", "3" }));
        window.Close();
    }

    [AvaloniaTest]
    public async Task DemoPackage_IsShown()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var (window, viewModel) = await OpenAsync(host);
        await host.ScreenshotAsync("replace-start", window);

        (viewModel.Query, viewModel.Replacement) = ("вопрос", "задание");
        await viewModel.WaitAsync();
        viewModel.Rows[1].IsChecked = false;
        await host.ScreenshotAsync("replace-found", window);
        await ToolInput.DarkScreenshotAsync(host, "replace-dark", window);

        await viewModel.ReplaceCheckedAsync();
        await host.ScreenshotAsync("replace-done", window);

        (viewModel.IsRegex, viewModel.Query) = (true, "(");
        await viewModel.WaitAsync();
        await host.ScreenshotAsync("replace-error", window);
        Assert.That(viewModel.ErrorText, Is.EqualTo("Ошибка в регулярном выражении: не хватает закрывающей скобки (символ 1)"));
        window.Close();
    }
}
