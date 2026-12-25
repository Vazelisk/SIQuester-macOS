using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Validation;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Tree;
using System.Diagnostics;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Real packages and real dictionaries. False alarms must be rare, otherwise the user stops looking at underlined words.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class SpellingPackagesTests
{
    [SetUp]
    public void SetUp() => WindowsSpellingEngine.Install();

    [TearDown]
    public void TearDown() => FakeSpellingEngine.Uninstall();

    [AvaloniaTest]
    [TestCase("SIGameTestNew.siq")]
    [TestCase("full.siq")]
    [TestCase("draft.siq")]
    public async Task CorrectPackage_HasAlmostNoMisprints(string name)
    {
        using var host = await AppHost.StartAsync(name == "SIGameTestNew.siq" ? TestEnvironment.CopyPackage(TestEnvironment.DemoPackage) : ToolInput.GetSample(name));
        await host.WaitForDictionariesAsync();

        PackageTools.OpenValidation(host.Document);
        var viewModel = (ValidationViewModel)host.Window.OwnedWindows.OfType<ValidationWindow>().Single().DataContext!;
        var watch = Stopwatch.StartNew();
        var usualTime = TimeSpan.Zero;
        viewModel.PropertyChanged += (_, e) => usualTime = usualTime == default && e.PropertyName == nameof(ValidationViewModel.Rows) ? watch.Elapsed : usualTime;
        await host.WaitAsync(() => !viewModel.IsBusy);

        var words = viewModel.Rows.OfType<ValidationFindingRow>().Select(row => row.Finding).Where(finding => finding.UnknownWord != null).Select(finding => finding.UnknownWord!.Word).ToArray();
        TestContext.Out.WriteLine($"{name}: usual results after {usualTime.TotalMilliseconds:0} ms, spelling after {watch.ElapsedMilliseconds} ms, unknown words: {string.Join(", ", words)}");
        Assert.That(words, Has.Length.LessThanOrEqualTo(3));
    }

    /// <summary>
    /// The user makes several misprints and corrects one of them.
    /// </summary>
    [AvaloniaTest]
    public async Task Misprints_AreFoundAndCorrected()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(questions: 1), 1100, 700);
        await host.App.WaitForDictionariesAsync();
        var question = host.Package.Rounds[0].Themes[0].Questions[0];
        question.IsExpanded = true;
        NodeCommands.Show(host.Document, question);
        await host.LayoutAsync();

        var box = host.GetView(question).FindDescendant<ContentItemView>()!.TextBox!;
        await host.ClickAsync(box);
        host.App.Window.SelectAll();
        host.Type("Назовите филльм Кристофера Нолана, в котором герой не помнит, что было вчера. Его снемали двадцать пять дней. The film is called \"Memento\", it was a succes. ");
        await host.App.WaitForSpellingAsync();
        Assert.That(SpellingHost.GetUnderlined(box), Is.EqualTo(new[] { "филльм", "снемали", "succes" }));

        var menu = await host.App.OpenMenuAsync(box, "снемали");
        TestContext.Out.WriteLine(string.Join(", ", menu));
        Assert.That(menu, Does.Contain("снимали"));
        await host.ScreenshotAsync("spelling-real");
        await host.App.ClickMenuAsync(host.App.Window, "снимали");
        Assert.That(question.Model.GetText(), Does.Contain("Его снимали двадцать пять дней."));
        await host.App.WaitForSpellingAsync();
        Assert.That(SpellingHost.GetUnderlined(box), Is.EqualTo(new[] { "филльм", "succes" }));
    }
}
