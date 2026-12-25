using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Validation;
using SIQuester.Mac.Views.Tree;
using SkiaSharp;

namespace SIQuester.Mac.Tests;

/// <summary>
/// The window of the package check.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ValidationWindowTests
{
    private static readonly byte[] Picture = TestImages.Create(64, 64, SKEncodedImageFormat.Png);

    private static async Task<(ValidationWindow Window, ValidationViewModel ViewModel)> OpenAsync(AppHost host)
    {
        PackageTools.OpenValidation(host.Document);
        var window = host.Window.OwnedWindows.OfType<ValidationWindow>().Single();
        var viewModel = (ValidationViewModel)window.DataContext!;
        await host.WaitAsync(() => !viewModel.IsBusy);
        await host.LayoutAsync();
        return (window, viewModel);
    }

    private static ValidationFindingRow GetRow(ValidationViewModel viewModel, string ruleId) =>
        viewModel.Rows.OfType<ValidationFindingRow>().First(row => row.Finding.RuleId == ruleId);

    /// <summary>
    /// Starts the application with a package which has several problems.
    /// </summary>
    private static async Task<AppHost> StartAsync()
    {
        var package = await TestImages.CreatePackageAsync(
            ("a?.png", Picture),
            ("b.png", Picture),
            ("unused.png", TestImages.Create(64, 64, SKEncodedImageFormat.Png, seed: 2)));

        var host = await AppHost.StartAsync(package);
        var document = host.Document;
        var theme = document.Package.Rounds[0].Themes[0];
        theme.Model.Name = "Кино";
        theme.Questions[0].Right[0] = "";
        theme.Questions[1].Info.Comments.Text = "Скобка (не закрыта";
        theme.Questions[1].Model.GetContent().First().Placement = ContentPlacements.Background;
        document.Package.Model.ID = "";
        return host;
    }

    [AvaloniaTest]
    public async Task Problems_AreShown_AndCorrected()
    {
        using var host = await StartAsync();
        var (window, viewModel) = await OpenAsync(host);

        Assert.That(viewModel.HasErrors, Is.True);
        Assert.That(viewModel.FixCount, Is.EqualTo(5));
        await host.ScreenshotAsync("check-themes", window);
        ToolInput.AssertVisible(window, window.fixAllButton, window.closeButton, window.copyButton, window.infoToggle, window.filter);
        await ToolInput.DarkScreenshotAsync(host, "check-dark", window);

        viewModel.Grouping = 1;
        await host.ScreenshotAsync("check-severity", window);
        Assert.That(viewModel.Rows.OfType<ValidationGroupRow>().Select(row => row.Title), Is.EqualTo(new[] { "Ошибки", "Предупреждения" }));

        var before = PackageAssert.GetXml(host.Document);
        ToolInput.Click(window, window.fixAllButton);
        await host.WaitAsync(() => !viewModel.IsBusy);

        Assert.That(viewModel.FixCount, Is.Zero);
        Assert.That(viewModel.ResultText, Is.EqualTo("Исправлено: 5, удалено файлов: 2"));
        Assert.That(viewModel.ErrorCount, Is.EqualTo(1), "The missing answer cannot be corrected automatically");
        PackageAssert.IsSingleStep(host.Document, before);
    }

    [AvaloniaTest]
    public async Task Findings_AreFiltered()
    {
        using var host = await StartAsync();
        var (window, viewModel) = await OpenAsync(host);
        var count = viewModel.Rows.OfType<ValidationFindingRow>().Count();
        Assert.That(count, Is.EqualTo(viewModel.ErrorCount + viewModel.WarningCount + viewModel.InfoCount));

        ToolInput.Click(window, window.warningsToggle);
        Assert.That(viewModel.Rows.OfType<ValidationFindingRow>().Count(), Is.EqualTo(viewModel.ErrorCount));
        ToolInput.Click(window, window.warningsToggle);

        viewModel.FilterText = "unused";
        Assert.That(viewModel.Rows.OfType<ValidationFindingRow>().Select(row => row.Finding.RuleId), Is.EqualTo(new[] { "I11" }));
        viewModel.FilterText = "нет такого текста";
        Assert.That((viewModel.Rows.Count, viewModel.EmptyText), Is.EqualTo((0, "Нет замечаний, которые подходят под фильтр")));
    }

    [AvaloniaTest]
    public async Task Results_FollowDocument()
    {
        using var host = await StartAsync();
        var document = host.Document;
        var (window, viewModel) = await OpenAsync(host);
        var question = document.Package.Rounds[0].Themes[0].Questions[0];

        question.Right[0] = "Ответ";
        await host.WaitAsync(() => viewModel.Rows.OfType<ValidationFindingRow>().All(row => row.Finding.RuleId != "Q02"));

        document.OperationsManager.Undo.Execute(null);
        await host.WaitAsync(() => viewModel.Rows.OfType<ValidationFindingRow>().Any(row => row.Finding.RuleId == "Q02"));

        Assert.That(window.IsVisible, Is.True);
        document.Changed = false;
        host.Main.DocList.Remove(document);
        Assert.That(window.IsVisible, Is.False, "The window is closed together with its document");
        document.Dispose();
    }

    private static string? GetSelectedRule(ValidationWindow window) => (window.list.SelectedItem as ValidationFindingRow)?.Finding.RuleId;

    [AvaloniaTest]
    public async Task ProblemsAreCorrected_ByKeyboard()
    {
        using var host = await StartAsync();
        var document = host.Document;
        var questions = document.Package.Rounds[0].Themes[0].Questions;
        var (window, viewModel) = await OpenAsync(host);

        // The list is ready for the keyboard at once. Titles of groups are skipped
        Assert.That((GetSelectedRule(window), window.list.IsKeyboardFocusWithin), Is.EqualTo(("P04", true)));
        ToolInput.Press(window, Key.Down);
        Assert.That(GetSelectedRule(window), Is.EqualTo("Q02"));
        ToolInput.Press(window, Key.Enter);
        await host.WaitAsync(() => document.ActiveNode == questions[0]);

        // The user enters the answer in the main window and returns: the next problem is waiting
        host.Window.FindDescendant<TextBox>()!.Focus();
        questions[0].Right[0] = "Ответ";
        await host.WaitAsync(() => viewModel.ErrorCount == 1 && !viewModel.IsBusy);
        window.Activate();
        await host.LayoutAsync();
        Assert.That((GetSelectedRule(window), window.list.IsKeyboardFocusWithin), Is.EqualTo(("I03", true)));

        // Changes of other elements do not move the selection
        document.Package.Model.ID = "1";
        questions[0].Model.Price = 777;
        await host.WaitAsync(() => viewModel.WarningCount == 4 && !viewModel.IsBusy);
        await host.LayoutAsync();
        Assert.That((GetSelectedRule(window), window.list.IsKeyboardFocusWithin), Is.EqualTo(("I03", true)));

        ToolInput.Press(window, Key.Down);
        Assert.That(GetSelectedRule(window), Is.EqualTo("Q17"));
        ToolInput.Press(window, Key.Down);
        Assert.That(GetSelectedRule(window), Is.EqualTo("I10"));
        ToolInput.Press(window, Key.Up);
        ToolInput.Press(window, Key.Up);
        ToolInput.Press(window, Key.Up);
        Assert.That(GetSelectedRule(window), Is.EqualTo("I03"), "It is the first finding now");
        window.Close();
    }

    [AvaloniaTest]
    public async Task RowButtons_CorrectAndShow()
    {
        using var host = await StartAsync();
        var document = host.Document;
        var (window, viewModel) = await OpenAsync(host);

        Button getButton(string ruleId, string name) =>
            window.list.ContainerFromItem(GetRow(viewModel, ruleId))!.FindDescendant<Button>(button => button.Classes.Contains(name))!;

        ToolInput.Click(window, getButton("I11", "navigate"));
        await host.WaitAsync(() => document.IsSideOpened && document.Images.CurrentFile?.Name == "unused.png");

        ToolInput.Click(window, getButton("I11", "fix"));
        await host.WaitAsync(() => !viewModel.IsBusy);
        Assert.That(document.Images.Files.Select(file => file.Name), Has.No.Member("unused.png"));
        Assert.That((viewModel.ResultText, viewModel.CanUndo), Is.EqualTo(("Исправлено: 1, удалено файлов: 1", true)));

        await host.LayoutAsync();
        ToolInput.Click(window, window.result.undoButton);
        await host.WaitAsync(() => !viewModel.IsBusy);
        Assert.That(document.Images.Files.Select(file => file.Name), Has.Member("unused.png"));

        // The document has been changed since the check, so the correction is not required any more
        var row = GetRow(viewModel, "P04");
        document.Package.Model.ID = "1";
        viewModel.Fix(row);
        Assert.That((viewModel.ResultText, viewModel.CanUndo), Is.EqualTo(("Ничего не исправлено: пакет уже изменился", false)));
        window.Close();
    }

    [AvaloniaTest]
    public async Task Element_IsShown_InDocument()
    {
        using var host = await StartAsync();
        var document = host.Document;
        var question = document.Package.Rounds[0].Themes[0].Questions[1];
        var (window, viewModel) = await OpenAsync(host);

        // The keyboard has been used in the document. This place must not become active again when the main window is activated
        host.Window.Activate();
        host.Window.FindDescendant<TreeRowView>(row => row.Row?.Node == document.Package.Rounds[0])!.Focus();
        await host.LayoutAsync();
        Assert.That(document.ActiveNode, Is.SameAs(document.Package.Rounds[0]));

        // Another document is active
        host.Main.Open.Execute(TestPackages.CreateSimple());
        await host.WaitAsync(() => host.Main.ActiveDocument != null && host.Main.ActiveDocument != document);
        window.Activate();

        window.list.SelectedItem = GetRow(viewModel, "I03");
        window.list.ScrollIntoView(window.list.SelectedItem!);
        await host.LayoutAsync();
        window.list.ContainerFromItem(window.list.SelectedItem!)!.Focus();
        ToolInput.Press(window, Key.Enter);
        var item = question.GetContent().First();
        await host.WaitAsync(() => document.ActiveItem == item.Owner);
        await host.LayoutAsync();

        Assert.That(host.Main.ActiveDocument, Is.SameAs(document), "The tab of the document must be activated");
        Assert.That((document.ActiveNode, document.ActiveItem, item.Owner!.CurrentItem), Is.EqualTo((question, item.Owner, item)));

        viewModel.Navigate(GetRow(viewModel, "I11"));
        await host.WaitAsync(() => document is { IsSideOpened: true, SideIndex: 2 } && document.Images.CurrentFile?.Name == "unused.png");

        // The element has been removed after the check
        var row = GetRow(viewModel, "Q02");
        document.Package.Rounds[0].Themes[0].Questions.RemoveAt(0);
        document.ActiveNode = document.Package;
        viewModel.Navigate(row);
        await host.LayoutAsync();
        Assert.That(document.ActiveNode, Is.SameAs(document.Package));
    }

    [AvaloniaTest]
    public async Task OtherFile_IsChecked_WithoutOpening()
    {
        using var host = await StartAsync();
        var (window, viewModel) = await OpenAsync(host);
        var path = Path.Combine(TestEnvironment.CreateFolder(), "broken.siq");
        await File.WriteAllTextAsync(path, "text");

        viewModel.ShowFile(path);
        await host.WaitAsync(() => !viewModel.IsBusy);

        Assert.That(viewModel.Title, Is.EqualTo("Проверка пакета — broken.siq"));
        Assert.That((viewModel.ErrorCount, viewModel.HasTotals, viewModel.FixCount), Is.EqualTo((1, false, 0)));
        Assert.That(GetRow(viewModel, "C01").CanNavigate, Is.False);
        await host.ScreenshotAsync("check-file", window);
        ToolInput.AssertVisible(window, window.openFileButton, window.backButton, window.closeButton);
        Assert.That(window.closeButton.TranslatePoint(default, window)!.Value.X + window.closeButton.Bounds.Width, Is.EqualTo(window.ClientSize.Width - 14).Within(1), "The button must return to the edge");

        ToolInput.Click(window, window.backButton);
        await host.WaitAsync(() => !viewModel.IsBusy);
        Assert.That((viewModel.IsFile, viewModel.FixCount), Is.EqualTo((false, 5)));
    }

    [AvaloniaTest]
    public async Task Links_AreChecked_WhenItIsAllowed()
    {
        using var host = await StartAsync();
        var item = host.Document.Package.Rounds[0].Themes[0].Questions[0].Model.GetContent().First();
        (item.IsRef, item.Value) = (false, "https://site.ru/1.png");
        var requests = new List<Uri>();

        var viewModel = new ValidationViewModel(host.Document)
        {
            LinkCheck = (uri, _) =>
            {
                requests.Add(uri);
                return Task.FromResult<string?>("404");
            }
        };

        await host.WaitAsync(() => !viewModel.IsBusy);
        Assert.That(requests, Is.Empty, "The network must not be used without a permission");
        var count = viewModel.WarningCount;

        viewModel.CheckLinks = true;
        await host.WaitAsync(() => !viewModel.IsBusy);
        Assert.That((requests.Count, viewModel.WarningCount), Is.EqualTo((1, count + 1)));
        viewModel.Dispose();
    }

    [AvaloniaTest]
    public async Task Report_IsCopied()
    {
        using var host = await StartAsync();
        var (window, viewModel) = await OpenAsync(host);

        ToolInput.Click(window, window.copyButton);

        var text = MacClipboardService.TryGetText();
        Assert.That(text, Is.EqualTo(viewModel.GetText()));
        Assert.That(text, Does.Contain("Найдено 2 ошибки").And.Contain("[Q02] R1 › Кино › 100: Отсутствует правильный ответ"));
    }

    [AvaloniaTest]
    public async Task UserPackage_IsReady_AndWindowIsReused()
    {
        using var host = await AppHost.StartAsync(ToolInput.GetSample("full.siq"));
        var (window, viewModel) = await OpenAsync(host);

        Assert.That(viewModel.IsReady, Is.True);
        Assert.That(viewModel.Conclusion, Is.EqualTo("Ошибок и предупреждений нет: пакет готов к игре"));
        Assert.That((await OpenAsync(host)).Window, Is.SameAs(window));
        await host.ScreenshotAsync("check-user", window);

        ToolInput.Press(window, Key.Escape);
        Assert.That(window.IsVisible, Is.False);
        Assert.That((await OpenAsync(host)).Window, Is.Not.SameAs(window));
    }
}
