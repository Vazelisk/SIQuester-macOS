using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Services.Editing;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Moving of rounds, themes and questions.
/// </summary>
internal sealed class PackageItemMoverTests
{
    private static string GetXml(QDocument document)
    {
        using var stream = new MemoryStream();
        document.Document.SaveXml(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string[] Texts(ThemeViewModel theme) => [.. theme.Questions.Select(question => question.Right.FirstOrDefault() ?? "")];

    private static int[] Prices(ThemeViewModel theme) => [.. theme.Questions.Select(question => question.Model.Price)];

    private static Task<AppHost> StartAsync() => AppHost.StartAsync(TestPackages.CreateSimple(rounds: 2, themes: 2, questions: 5));

    [AvaloniaTest]
    public async Task Question_IsMovedForward_AndPricesStay()
    {
        using var host = await StartAsync();
        var theme = host.Document.Package.Rounds[0].Themes[0];
        var before = GetXml(host.Document);

        PackageItemMover.Move(theme.Questions[0], theme, 3);

        Assert.That(Texts(theme), Is.EqualTo(new[] { "R1T1Q2", "R1T1Q3", "R1T1Q1", "R1T1Q4", "R1T1Q5" }));
        Assert.That(Prices(theme), Is.EqualTo(new[] { 100, 200, 300, 400, 500 }));
        Assert.That(theme.Model.Questions.Select(question => question.Right[0]), Is.EqualTo(Texts(theme)), "The model must have the same order as the view");

        host.Document.OperationsManager.Undo.Execute(null);
        Assert.That(GetXml(host.Document), Is.EqualTo(before), "One undo must revert the whole move");
    }

    [AvaloniaTest]
    public async Task Question_KeepsItsPrice_WhenRecalculationIsOff()
    {
        using var host = await StartAsync();
        AppSettings.Default.ChangePriceOnMove = false;
        var round = host.Document.Package.Rounds[0];

        PackageItemMover.Move(round.Themes[0].Questions[4], round.Themes[1], 0);

        Assert.That(Prices(round.Themes[1]), Is.EqualTo(new[] { 500, 100, 200, 300, 400, 500 }));
        Assert.That(Prices(round.Themes[0]), Is.EqualTo(new[] { 100, 200, 300, 400 }));
    }

    [AvaloniaTest]
    public async Task Question_IsMovedToOtherTheme_AndProgressionContinues()
    {
        using var host = await StartAsync();
        var round = host.Document.Package.Rounds[0];

        PackageItemMover.Move(round.Themes[0].Questions[1], round.Themes[1], 5);

        Assert.That(Prices(round.Themes[1]), Is.EqualTo(new[] { 100, 200, 300, 400, 500, 600 }));
        Assert.That(Prices(round.Themes[0]), Is.EqualTo(new[] { 100, 200, 300, 400 }));
        Assert.That(Texts(round.Themes[1])[^1], Is.EqualTo("R1T1Q2"));
    }

    [AvaloniaTest]
    public async Task EmptyQuestion_StaysEmpty_AndDoesNotSpoilPrices()
    {
        using var host = await StartAsync();
        var theme = host.Document.Package.Rounds[0].Themes[0];
        theme.Questions[1].SwitchEmpty.Execute(null);

        PackageItemMover.Move(theme.Questions[0], theme, 5);

        Assert.That(Prices(theme), Is.EqualTo(new[] { Question.InvalidPrice, 100, 300, 400, 500 }));
    }

    [AvaloniaTest]
    public async Task Theme_And_Round_AreMoved()
    {
        using var host = await StartAsync();
        var package = host.Document.Package;
        var before = GetXml(host.Document);

        PackageItemMover.Move(package.Rounds[0].Themes[0], package.Rounds[1], 1);
        Assert.That(package.Rounds[1].Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "R2T1", "R1T1", "R2T2" }));
        Assert.That(Prices(package.Rounds[1].Themes[1]), Is.EqualTo(new[] { 200, 400, 600, 800, 1000 }));

        PackageItemMover.Move(package.Rounds[1], package, 0);
        Assert.That(package.Model.Rounds.Select(round => round.Name), Is.EqualTo(new[] { "R2", "R1" }));

        host.Document.OperationsManager.Undo.Execute(null);
        host.Document.OperationsManager.Undo.Execute(null);
        Assert.That(GetXml(host.Document), Is.EqualTo(before));
    }

