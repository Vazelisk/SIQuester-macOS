using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views;
using SIQuester.Mac.Views.Sidebar;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Keyboard focus of the document page: it must neither get lost nor move while the user is typing.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class DocumentFocusTests
{
    private static async Task<DocumentTestPage> OpenAsync(ViewMode mode = ViewMode.TreeFull)
    {
        var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple(3, 4, 4));
        await page.ShowViewAsync(mode);
        return page;
    }

    private static Task WaitForFocusAsync(DocumentTestPage page, Control area) => page.Host.WaitAsync(() => area.IsKeyboardFocusWithin);

    /// <summary>
    /// Waits until the typed text is found and the found node is selected.
    /// </summary>
    private static Task WaitForResultAsync(DocumentTestPage page, string text) => page.Host.WaitAsync(() =>
        page.Document.SearchResults is { Results.Count: > 0 } found && found.Query == text && page.Document.ActiveNode == found.Results[found.Index]);

    [AvaloniaTest]
    public async Task OpenedDocument_IsControlledFromKeyboard([Values(ViewMode.TreeFull, ViewMode.Flat)] ViewMode mode)
    {
        using var page = await OpenAsync(mode);
        await WaitForFocusAsync(page, page.View.contentHost);

        page.Press(Key.Down);
        Assert.That(page.Document.ActiveNode, Is.EqualTo(page.Document.Package.Rounds[0]), "Nothing has to be clicked first");
    }

    [AvaloniaTest]
    public async Task TypingInSearchField_KeepsFocus([Values(ViewMode.TreeFull, ViewMode.Flat)] ViewMode mode)
    {
        using var page = await OpenAsync(mode);
        await WaitForFocusAsync(page, page.View.contentHost);

        // The focus disappears from the document first, so views do not know that another control has it
        page.Window.FocusManager!.Focus(null);
        DocumentCommands.FocusSearch(page.Window);

        var box = page.View.toolbar.searchBox;
        var lossCount = 0;
        box.LostFocus += (_, _) => lossCount++;

        foreach (var part in new[] { "R3", "T4", "Q3" })
        {
            page.Type(part);
            await WaitForResultAsync(page, box.Text!);
            await page.Host.LayoutAsync();
            Assert.That((page.Focused, lossCount), Is.EqualTo(((IInputElement)box, 0)));
        }

        var question = page.Document.Package.Rounds[2].Themes[3].Questions[2];
        Assert.That(page.Document.ActiveNode, Is.EqualTo(question));
        await page.Host.WaitAsync(() => page.IsShown(question)); // The found question must be visible
    }

    [AvaloniaTest]
    public async Task Escape_ReturnsToFoundNode([Values(ViewMode.TreeFull, ViewMode.Flat)] ViewMode mode)
    {
        using var page = await OpenAsync(mode);
        var questions = page.Document.Package.Rounds[1].Themes[2].Questions;

        page.Click(page.View.toolbar.searchBox);
        page.Type("R2T3Q2");
        page.Press(Key.Enter);
        await WaitForResultAsync(page, "R2T3Q2");

        page.Press(Key.Escape);
        await WaitForFocusAsync(page, page.View.contentHost);
        Assert.That(page.Document.SearchText, Is.Empty);
        Assert.That(page.Document.ActiveNode, Is.EqualTo(questions[1]), "The user stays at the found question");
        Assert.That(page.Document.Package.IsSelected, Is.False);
        await page.Host.WaitAsync(() => page.IsShown(questions[1]));

        page.Press(mode == ViewMode.Flat ? Key.Right : Key.Down);
        Assert.That(page.Document.ActiveNode, Is.EqualTo(questions[2]), "The document is controlled from the keyboard again");
    }

    [AvaloniaTest]
    public async Task ErasedSearchText_KeepsPlace()
    {
        using var page = await OpenAsync();
        var question = page.Document.Package.Rounds[2].Themes[3].Questions[3];
        var box = page.View.toolbar.searchBox;

        page.Click(box);
        page.Type("R3T4Q4");
        await WaitForResultAsync(page, "R3T4Q4");
        await page.Host.LayoutAsync();

        page.Press(Key.A, RawInputModifiers.Control);
        page.Press(Key.Back);
        await page.Host.WaitAsync(() => page.Document.SearchText.Length == 0);
        await page.Host.LayoutAsync();

        Assert.That(page.Document.ActiveNode, Is.EqualTo(question));
        Assert.That(page.IsShown(question), Is.True, "The document must not be scrolled to its beginning");
        Assert.That(page.Focused, Is.EqualTo(box), "Another text can be typed at once");
    }

    [AvaloniaTest]
    public async Task SwitchedView_TakesFocusOfPreviousOne()
    {
        using var page = await OpenAsync();
        var question = page.Document.Package.Rounds[0].Themes[1].Questions[1];
        await page.NavigateAsync(question);
        await WaitForFocusAsync(page, page.FindNode(question)!);

        await page.ShowViewAsync(ViewMode.Flat);
        await WaitForFocusAsync(page, page.View.contentHost);
        page.Press(Key.Right);
        Assert.That(page.Document.ActiveNode, Is.EqualTo(question.OwnerTheme!.Questions[2]));

        await page.ShowViewAsync(ViewMode.TreeFull);
        await WaitForFocusAsync(page, page.View.contentHost);
        page.Press(Key.Down);
        Assert.That(page.Document.ActiveNode, Is.EqualTo(question.OwnerTheme.Questions[3]));

        page.View.toolbar.searchBox.Focus();
        await page.ShowViewAsync(ViewMode.Flat);
        Assert.That(page.Focused, Is.EqualTo(page.View.toolbar.searchBox), "Only the content is replaced");
    }

    [AvaloniaTest]
    public async Task ActivatedTab_ReturnsFocusToItsField()
    {
        using var page = await OpenAsync();
        var name = page.FindNode(page.Document.Package.Rounds[1])!.FindDescendant<TextBox>()!;
        page.Click(name);

        page.Host.Main.Open.Execute(TestPackages.CreateSimple());
        await page.Host.WaitAsync(() => page.Host.Main.ActiveDocument is { } document && document != page.Document);
        await page.Host.WaitAsync(() => page.Focused is TreeRowView); // The opened package
        Assert.That(name.IsFocused, Is.False);

        page.Window.Activate(page.Document);
        await page.Host.WaitAsync(() => name.IsFocused);
        page.Type("Новое ");
        Assert.That(name.Text, Does.Contain("Новое "));

        // The same with a dialog opened over the document
        page.Document.SelectThemes.Execute(null);
        await WaitForFocusAsync(page, page.View.dialogSurface);
        page.Window.SelectNextTab(1);
        await page.Host.LayoutAsync();
        Assert.That(page.View.dialogSurface.IsKeyboardFocusWithin, Is.False);
        page.Window.SelectNextTab(1);
        await WaitForFocusAsync(page, page.View.dialogSurface);
    }

    [AvaloniaTest]
    public async Task ReturnedFocus_DoesNotScroll()
    {
        using var page = await OpenAsync();
        page.Document.ExpandAll.Execute("True");
        await page.Host.WaitAsync(() => page.Document.Package.Rounds.All(round => round.Themes.All(theme => theme.IsExpanded)));
        await page.NavigateAsync(page.Document.Package.Rounds[0].Themes[0].Questions[0]);

        // The user looks at other questions. The active one stays far above
        var scroll = page.View.FindDescendant<TreeDocView>()!.scroll;
        page.Window.MouseWheel(page.View.contentHost.TranslatePoint(new Point(400, 200), page.Window)!.Value, new Vector(0, -20));
        await page.Host.LayoutAsync();
        var offset = scroll.Offset;
        Assert.That(offset.Y, Is.GreaterThan(500));

        page.Host.Main.Open.Execute(TestPackages.CreateSimple());
        await page.Host.WaitAsync(() => page.Host.Main.ActiveDocument is { } document && document != page.Document);
        page.Window.Activate(page.Document);
        await WaitForFocusAsync(page, page.View.contentHost);
        await page.Host.LayoutAsync();
        Assert.That(scroll.Offset, Is.EqualTo(offset), "The other tab");

        page.Document.SelectThemes.Execute(null);
        await WaitForFocusAsync(page, page.View.dialogSurface);
        page.Window.Width += 100; // The tree is measured without the focus, so the row of the active question disappears
        await page.Host.LayoutAsync();
        page.Press(Key.Escape);
        await page.Host.WaitAsync(() => page.View.page.IsEffectivelyEnabled);
        await page.Host.LayoutAsync();
        Assert.That(scroll.Offset, Is.EqualTo(offset), "The dialog");

        // The keyboard is never dead: an arrow returns to the active question
        page.Press(Key.Down);
        await WaitForFocusAsync(page, page.View.contentHost);
        await page.Host.WaitAsync(() => page.IsShown(page.Document.ActiveNode!));
    }

    /// <summary>
    /// A wizard adds questions while its tab is opened, a dialog can show another question. The returned focus must not activate the old node.
    /// </summary>
    [AvaloniaTest]
    public async Task NodeSelectedWithoutFocus_StaysActive([Values(ViewMode.TreeFull, ViewMode.Flat)] ViewMode mode)
    {
        using var page = await OpenAsync(mode);
        var themes = page.Document.Package.Rounds[0].Themes;
        await page.NavigateAsync(themes[0].Questions[0]);
        await WaitForFocusAsync(page, page.View.contentHost);

        page.Host.Main.Open.Execute(TestPackages.CreateSimple());
        await page.Host.WaitAsync(() => page.Host.Main.ActiveDocument is { } document && document != page.Document);
        await page.NavigateAsync(themes[1].Questions[1]);
        page.Window.Activate(page.Document);
        await WaitForFocusAsync(page, page.View.contentHost);
        await page.Host.WaitAsync(() => page.IsShown(themes[1].Questions[1]));
        Assert.That(page.Document.ActiveNode, Is.SameAs(themes[1].Questions[1]), "The other tab");

        page.Document.SelectThemes.Execute(null);
        await WaitForFocusAsync(page, page.View.dialogSurface);
        await page.NavigateAsync(themes[2].Questions[2]);
        page.Press(Key.Escape);
        await WaitForFocusAsync(page, page.View.contentHost);
        await page.Host.WaitAsync(() => page.IsShown(themes[2].Questions[2]));
        Assert.That(page.Document.ActiveNode, Is.SameAs(themes[2].Questions[2]), "The dialog");
    }

    [AvaloniaTest]
    public async Task ClosedDocument_LeavesFocusToStartPage()
    {
        using var page = await OpenAsync();
        await WaitForFocusAsync(page, page.View.contentHost);

        await page.Document.Close.ExecuteAsync(null);
        var startPage = page.Window.FindDescendant<StartPageView>()!;
        await WaitForFocusAsync(page, startPage);
        Assert.That(startPage.IsEffectivelyVisible, Is.True);
    }

    [AvaloniaTest]
    public async Task LongOperation_ReturnsFocus()
    {
        using var page = await OpenAsync();
        var name = page.FindNode(page.Document.Package.Rounds[1])!.FindDescendant<TextBox>()!;
        page.Click(name);

        page.Document.IsProgress = true;
        await page.Host.LayoutAsync();
        Assert.That(page.Focused, Is.Null, "Nothing can be edited");

        page.Document.IsProgress = false;
        await page.Host.WaitAsync(() => name.IsFocused);
    }

    [AvaloniaTest]
    public async Task ClosedSidePanel_ReturnsFocusToDocument()
    {
        using var page = await OpenAsync();
        page.Document.IsSideOpened = true;
        await page.Host.LayoutAsync();

        page.Click(page.View.FindDescendant<TextsStorageView>()!.addButton);
        await page.Host.WaitAsync(() => page.Focused is CardTextBox);
        page.Type("Иванов");

        page.Click(page.View.toolbar.sidePanelButton);
        await WaitForFocusAsync(page, page.View.contentHost);
        Assert.That(page.Document.Authors.Collection[0].Surname, Is.EqualTo("Иванов"), "The typed text is not lost");
    }
}
