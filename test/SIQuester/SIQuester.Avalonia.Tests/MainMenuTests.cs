using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Sidebar;
using SIQuester.Mac.Views.Tree;
using System.Reflection;

namespace SIQuester.Mac.Tests;

/// <summary>
/// State of the system menu.
/// </summary>
internal sealed class MainMenuTests
{
    /// <summary>
    /// The menu with the application name is available while a tool blocks the main window.
    /// </summary>
    [AvaloniaTest]
    public async Task SettingsAreNotOpened_UnderDialog()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var user = new TestUser(host);
        PackageTools.OpenBulkEdit(host.Document);
        await host.LayoutAsync(300);
        Assert.That(user.Window.IsDialog, Is.True);

        await user.PressAsync(Key.OemComma, command: true);
        Assert.That(host.Main.DocList, Has.Count.EqualTo(1));

        user.Window.Close();
        await host.LayoutAsync(200);
        await user.PressAsync(Key.OemComma, command: true);
        Assert.That(host.Main.DocList, Has.Count.EqualTo(2));
    }

    [AvaloniaTest]
    public async Task MenuItems_AreDisabled_WhileDialogCoversDocument()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var items = NativeMenu.GetMenu(host.Window)!.Items.OfType<NativeMenuItem>().SelectMany(menu => menu.Menu!.Items.OfType<NativeMenuItem>()).ToArray();
        bool IsEnabled(string header) => items.Single(item => item.Header == header).IsEnabled;
        Assert.That(IsEnabled("Проверить пакет…"), Is.True);

        host.Document.ExportDinabank.Execute(null);
        await host.LayoutAsync();
        Assert.That((IsEnabled("Проверить пакет…"), IsEnabled("Сохранить"), IsEnabled("Найти в пакете")), Is.EqualTo((false, true, true)));

        host.Window.CloseActive();
        await host.LayoutAsync();
        Assert.That(host.Document.Dialog, Is.Null);
        Assert.That(IsEnabled("Проверить пакет…"), Is.True);

        host.Window.CloseActive();
        await host.LayoutAsync();
        Assert.That(IsEnabled("Проверить пакет…"), Is.False, "There is no document");
    }

    /// <summary>
    /// Buttons of toolbars cannot be reached from the keyboard, so the menu contains commands of the active node.
    /// </summary>
    [AvaloniaTest]
    public async Task NodeMenu_ExecutesCommandsOfActiveNode()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(1, 1, 3));
        var menu = NativeMenu.GetMenu(host.Window)!.Items.OfType<NativeMenuItem>().Single(item => item.Header == "Элемент").Menu!;
        NativeMenuItem[] items = [.. GetItems(menu)];
        NativeMenuItem Item(string header) => items.Single(item => item.Header == header);

        host.Document.Navigate.Execute(host.Document.Package);
        await host.LayoutAsync();
        Assert.That(items.Where(item => item.IsEnabled && item.Menu == null).Select(item => item.Header), Is.EqualTo(new[] { "Добавить вложенный элемент", "Источники", "Комментарии" }), "The package has an author");

        var theme = host.Document.Package.Rounds[0].Themes[0];
        var question = theme.Questions[1];
        host.Document.Navigate.Execute(question);
        await host.LayoutAsync();
        Assert.That(string.Join(", ", items.Where(item => !item.IsEnabled).Select(item => item.Header)), Is.Empty);

        await ExecuteAsync("Число");
        Assert.That(question.Parameters.AnswerType, Is.EqualTo(StepParameterValues.SetAnswerTypeType_Number));
        await ExecuteAsync("Для всех");
        Assert.That(question.TypeName, Is.EqualTo(QuestionTypes.ForAll));
        Assert.That(items.Where(item => item.IsChecked).Select(item => item.Header), Is.EqualTo(new[] { "Для всех", "Число" }));

        await ExecuteAsync("Авторы");
        Assert.That(question.Info.Authors, Has.Count.EqualTo(1));
        Assert.That(Item("Авторы").IsEnabled, Is.False, "They have been already added");

        await ExecuteAsync("Переместить ниже");
        Assert.That(theme.Questions.Select(item => item.Model.Right[0]), Is.EqualTo(new[] { "R1T1Q1", "R1T1Q3", "0" }));
        Assert.That(Item("Переместить ниже").IsEnabled, Is.False);

        async Task ExecuteAsync(string header)
        {
            ((INativeMenuItemExporterEventsImplBridge)Item(header)).RaiseClicked();
            await host.LayoutAsync();

            // The system does it before the menu is shown
            typeof(NativeMenu).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic).Single(method => method.Name.EndsWith("RaiseNeedsUpdate")).Invoke(menu, null);
        }
    }

    [AvaloniaTest]
    public async Task Duplicate_WorksForNodesAndPictures()
    {
        using var host = await AppHost.StartAsync(EditorHost.CreateFrames());
        var user = new TestUser(host);
        var theme = host.Document.Package.Rounds[0].Themes[0];
        host.Document.Navigate.Execute(theme.Questions[0]);
        await host.LayoutAsync();

        await user.PressAsync(Key.D, command: true);
        Assert.That(theme.Questions, Has.Count.EqualTo(3));
        await user.PressAsync(Key.Z, command: true);
        Assert.That(theme.Questions, Has.Count.EqualTo(2));
    }

    /// <summary>
    /// The item is enabled while a field of the question is being edited, so it must work. The typed text belongs to the copy too.
    /// </summary>
    [AvaloniaTest]
    public async Task Duplicate_WorksWhileTextIsEdited()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple());
        var user = new TestUser(host.App);
        var theme = host.Package.Rounds[0].Themes[0];
        NodeCommands.Show(host.Document, theme.Questions[0]);
        theme.Questions[0].IsExpanded = true;
        await host.LayoutAsync(200);
        var answer = host.GetView(theme.Questions[0]).FindDescendant<AnswersView>()!.FindDescendant<TextBox>()!;
        await host.ClickAsync(answer);
        answer.SelectAll();
        await user.TypeAsync("Новый ответ");

        await user.PressAsync(Key.D, command: true);
        Assert.That(theme.Questions.Select(question => question.Model.Right[0]), Is.EqualTo(new[] { "Новый ответ", "Новый ответ", "R1T1Q2", "R1T1Q3" }));
        Assert.That(host.Document.ActiveNode, Is.SameAs(theme.Questions[1]));
        await user.PressAsync(Key.Z, command: true);
        Assert.That(theme.Questions, Has.Count.EqualTo(3));
    }

    /// <summary>
    /// The user works in the search field or in the list of files: the question which is selected in the package must not be touched.
    /// </summary>
    [AvaloniaTest]
    public async Task Duplicate_DoesNothingOutsideOfPackage([Values] bool isSearch)
    {
        using var host = await TreeHost.StartAsync(await TestImages.CreatePackageAsync(("1.png", TestPackages.Picture)));
        var user = new TestUser(host.App);
        var theme = host.Package.Rounds[0].Themes[0];
        NodeCommands.Show(host.Document, theme.Questions[0]);

        if (isSearch)
        {
            await user.PressAsync(Key.F, command: true);
        }
        else
        {
            (host.Document.SideIndex, host.Document.IsSideOpened) = (2, true);
            await host.LayoutAsync(600);
            var panel = host.App.Window.FindDescendant<SidePanelView>()!;
            await user.ClickAsync(panel.GetVisualDescendants().OfType<ListBoxItem>().Last(item => item.IsEffectivelyVisible));
            Assert.That((host.Focused as Visual).FindAncestor<SidePanelView>(), Is.Not.Null);
        }

        await host.LayoutAsync(200);
        await user.PressAsync(Key.D, command: true);
        Assert.That(theme.Questions, Has.Count.EqualTo(1));
    }

    private static IEnumerable<NativeMenuItem> GetItems(NativeMenu menu)
    {
        foreach (var item in menu.Items.OfType<NativeMenuItem>().Where(item => item is not NativeMenuItemSeparator))
        {
            yield return item;

            foreach (var nested in item.Menu == null ? [] : GetItems(item.Menu))
            {
                yield return nested;
            }
        }
    }
}