    /// <summary>
    /// The first round must stay the cheapest one, whatever round is moved there.
    /// </summary>
    [AvaloniaTest]
    public async Task Round_IsMoved_AndPricesStay([Values(0, 1, 2)] int from, [Values(0, 1, 2, 3)] int to)
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(rounds: 3, themes: 2, questions: 3));
        var package = host.Document.Package;
        package.Rounds.Add(new RoundViewModel(new Round { Name = "Финал", Type = RoundTypes.Final, Themes = { new Theme { Name = "Ф", Questions = { TestPackages.CreateQuestion(0, "Вопрос", "Ответ") } } } }));
        package.Rounds[2].Themes[1].Questions.RemoveAt(2);
        var before = GetXml(host.Document);
        var name = package.Rounds[from].Model.Name;

        if (PackageItemMover.Move(package.Rounds[from], package, to) == null)
        {
            Assert.That(to, Is.EqualTo(from).Or.EqualTo(from + 1));
            return;
        }

        Assert.That(package.Rounds[to > from ? to - 1 : to].Model.Name, Is.EqualTo(name));
        Assert.That(package.Rounds.Select(round => Prices(round.Themes[0])), Is.EqualTo(new int[][] { [100, 200, 300], [200, 400, 600], [300, 600, 900], [0] }));

        host.Document.OperationsManager.Undo.Execute(null);
        Assert.That(GetXml(host.Document), Is.EqualTo(before));
    }

    [AvaloniaTest]
    public async Task Theme_IsMovedInsideItsRound_AndPricesStay()
    {
        using var host = await StartAsync();
        var themes = host.Document.Package.Rounds[0].Themes;

        foreach (var question in themes.SelectMany(theme => theme.Questions))
        {
            question.Model.Price /= 10; // The author has set his own prices
        }

        PackageItemMover.Move(themes[0], themes[0].OwnerRound!, 2);
        Assert.That(themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "R1T2", "R1T1" }));
        Assert.That(themes.Select(Prices), Is.All.EqualTo(new[] { 10, 20, 30, 40, 50 }));
    }

    [AvaloniaTest]
    public async Task MoveToTheSamePlace_ChangesNothing()
    {
        using var host = await StartAsync();
        var theme = host.Document.Package.Rounds[0].Themes[0];

        Assert.That(PackageItemMover.Move(theme.Questions[2], theme, 2), Is.Null);
        Assert.That(PackageItemMover.Move(theme.Questions[2], theme, 3), Is.Null);
        Assert.That(PackageItemMover.Move(theme, theme, 0), Is.Null);
        Assert.That(host.Document.Changed, Is.False);
    }

    [AvaloniaTest]
    public async Task Media_IsKept_WhenQuestionIsMoved()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var package = host.Document.Package;
        var images = host.Document.Images.Files.Select(file => file.Model.Name).ToArray();
        var question = package.Rounds[0].Themes[1].Questions.First(q => q.Model.GetContent().Any(item => item.Type == "image"));

        PackageItemMover.Move(question, package.Rounds[0].Themes[0], 0);

        Assert.That(host.Document.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(images));
    }

    [AvaloniaTest]
    public async Task Question_IsMovedToOtherPackage_WithMedia()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var source = host.Document;
        host.Main.Open.Execute(TestPackages.CreateSimple(1, 1, 2));
        await host.WaitAsync(() => host.Main.ActiveDocument != null && host.Main.ActiveDocument != source);
        var target = host.Document;

        var question = source.Package.Rounds[0].Themes[1].Questions.First(q => q.Model.GetContent().Any(item => item.Type == "image"));
        var image = question.Model.GetContent().First(item => item.Type == "image").Value;
        var count = source.QuestionCount;

        PackageItemMover.Move(question, target.Package.Rounds[0].Themes[0], 1);

        Assert.That(target.Images.Files.Select(file => file.Model.Name), Does.Contain(image));
        Assert.That(target.QuestionCount, Is.EqualTo(3));
        Assert.That(source.QuestionCount, Is.EqualTo(count - 1));

        // Every document has its own undo step
        target.OperationsManager.Undo.Execute(null);
        source.OperationsManager.Undo.Execute(null);
        Assert.That(target.QuestionCount, Is.EqualTo(2));
        Assert.That(target.Images.Files, Is.Empty);
        Assert.That(source.QuestionCount, Is.EqualTo(count));
    }
}
