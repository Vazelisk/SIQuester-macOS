using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Validation;
using SIQuester.Mac.Views.Tree;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// "Перейти" from the package check to a text in tiles.
/// </summary>
internal sealed class FoundTextTests
{
    [AvaloniaTest]
    public async Task Backspace_CorrectsFoundText_InAnyEditMode([Values] EditMode mode)
    {
        using var host = await FlatHost.StartAsync(TestPackages.CreateSimple(questions: 5), edit: mode);
        var theme = host.Package.Rounds[0].Themes[0];
        var item = NodeCommands.GetBody(theme.Questions[2])![0];
        var text = item.Model.Value;
        await host.ClickAsync(theme.Questions[0]);
        DocumentNavigator.GetNavigation(host.Document, item, true)!();
        await host.LayoutAsync(600);
        await new TestUser(host.App).PressAsync(Key.Back);
        await host.ClickAsync(theme.Questions[0]);
        Assert.That((theme.Questions.Count, item.Model.Value), Is.EqualTo((5, text[..^1])));
    }
}
