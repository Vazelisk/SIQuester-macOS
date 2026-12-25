using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Properties;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Search in a document and breadcrumbs.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class DocumentSearchTests
{
    private static string GetAnswer(DocumentTestPage page) => (page.Document.ActiveNode as QuestionViewModel)?.Right.FirstOrDefault() ?? "";

    private static Task WaitForAnswerAsync(DocumentTestPage page, string answer) => page.Host.WaitAsync(() => GetAnswer(page) == answer);

    [AvaloniaTest]
    public async Task Search_IsControlledFromKeyboard()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple(2, 2, 3));
        var box = page.View.toolbar.searchBox;

        DocumentCommands.FocusSearch(page.Window);
        Assert.That(page.Focused, Is.EqualTo(box));

        page.Type("Q2");
        page.Press(Key.Enter);
        await WaitForAnswerAsync(page, "R1T1Q2");
        Assert.That(page.Document.Package.Rounds[0].Themes[0].IsExpanded, Is.True, "The found question must be visible");
        Assert.That(box.Classes, Has.No.Member("failed"));

        foreach (var answer in new[] { "R1T2Q2", "R2T1Q2", "R2T2Q2", "R1T1Q2" })
        {
            page.Press(Key.Enter);
            await WaitForAnswerAsync(page, answer);
        }

        page.Press(Key.Enter, RawInputModifiers.Shift);
        await WaitForAnswerAsync(page, "R2T2Q2");
        Assert.That(page.Focused, Is.EqualTo(box), "The user can go on searching");
        await page.Host.ScreenshotAsync("search-found");

        page.Click(page.View.toolbar.previousResultButton);
        await WaitForAnswerAsync(page, "R2T1Q2");
        page.Click(page.View.toolbar.nextResultButton);
        await WaitForAnswerAsync(page, "R2T2Q2");
    }

    /// <summary>
    /// Every pause starts a search. Results of the first letters must not replace the result of the whole text.
    /// </summary>
    [AvaloniaTest]
    public async Task SlowTyping_ShowsResultOfWholeText([Values(300, 600)] int millisecondsPerLetter)
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple(3, 4, 4));
        var question = page.Document.Package.Rounds[2].Themes[3].Questions[2];
        page.View.toolbar.searchBox.Focus();

        foreach (var letter in "R3T4Q3")
        {
            page.Type(letter.ToString());
            await page.Host.LayoutAsync(millisecondsPerLetter);
        }

        await page.Host.WaitAsync(() => page.Document.ActiveNode == question);
        await page.Host.LayoutAsync(500); // Enough for all previous results
        Assert.That(DocumentNodes.GetPath(page.Document.ActiveNode!), Is.EqualTo(DocumentNodes.GetPath(question)));
        Assert.That(page.IsShown(question), Is.True);
        Assert.That(page.View.toolbar.searchBox.IsFocused, Is.True);
    }

    [AvaloniaTest]
    public async Task Search_StartsWithDelay_WhileUserIsTyping()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        page.View.toolbar.searchBox.Focus();

        page.Type("Q3");
        Assert.That(page.Document.SearchText, Is.Empty, "The search must not start for every letter");
        await WaitForAnswerAsync(page, "R1T1Q3");
    }

    [AvaloniaTest]
    public async Task FailedSearch_IsShown()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var box = page.View.toolbar.searchBox;
        var question = page.Document.Package.Rounds[^1].Themes[^1].Questions[1];
        await page.NavigateAsync(question);
        box.Focus();

        page.Type("нет такого");
        page.Press(Key.Enter);
        await page.Host.WaitAsync(() => page.Document.SearchFailed);
        await page.Host.LayoutAsync();
        await page.Host.ScreenshotAsync("search-failed");

        Assert.That(box.Classes, Does.Contain("failed"));
        Assert.That(page.Document.ActiveNode, Is.EqualTo(question), "A mistyped letter must not move the user to the beginning of the package");
        Assert.That(page.View.toolbar.nextResultButton.IsEffectivelyVisible, Is.False);
        Assert.That(page.View.toolbar.clearSearchButton.IsEffectivelyVisible, Is.True);

        page.Click(page.View.toolbar.clearSearchButton);
        await page.Host.LayoutAsync();
        Assert.That((box.Text, page.Document.SearchText, box.Classes.Contains("failed")), Is.EqualTo(("", "", false)));
        Assert.That(page.View.toolbar.clearSearchButton.IsEffectivelyVisible, Is.False);
        Assert.That(page.Document.ActiveNode, Is.EqualTo(question));
    }

    [AvaloniaTest]
    public async Task ChangedText_CancelsSearch_WithoutErrors()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple(3, 4, 4));
        var errors = new List<Exception>();
        page.Document.Error += (exc, _) => errors.Add(exc);

        for (var i = 0; i < 40; i++)
        {
            foreach (var text in new[] { "R", "R1", "R1T", "R1T2", "R1T2Q", "R1T2Q3" })
            {
                page.Document.SearchText = text;
            }
        }

        await WaitForAnswerAsync(page, "R1T2Q3");
        await page.Host.LayoutAsync(200);
        Assert.That(errors, Is.Empty);
        Assert.That(GetAnswer(page), Is.EqualTo("R1T2Q3"));
    }

    [AvaloniaTest]
    public async Task RemovedResult_IsSkipped()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple(1, 3, 3));
        page.Document.SearchText = "Q2";
        await WaitForAnswerAsync(page, "R1T1Q2");

        page.Document.Package.Rounds[0].Themes.RemoveAt(1);
        page.Document.NextSearchResult.Execute(null);
        await WaitForAnswerAsync(page, "R1T3Q2");
        page.Document.PreviousSearchResult.Execute(null);
        await WaitForAnswerAsync(page, "R1T1Q2");
    }

    /// <summary>
    /// The shortcut adds an item to the package, but the user is not editing the package now.
    /// </summary>
    [AvaloniaTest]
    public async Task CommandEnter_InSearchField_DoesNotChangePackage()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        page.View.toolbar.searchBox.Focus();
        page.Press(Key.Enter, RawInputModifiers.Meta);
        page.Press(Key.Enter, RawInputModifiers.Control);
        await page.Host.LayoutAsync();
        Assert.That(page.Document.OperationsManager.Undo.CanBeExecuted, Is.False);
    }

    [AvaloniaTest]
    public async Task Breadcrumbs_ShowPathAndNavigate()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple(2, 2, 3));
        var package = page.Document.Package;

        string[] titles() => [.. page.View.breadcrumbs.FindAll<DocumentBreadcrumb>().Select(crumb => crumb.FindAll<TextBlock>().First().Text!)];
        Button[] buttons(int index) => [.. page.View.breadcrumbs.FindAll<DocumentBreadcrumb>().ElementAt(index).FindAll<Button>()];

        Assert.That(titles(), Is.EqualTo(new[] { "Тестовый пакет" }));

        await page.NavigateAsync(package.Rounds[1].Themes[0].Questions[1]);
        Assert.That(titles(), Is.EqualTo(new[] { "Тестовый пакет", "R2", "R2T1", "400" }));
        Assert.That(buttons(3).Count(button => button.IsVisible), Is.EqualTo(1), "A question has no children");

        var themes = await page.OpenMenuAsync(buttons(1)[0]);
        Assert.That(DocumentTestPage.GetTitles(themes), Is.EqualTo(new[] { "R2T1", "R2T2" }));
        Assert.That(themes.Select(item => item.IsChecked), Is.EqualTo(new[] { true, false }));
        await page.Host.ScreenshotAsync("breadcrumbs-menu");
        await page.ChooseAsync(themes, "R2T2");
        await page.Host.WaitAsync(() => page.Document.ActiveNode == package.Rounds[1].Themes[1]);

        page.Click(buttons(1).Last());
        Assert.That(page.Document.ActiveNode, Is.EqualTo(package.Rounds[1]));

        // The title follows the model, an empty name has a placeholder
        package.Rounds[1].Model.Name = "";
        await page.Host.LayoutAsync();
        Assert.That(titles(), Is.EqualTo(new[] { "Тестовый пакет", Resources.Empty }));

        package.Rounds[1].Themes[0].Questions[0].Model.Price = Question.InvalidPrice;
        await page.NavigateAsync(package.Rounds[1].Themes[0].Questions[0]);
        Assert.That(titles()[^1], Is.EqualTo("(пустой)"));
    }

    [AvaloniaTest]
    public async Task LongBreadcrumbs_ShareSpace()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple(), 760);
        var package = page.Document.Package;
        package.Model.Name = string.Join(' ', Enumerable.Repeat("Очень длинное название пакета", 5));
        package.Rounds[0].Themes[0].Model.Name = string.Join(' ', Enumerable.Repeat("Длинное название темы", 5));
        await page.NavigateAsync(package.Rounds[0].Themes[0].Questions[0]);
        await page.Host.ScreenshotAsync("breadcrumbs-long");

        var crumbs = page.View.breadcrumbs.FindAll<DocumentBreadcrumb>().ToArray();
        Assert.That(crumbs[^1].Bounds.Right, Is.LessThanOrEqualTo(page.View.breadcrumbs.Bounds.Width));
        Assert.That(crumbs[0].Bounds.Width, Is.EqualTo(crumbs[2].Bounds.Width).Within(1));

        string? hint(int index) => crumbs[index].FindAll<Button>().Select(ToolTip.GetTip).OfType<string>().FirstOrDefault(tip => tip != "Вложенные элементы");
        Assert.That((hint(0), hint(1)), Is.EqualTo((package.Model.Name, (string?)null)), "The full name is shown only for cut titles");
    }

    [TestCase(new double[] { 10, 20, 30 }, 100, new double[] { 10, 20, 30 })]
    [TestCase(new double[] { 200, 20, 300 }, 220, new double[] { 100, 20, 100 })]
    [TestCase(new double[] { 200, 20, 90 }, 220, new double[] { 110, 20, 90 })]
    [TestCase(new double[] { }, 100, new double[] { })]
    public void BreadcrumbWidths_AreReducedFairly(double[] widths, double available, double[] expected) =>
        Assert.That(DocumentBreadcrumbPanel.Fit(widths, available), Is.EqualTo(expected));
}
