using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Workspaces.Dialogs;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Dialogs shown over the document: export, theme selection, question preview.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class DocumentDialogTests
{
    [AvaloniaTest]
    public async Task Dialog_CoversDocument()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        page.Document.SelectThemes.Execute(null);
        await page.Host.LayoutAsync();
        await page.Host.ScreenshotAsync("document-dialog");

        Assert.That(page.View.dialogTitle.Text, Is.EqualTo(((WorkspaceViewModel)page.Document.Dialog!).Header));
        Assert.That(page.IsReachable(page.View.toolbar.saveButton), Is.False);
        Assert.That(page.View.toolbar.searchBox.Focus(), Is.False, "The document must not get the focus");

        page.Click(page.View.closeDialogButton);
        Assert.That(page.Document.Dialog, Is.Null);
        await page.Host.LayoutAsync();
        Assert.That(page.View.dialogLayer.IsVisible, Is.False);
        Assert.That(page.IsReachable(page.View.toolbar.saveButton), Is.True);
    }

    [AvaloniaTest]
    public async Task Dialogs_TakeFocusAndReturnIt([Values(1280, 760)] int width)
    {
        using var page = await DocumentTestPage.OpenDemoAsync(width, 600);
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[0];
        await page.NavigateAsync(question);
        var row = page.FindNode(question)!;
        await page.Host.WaitAsync(() => row.IsFocused);

        foreach (var (open, type) in new (Action, Type)[]
        {
            (() => page.Click(page.View.toolbar.exportButton), typeof(ExportViewModel)),
            (() => page.Document.SelectThemes.Execute(null), typeof(SelectThemesViewModel)),
            (() => page.Click(DocumentTestPage.FindButton(page.View.contextToolbar.nodeRow, "Предпросмотр вопроса")), typeof(QuestionPlayViewModel)),
        })
        {
            open();
            Assert.That(page.Document.Dialog, Is.InstanceOf(type));
            await page.Host.WaitAsync(() => page.View.dialogContent.IsKeyboardFocusWithin);
            await page.Host.ScreenshotAsync($"dialog-{type.Name}-{width}");

            PageLayout.AssertNothingIsCut(page.View.dialogSurface);
            Assert.That(page.View.dialogContent.Bounds.Width, Is.GreaterThan(page.View.Bounds.Width * 0.9));
            Assert.That(page.View.dialogContent.Bounds.Height, Is.GreaterThan(page.View.Bounds.Height * 0.8));

            for (var i = 0; i < 15; i++)
            {
                page.Press(Key.Tab);
                Assert.That(page.View.dialogSurface.IsKeyboardFocusWithin, Is.True, "The focus must not leave the dialog");
            }

            page.Press(Key.Escape);
            Assert.That(page.Document.Dialog, Is.Null);
            await page.Host.WaitAsync(() => page.Focused == row);
        }
    }

    [AvaloniaTest]
    public async Task Dialog_ProtectsDocumentFromShortcuts()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        var question = page.Document.Package.Rounds[0].Themes[0].Questions[1];
        page.Document.Package.Model.Name = "Изменено";
        page.Document.ActiveNode = question;
        page.Document.SelectThemes.Execute(null);
        await page.Host.LayoutAsync();
        page.View.dialogSurface.Focus();
        var xml = page.GetXml();

        page.Press(Key.Delete);
        page.Press(Key.Z, RawInputModifiers.Control);
        page.Press(Key.X, RawInputModifiers.Control);
        page.Press(Key.Enter, RawInputModifiers.Control);
        page.Window.DeleteActive();
        page.Window.Cut();
        page.Window.Undo();

        Assert.That(page.GetXml(), Is.EqualTo(xml));
    }

    [AvaloniaTest]
    public async Task Dialog_ShowsItsErrors()
    {
        using var page = await DocumentTestPage.OpenAsync(TestPackages.CreateSimple());
        page.Document.SelectThemes.Execute(null);
        var dialog = (WorkspaceViewModel)page.Document.Dialog!;

        dialog.OnError(new InvalidOperationException("Ошибка окна"));
        Assert.That(page.Host.Messages, Is.EqualTo(new[] { "Ошибка окна" }));

        page.Document.Dialog = null;
        dialog.OnError(new InvalidOperationException("Ошибка закрытого окна"));
        Assert.That(page.Host.Messages, Has.Count.EqualTo(1));
    }
}
