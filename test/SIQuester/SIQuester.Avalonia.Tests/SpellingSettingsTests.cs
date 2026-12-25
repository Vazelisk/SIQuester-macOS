using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Tree;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Setting of spell checking in the application: usual start, start after a failure, computers without dictionaries.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class SpellingSettingsTests
{
    private FakeSpellingEngine _engine = null!;

    [SetUp]
    public void SetUp() => _engine = FakeSpellingEngine.Install();

    [TearDown]
    public void TearDown() => FakeSpellingEngine.Uninstall();

    private static async Task<CheckBox> OpenSettingsAsync(AppHost host)
    {
        host.Main.SetSettings.Execute(null);
        var view = await host.WaitForPageAsync<SettingsView>();
        await host.LayoutAsync();
        return view.Get<CheckBox>("spellingBox");
    }

    [AvaloniaTest]
    public async Task CheckBox_WorksAtOnce()
    {
        using var host = await TreeHost.StartAsync(TestPackages.CreateSimple(questions: 1));
        await host.App.WaitForDictionariesAsync();
        var question = host.Package.Rounds[0].Themes[0].Questions[0];
        (question.IsExpanded, question.Right[0]) = (true, "превет");
        NodeCommands.Show(host.Document, question);
        await host.LayoutAsync();

        var box = await OpenSettingsAsync(host.App);
        Assert.That((box.IsEffectivelyVisible, box.IsChecked, box.Content), Is.EqualTo((true, true, "Проверка правописания")));
        await host.App.ScreenshotAsync("spelling-settings");

        await new TestUser(host.App).ClickAsync(box);
        Assert.That((AppSettings.Default.SpellChecking, SpellingHost.Spelling.IsEnabled), Is.EqualTo((false, false)));
        Assert.That(await GetUnderlinedAnswerAsync(), Is.Empty);

        host.App.Main.SetSettings.Execute(null);
        await host.LayoutAsync();
        await new TestUser(host.App).ClickAsync(box);
        Assert.That(SpellingHost.Spelling.IsEnabled, Is.True);
        Assert.That(await GetUnderlinedAnswerAsync(), Is.EqualTo(new[] { "превет" }));

        async Task<string[]> GetUnderlinedAnswerAsync()
        {
            host.App.Window.Activate(host.Document);
            await host.LayoutAsync();
            var field = host.GetView(question).FindDescendant<AnswersView>()!.FindDescendant<TextBox>()!;
            await host.ClickAsync(field);
            await host.App.WaitForSpellingAsync();
            return SpellingHost.GetUnderlined(field);
        }
    }

    /// <summary>
    /// Dictionaries of the system terminated the application last time. Fields must work, and the user can try again.
    /// </summary>
    [AvaloniaTest]
    public async Task ApplicationTerminatedByDictionaries_StartsWithoutThem()
    {
        Directory.CreateDirectory(TestEnvironment.DataFolder);
        File.WriteAllBytes(Path.Combine(TestEnvironment.DataFolder, Path.GetFileName(SpellingService.MarkerFile)), [1]);

        using (var host = await TreeHost.StartAsync(TestPackages.CreateSimple(questions: 1)))
        {
            await host.App.WaitAsync(() => !AppSettings.Default.SpellChecking);
            var field = host.Find<TextBox>(host.Package, "nameBox");
            await host.ClickAsync(field);
            host.Type("превет ");
            await host.LayoutAsync(400);
            Assert.That((_engine.Requests.Count, SpellingHost.GetUnderlined(field).Length), Is.EqualTo((0, 0)));

            var box = await OpenSettingsAsync(host.App);
            Assert.That((box.IsEffectivelyVisible, box.IsChecked), Is.EqualTo((true, false)));
            await new TestUser(host.App).ClickAsync(box);
            await host.App.WaitForDictionariesAsync();
        }

        Assert.That(SettingsStorage.Load().SpellChecking, Is.True, "The choice of the user is saved");
    }

    [AvaloniaTest]
    public async Task Setting_IsHidden_WithoutDictionaries()
    {
        FakeSpellingEngine.Uninstall();
        using var host = await AppHost.StartAsync();
        var box = await OpenSettingsAsync(host);
        Assert.That(box.IsEffectivelyVisible, Is.False);
        Assert.That(AppSettings.Default.SpellChecking, Is.True, "The setting can be used on another computer");
    }

    [AvaloniaTest]
    public async Task Setting_Disappears_AfterFailure()
    {
        using var host = await AppHost.StartAsync();
        await host.WaitForDictionariesAsync();
        var box = await OpenSettingsAsync(host);
        Assert.That(box.IsEffectivelyVisible, Is.True);

        _engine.Requesting = _ => throw new InvalidOperationException("Broken dictionary");
        SpellingHost.Spelling.IsKnown("корова", SpellingLanguages.Russian);
        await host.LayoutAsync();
        Assert.That((box.IsEffectivelyVisible, AppSettings.Default.SpellChecking, host.Messages.Count), Is.EqualTo((false, true, 0)));
    }
}
