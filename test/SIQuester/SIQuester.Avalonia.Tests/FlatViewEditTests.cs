using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Flat;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;
using SIQuester.ViewModel;
using static SIQuester.Mac.Tests.FlatHost;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Fields of the package, rounds, themes and questions in the panel at the right side of tiles, size of the panel.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class FlatViewEditTests
{
    [AvaloniaTest]
    public async Task FixedPanel_ShowsEditorsOfSelectedNode()
    {
        using var host = await FlatHost.StartAsync(edit: EditMode.FixedPanel);

        await host.ClickAsync(host.Package);
        Assert.That(MainField(host.Panel).Text, Is.EqualTo("Тестовый пакет SIGame"));
        await host.App.ScreenshotAsync("flat-panel-package");

        await host.ClickAsync(host.Package.Rounds[1]);
        Assert.That(MainField(host.Panel).Text, Is.EqualTo("Финал"));
        Assert.That(Find<OptionPicker>(host.Panel).Value, Is.EqualTo(RoundTypes.Final));
        await host.App.ScreenshotAsync("flat-panel-round");

        await host.ClickAsync(host.Package.Rounds[0].Themes[1]);
        Assert.That(MainField(host.Panel).Text, Is.EqualTo("Контент вопросов"));
        await host.App.ScreenshotAsync("flat-panel-theme");

        await host.ClickAsync(host.Question(0, 1, 2));
        Assert.That(MainField(host.Panel).Text, Is.EqualTo("300"));
        await host.App.ScreenshotAsync("flat-panel-question");

        await host.ClickAsync(host.Question(0, 0, 8));
        Assert.That(host.Panel.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == "(пустой)" && text.IsEffectivelyVisible));
        await host.App.ScreenshotAsync("flat-panel-empty");

        AppSettings.Default.Edit = EditMode.None;
        await host.LayoutAsync();
        Assert.That(host.View.FindDescendant<NodeEditPanel>()!.IsEffectivelyVisible, Is.False);
        Assert.That(host.View.FindDescendant<NodeEditPanel>()!.Node, Is.Null, "Hidden editors must not consume time");
    }

    [AvaloniaTest]
    public async Task PackageFields_AreEdited()
    {
        using var host = await FlatHost.StartAsync(edit: EditMode.FixedPanel, height: 1100);
        await host.ClickAsync(host.Package);
        var (panel, package) = (host.Panel, host.Package.Model);

        TextBox field(string text) => panel.GetVisualDescendants().OfType<TextBox>().First(box => box.Text == text);

        async Task type(TextBox box, string text)
        {
            box.Focus();
            box.SelectAll();
            await host.TypeAsync(text);
        }

        await type(field("Группа, которая владеет пакетом"), "Клуб знатоков");
        host.Window.FlushEditing();
        Assert.That(package.Publisher, Is.EqualTo("Клуб знатоков"), "The text must be written before saving, without leaving the field");

        await type(field("12+"), "16+");
        await type(field("https://mysite.ru"), "@author");
        await type(field("5"), "8");
        host.View.FocusTiles();
        Assert.That((package.Restriction, package.ContactUri, package.Difficulty), Is.EqualTo(("16+", "@author", 8)));

        await host.ClickAsync(FindButton(panel, "Сегодня"));
        Assert.That(package.Date, Is.EqualTo(DateTime.Now.ToString("dd.MM.yyyy")));
        Assert.That(field(package.Date), Is.Not.Null);

        Find<OptionPicker>(panel).SelectedIndex = 1;
        Assert.That(package.Language, Is.EqualTo("en-US"));

        await ChooseLogoCommandAsync(host, "Удалить логотип");
        Assert.That(package.Logo, Is.Empty);

        await host.ClickAsync(Find<CheckBox>(panel));
        Assert.That(package.HasQualityControl, Is.False);

        for (var i = 0; i < 7; i++)
        {
            host.Undo();
        }

        await host.LayoutAsync();
        Assert.That((package.Publisher, package.Restriction, package.Language, package.Logo.Length > 0), Is.EqualTo(("Группа, которая владеет пакетом", "12+", "ru-RU", true)));
        Assert.That(field("12+"), Is.Not.Null, "Fields must follow undo");
    }

    [AvaloniaTest]
    public async Task QualityControl_StaysOff_WhenItIsRefused()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 1), edit: EditMode.FixedPanel);
        var content = host.Question(0, 0, 0).Parameters.First().Value.ContentValue!;
        content.Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Image, Value = "https://example.com/1.png" }));

        await host.ClickAsync(host.Package);
        var box = Find<CheckBox>(host.Panel);
        await host.ClickAsync(box);

        Assert.That(host.App.Messages, Has.Count.EqualTo(1));
        Assert.That(host.Package.HasQualityControl, Is.False);
        Assert.That(box.IsChecked, Is.False);

        content.RemoveAt(1);
        await host.ClickAsync(box);
        Assert.That(host.Package.HasQualityControl);
        Assert.That(box.IsChecked, Is.True);
    }

    [AvaloniaTest]
    public async Task PanelButtons_ChangeNode()
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 1, 3), edit: EditMode.FixedPanel);
        var question = host.Question(0, 0, 1);
        await host.ClickAsync(question);

        await host.ClickAsync(FindButton(host.Panel, "Сделать пустым"));
        Assert.That(question.Model.Price, Is.EqualTo(Question.InvalidPrice));
        Assert.That(host.AreTilesFocused, "Buttons must not take the focus");

        await host.ClickAsync(FindButton(host.Panel, "Сделать непустым"));
        Assert.That(question.Model.Price, Is.EqualTo(200));

        await host.ClickAsync(FindButton(host.Panel, "Удалить вопрос"));
        Assert.That(host.Package.Rounds[0].Themes[0].Questions, Has.Count.EqualTo(2));
        Assert.That(MainField(host.Panel).Text, Is.EqualTo("300"), "The next question is shown");

        host.Undo();
        host.Undo();
        host.Undo();
        Assert.That(host.Document.OperationsManager.Undo.CanBeExecuted, Is.False);
        Assert.That(question.Right[0], Is.EqualTo("R1T1Q2"));
    }

    private static async Task ChooseLogoCommandAsync(FlatHost host, string command)
    {
        await host.ClickAsync(Find<LogoEditor>(host.Panel).FindDescendant<Button>()!);
        await host.ClickAsync(host.Window.FindDescendant<MenuItem>(item => item.IsEffectivelyVisible && DocumentTestPage.GetTitle(item) == command)!);
    }

    [AvaloniaTest]
    public async Task Panel_KeepsItsWidth()
    {
        using var host = await FlatHost.StartAsync(edit: EditMode.FixedPanel);
        Assert.That(host.Panel.Bounds.Width, Is.EqualTo(400));

        var splitter = host.PointOf(Find<GridSplitter>(host.View, item => item.Name == "splitter"));
        await host.DragAsync(splitter, splitter.WithX(splitter.X - 300));
        Assert.That(host.Panel.Bounds.Width, Is.EqualTo(700).Within(8));
        var width = host.Panel.Bounds.Width;

        AppSettings.Default.Edit = EditMode.None;
        await host.LayoutAsync();
        AppSettings.Default.Edit = EditMode.FixedPanel;
        await host.LayoutAsync();
        Assert.That(host.Panel.Bounds.Width, Is.EqualTo(width));

        // Tiles stay visible in a small window, afterwards the selected width returns
        host.Window.Width = 760;
        await host.LayoutAsync();
        Assert.That(host.Panel.Bounds.Width, Is.LessThan(width));
        Assert.That(host.Panel.TranslatePoint(new Point(host.Panel.Bounds.Width, 0), host.Window)!.Value.X, Is.LessThanOrEqualTo(760));
        Assert.That(host.View.FindDescendant<ScrollViewer>(item => item.Name == "scroller")!.Bounds.Width, Is.GreaterThanOrEqualTo(150));
        host.Window.Width = 1400;
        await host.LayoutAsync();
        Assert.That(host.Panel.Bounds.Width, Is.EqualTo(width));
    }

    [AvaloniaTest]
    public async Task SelectedTile_StaysVisible_WhenPanelIsOpened([Values] FlatLayoutMode mode)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(1, 6, 24), FlatScale.Question, mode, width: 1300);
        var question = host.Question(0, 3, 21);
        host.Document.Navigate.Execute(question);
        await host.App.WaitAsync(() => host.Document.ActiveNode == question);
        await host.LayoutAsync();
        host.View.FocusTiles();

        await host.PressAsync(Key.Enter);
        await host.LayoutAsync();
        Assert.That(host.Panel.IsKeyboardFocusWithin);
        var hit = host.Window.InputHitTest(host.PointOf(host.Cell(question))) as Visual;
        Assert.That(hit.FindAncestor<FlatCellView>()?.Node, Is.EqualTo(question), "The panel must not cover the tile");
    }
}
