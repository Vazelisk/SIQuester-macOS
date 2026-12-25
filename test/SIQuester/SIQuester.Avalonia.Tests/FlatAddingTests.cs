using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Flat;
using SIQuester.Model;
using SIQuester.ViewModel;
using static SIQuester.Mac.Tests.FlatHost;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Adding of rounds, themes, questions and their fields.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatAddingTests
{
    private static async Task AddAsync(FlatHost host, IItemViewModel node)
    {
        var cell = host.View.GetVisualDescendants().OfType<AddCellView>().Single(item => item.Node == node);
        cell.BringIntoView();
        await host.LayoutAsync();
        await host.ClickAsync(cell.FindDescendant<Button>()!);
        await host.LayoutAsync();
    }

    [AvaloniaTest]
    public async Task AddButtons_CreateItems_AndFocusThem()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 1), edit: EditMode.FixedPanel);
        var before = host.GetXml();

        await AddAsync(host, host.Package);
        var round = host.Package.Rounds[1];
        Assert.That(host.Document.ActiveNode, Is.EqualTo(round));
        Assert.That(host.FocusedElement, Is.EqualTo(MainField(host.Panel)), "The name can be typed at once");
        await host.TypeAsync("Второй");

        await AddAsync(host, round);
        Assert.That(round.Model.Name, Is.EqualTo("Второй"));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(round.Themes[0]));
        Assert.That(host.FocusedElement, Is.EqualTo(MainField(host.Panel)));
        await host.TypeAsync("Музыка");
        await host.PressAsync(Key.Enter);
        Assert.That(round.Themes[0].Model.Name, Is.EqualTo("Музыка"));

        await AddAsync(host, round.Themes[0]);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(round.Themes[0].Questions[0]));
        Assert.That(round.Themes[0].Questions[0].Model.Price, Is.EqualTo(200));
        Assert.That(QDocument.ActivatedObject, Is.Null);
        Assert.That(host.Panel.IsKeyboardFocusWithin, "The new question can be typed at once");

        for (var i = 0; i < 5; i++)
        {
            host.Undo();
        }

        await host.LayoutAsync();
        Assert.That(host.GetXml(), Is.EqualTo(before));
        Assert.That(host.Document.ActiveNode, Is.EqualTo(host.Package.Rounds[0]), "The closest existing node is selected");
    }

    [AvaloniaTest]
    public async Task ReadingMode_ShowsPanel_OnlyWhenFieldIsAdded()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 1));
        var theme = host.Package.Rounds[0].Themes[0];
        await host.ClickAsync(theme);

        // Cmd+Enter adds a question, the user goes on with tiles
        await host.PressAsync(Key.Enter, RawInputModifiers.Control);
        Assert.That(host.Document.ActiveNode, Is.EqualTo(theme.Questions[1]));
        Assert.That(AppSettings.Default.Edit, Is.EqualTo(EditMode.None));
        Assert.That(QDocument.ActivatedObject, Is.Null, "Otherwise another editor could take the focus later");
        Assert.That(host.AreTilesFocused);

        // A command of the toolbar adds a field: it would be invisible without the panel
        theme.Questions[1].AddAuthors.Execute(null);
        await host.LayoutAsync();
        Assert.That(AppSettings.Default.Edit, Is.EqualTo(EditMode.FixedPanel));
        Assert.That(QDocument.ActivatedObject, Is.Null);
        Assert.That(host.Panel.IsKeyboardFocusWithin);
        await host.TypeAsync("Иван Петров");
        host.View.FocusTiles();
        Assert.That(theme.Questions[1].Info.Authors, Is.EqualTo(new[] { "Иван Петров" }));
    }

    [AvaloniaTest]
    public async Task Question_IsAdded_AtTheLargestScale([Values] FlatLayoutMode mode)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 5), FlatScale.Question, mode, EditMode.FixedPanel);
        await AddAsync(host, host.Package.Rounds[0].Themes[0]);
        Assert.That(host.View.FindCell(host.Question(0, 0, 5)), Is.Not.Null);
    }
}
