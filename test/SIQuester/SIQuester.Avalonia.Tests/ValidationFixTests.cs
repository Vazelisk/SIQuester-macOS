using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Mac.Tools.Validation;
using SIQuester.ViewModel;
using SkiaSharp;
using System.IO.Compression;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Automatic corrections of the package.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ValidationFixTests
{
    private static readonly byte[] Picture = TestImages.Create(64, 64, SKEncodedImageFormat.Png);
    private static readonly byte[] OtherPicture = TestImages.Create(64, 64, SKEncodedImageFormat.Png, seed: 2);

    private static async Task<AppHost> StartAsync(params (string Name, byte[] Data)[] files) =>
        await AppHost.StartAsync(await TestImages.CreatePackageAsync(files));

    private static ThemeViewModel GetTheme(AppHost host) => host.Document.Package.Rounds[0].Themes[0];

    private static string[] GetNames(QDocument document) => [.. document.Images.Files.Select(file => file.Name).Order(StringComparer.Ordinal)];

    private static IReadOnlyList<Finding> Check(QDocument document)
    {
        using var snapshot = PackageSnapshot.Create(document);
        return PackageValidator.Check(snapshot).Findings;
    }

    /// <summary>
    /// Checks the document and corrects problems found by the rule (or all of them).
    /// </summary>
    private static int Fix(QDocument document, string? ruleId = null)
    {
        using var snapshot = PackageSnapshot.Create(document);
        var findings = PackageValidator.Check(snapshot).Findings.Where(finding => ruleId == null || finding.RuleId == ruleId).ToArray();
        Assert.That(findings.Where(finding => finding.Fix != null), Is.Not.Empty);
        return PackageFixer.Fix(document, snapshot, findings);
    }

    [AvaloniaTest]
    public async Task Placement_IsCorrected()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var document = host.Document;
        var item = GetTheme(host).OwnerRound!.Themes[1].Questions.SelectMany(question => question.GetContent()).First(item => item.Model.Type == ContentTypes.Audio);
        item.Model.Placement = ContentPlacements.Screen;
        var before = PackageAssert.GetXml(document);

        Assert.That(Fix(document, "I03"), Is.EqualTo(1));

        Assert.That(item.Model.Placement, Is.EqualTo(ContentPlacements.Background));
        PackageAssert.IsSingleStep(document, before);
        Assert.That(Check(document).Select(finding => finding.RuleId), Has.No.Member("I03"));
    }

    [AvaloniaTest]
    public async Task Identifier_IsCreated()
    {
        using var host = await StartAsync(("1.png", Picture));
        var document = host.Document;
        document.Package.Model.ID = "";
        var before = PackageAssert.GetXml(document);

        Assert.That(Fix(document, "P04"), Is.EqualTo(1));

        Assert.That(Guid.TryParse(document.Package.Model.ID, out _), Is.True);
        Assert.That(document.Changed, Is.True);
        PackageAssert.IsSingleStep(document, before);
        await PackageAssert.IsSavedAsync(host);
    }

    [AvaloniaTest]
    public async Task Options_AreSorted()
    {
        using var host = await StartAsync(("1.png", Picture));
        var document = host.Document;
        var question = GetTheme(host).Questions[0];
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        var options = question.AnswerOptions!.GroupValue!;

        foreach (var option in options)
        {
            option.Value.ContentValue![0].Model.Value = $"Вариант {option.Key}";
        }

        question.Right[0] = "B";
        (options[0], options[3]) = (options[3], options[0]);
        Assert.That(options.Select(option => option.Key), Is.EqualTo(new[] { "D", "B", "C", "A" }));
        var before = PackageAssert.GetXml(document);

        Assert.That(Fix(document, "Q14"), Is.EqualTo(1));

        Assert.That(question.Model.Parameters[QuestionParameterNames.AnswerOptions].GroupValue!.Keys, Is.EqualTo(new[] { "A", "B", "C", "D" }));
        Assert.That(options.Select(option => option.Value.ContentValue![0].Model.Value), Is.EqualTo(new[] { "Вариант A", "Вариант B", "Вариант C", "Вариант D" }));
        Assert.That(question.Right[0], Is.EqualTo("B"));
        PackageAssert.IsSingleStep(document, before);
        await PackageAssert.IsSavedAsync(host);
    }

    /// <summary>
    /// For the game an empty right answer means that any answer is right, see AnswerChecker.IsAnswerRight in SICore.
    /// </summary>
    [AvaloniaTest]
    public async Task EmptyAnswers_AreRemoved()
    {
        using var host = await StartAsync(("1.png", Picture));
        var document = host.Document;
        var question = GetTheme(host).Questions[0];
        question.Right[0] = "";
        question.Right.Add("Пушкин");
        question.Right.Add(" ");
        var before = PackageAssert.GetXml(document);

        Assert.That(Fix(document, "Q15"), Is.EqualTo(1));

        Assert.That(question.Right, Is.EqualTo(new[] { "Пушкин" }));
        PackageAssert.IsSingleStep(document, before);
        Assert.That(Check(document).Select(finding => finding.RuleId), Has.No.Member("Q15"));
        Assert.That(Notions.Notion.AnswerValidatingCommon2("Любой ответ", ""), Is.EqualTo(1), "The game compares answers with this function");
    }

    /// <summary>
    /// The command has been chosen by mistake: the game would show an empty screen instead of the answer.
    /// </summary>
    [AvaloniaTest]
    public async Task EmptyComplexAnswer_IsRemoved()
    {
        using var host = await StartAsync(("1.png", Picture));
        var document = host.Document;
        var question = GetTheme(host).Questions[0];
        question.AddComplexAnswer.Execute(null);
        var before = PackageAssert.GetXml(document);
        Assert.That(Check(document).Select(finding => (finding.RuleId, finding.Message)), Has.Member(("Q02", "Сложный ответ пуст")));

        Assert.That(Fix(document, "Q02"), Is.EqualTo(1));

        Assert.That(question.Parameters.HasComplexAnswer, Is.False);
        PackageAssert.IsSingleStep(document, before);
        Assert.That(Check(document).Select(finding => finding.RuleId), Has.No.Member("Q02"));
    }

    [AvaloniaTest]
    public async Task UnusedAndIdenticalFiles_AreRemoved()
    {
        using var host = await StartAsync(("a.png", Picture), ("b.png", Picture), ("c.png", OtherPicture), ("unused.png", OtherPicture));
        var document = host.Document;
        document.Package.Model.Logo = "@b.png";
        var before = PackageAssert.GetXml(document);

        Assert.That(Fix(document, "I11"), Is.EqualTo(2), "The unused copy must be removed only once");

        Assert.That(GetNames(document), Is.EqualTo(new[] { "a.png", "c.png" }));
        Assert.That(GetTheme(host).Questions.Select(question => question.Model.GetContent().First().Value), Is.EqualTo(new[] { "a.png", "a.png", "c.png" }));
        Assert.That(document.Package.Model.Logo, Is.EqualTo("@a.png"));
        PackageAssert.IsSingleStep(document, before);
        await PackageAssert.IsSavedAsync(host);
    }

    [AvaloniaTest]
    public async Task Names_AreCorrected_TogetherWithReferences()
    {
        var decomposed = "йод.png".Normalize(NormalizationForm.FormD);

        using var host = await StartAsync((decomposed, Picture), ("что?.png", OtherPicture), ("что_.png", TestPackages.Picture));
        var document = host.Document;
        document.Package.Model.Logo = "@что?.png";
        var before = PackageAssert.GetXml(document);

        Assert.That(Fix(document, "I10"), Is.EqualTo(2));

        Assert.That(GetNames(document), Is.EqualTo(new[] { "йод.png", "что_.png", "что__0.png" }), "The existing name must not be taken");
        Assert.That(GetTheme(host).Questions.Select(question => question.Model.GetContent().First().Value), Is.EqualTo(new[] { "йод.png", "что__0.png", "что_.png" }));
        Assert.That(document.Package.Model.Logo, Is.EqualTo("@что__0.png"));
        PackageAssert.IsSingleStep(document, before);
        await PackageAssert.IsSavedAsync(host);

        using var archive = ZipFile.OpenRead(document.Path);
        Assert.That(archive.Entries.Select(entry => Uri.UnescapeDataString(entry.FullName)), Is.EquivalentTo(new[] { "content.xml", "Images/йод.png", "Images/что_.png", "Images/что__0.png" }));
        Assert.That(Check(document).Where(finding => finding.Severity != Severity.Info), Is.Empty);
    }

    [AvaloniaTest]
    public async Task Reference_WithOtherCharacters_IsRestored()
    {
        // The file has been archived by macOS and the text has been typed on Windows
        using var host = await StartAsync(("йод.png".Normalize(NormalizationForm.FormD), Picture));
        var document = host.Document;
        GetTheme(host).Questions[0].Model.GetContent().First().Value = "йод.png";

        Assert.That(Check(document).Select(finding => finding.RuleId), Has.Member("C09").And.No.Member("I01").And.No.Member("I11"));
        Fix(document, "C09");

        Assert.That(GetNames(document), Is.EqualTo(new[] { "йод.png" }));
        Assert.That(Check(document).Where(finding => finding.Severity != Severity.Info), Is.Empty);
        await PackageAssert.IsSavedAsync(host);
    }

    /// <summary>
    /// Names inside the archive are escaped. The game finds files by them too, so such files must not be lost.
    /// </summary>
    [AvaloniaTest]
    public async Task EscapedReferences_AreCorrected_AndFilesAreKept()
    {
        using var host = await StartAsync(("a 1?.png", Picture), ("b.png", Picture));
        var document = host.Document;
        var items = GetTheme(host).Questions.Select(question => question.Model.GetContent().First()).ToArray();
        items[0].Value = Uri.EscapeDataString("a 1?.png");
        var before = PackageAssert.GetXml(document);
        var usage = new MediaUsage(document.Document.Package);

        Assert.That((usage.IsUsed(ContentTypes.Image, "a 1?.png"), usage.IsPinned(ContentTypes.Image, "a 1?.png")), Is.EqualTo((true, true)));
        Assert.That(Check(document).Select(finding => finding.RuleId), Has.Member("C09").And.No.Member("I01"));

        // The file gets a correct name together with the corrected reference, and the same picture of the second question is not stored twice
        Assert.That(Fix(document), Is.EqualTo(3));
        Assert.That(GetNames(document), Is.EqualTo(new[] { "a 1_.png" }));
        Assert.That(items.Select(item => item.Value), Is.All.EqualTo("a 1_.png"));
        PackageAssert.IsSingleStep(document, before);
        await PackageAssert.IsSavedAsync(host);
        Assert.That(Check(document).Where(finding => finding.Severity != Severity.Info), Is.Empty);
    }

    /// <summary>
    /// A file which is not found because of a small difference in its name must not be removed as unused.
    /// </summary>
    [TestCase("Кадр 1.JPG")]
    [TestCase(" кадр 1.jpg")]
    [TestCase("Images/кадр 1.jpg")]
    [AvaloniaTest]
    public async Task ReferenceWithMistake_IsCorrected(string reference)
    {
        using var host = await StartAsync(("кадр 1.jpg", Picture), ("b.png", OtherPicture));
        var document = host.Document;
        var item = GetTheme(host).Questions[0].Model.GetContent().First();
        item.Value = reference;
        var before = PackageAssert.GetXml(document);
        Assert.That(Check(document).Select(finding => finding.RuleId), Has.Member("C09").And.No.Member("I01").And.No.Member("I11"));

        Assert.That(Fix(document), Is.EqualTo(1));

        Assert.That(item.Value, Is.EqualTo("кадр 1.jpg"));
        Assert.That(GetNames(document), Is.EqualTo(new[] { "b.png", "кадр 1.jpg" }));
        PackageAssert.IsSingleStep(document, before);
        Assert.That(Check(document).Where(finding => finding.Severity != Severity.Info), Is.Empty);
    }

    /// <summary>
    /// The text has been typed on macOS, and the file has been added on Windows.
    /// </summary>
    [AvaloniaTest]
    public async Task ReferenceWithOtherCharacters_IsCorrected()
    {
        using var host = await StartAsync(("йод.png", Picture));
        var document = host.Document;
        var item = GetTheme(host).Questions[0].Model.GetContent().First();
        item.Value = "йод.png".Normalize(NormalizationForm.FormD);

        Assert.That(Fix(document), Is.EqualTo(1));

        Assert.That(item.Value, Is.EqualTo("йод.png"));
        Assert.That(GetNames(document), Is.EqualTo(new[] { "йод.png" }));
        Assert.That(Check(document).Where(finding => finding.Severity != Severity.Info), Is.Empty);
    }

    /// <summary>
    /// The missing file can be in the package under a completely different name.
    /// </summary>
    [AvaloniaTest]
    public async Task UnusedFiles_AreKept_WhenOtherFilesAreMissing()
    {
        using var host = await StartAsync(("1.png", Picture), ("unused.png", OtherPicture));
        var document = host.Document;
        var item = GetTheme(host).Questions[0].Model.GetContent().First();
        item.Value = "2.png";
        Assert.That(Check(document).Where(finding => finding.RuleId == "I11").Select(finding => finding.Fix), Is.EqualTo(new FindingFix?[] { null, null }));

        item.Value = "1.png";
        document.Package.Model.Logo = "@logo.png";
        Assert.That(Check(document).Single(finding => finding.RuleId == "I11").Fix, Is.Null);

        document.Package.Model.Logo = "";
        Assert.That(Check(document).Single(finding => finding.RuleId == "I11").Fix?.Kind, Is.EqualTo(FixKind.RemoveFile));

        // The picture has been prepared for a new question
        GetTheme(host).Questions.Add(new QuestionViewModel(TestPackages.CreateQuestion(200, "", "Ответ")));
        Assert.That(Check(document).Single(finding => finding.RuleId == "I11").Fix, Is.Null);
    }

    [AvaloniaTest]
    public async Task AllProblems_AreCorrected_AsOneStep()
    {
        using var host = await StartAsync(("a?.png", Picture), ("b.png", Picture), ("unused?.png", OtherPicture));
        var document = host.Document;
        document.Package.Model.ID = "";
        GetTheme(host).Questions[1].Model.GetContent().First().Placement = ContentPlacements.Background;
        var before = PackageAssert.GetXml(document);

        Assert.That(Fix(document), Is.EqualTo(5));

        Assert.That(GetNames(document), Is.EqualTo(new[] { "a_.png" }));
        Assert.That(Check(document).Where(finding => finding.Severity != Severity.Info).Select(finding => finding.Message), Is.Empty);
        PackageAssert.IsSingleStep(document, before);
        await PackageAssert.IsSavedAsync(host);
    }

    [AvaloniaTest]
    public async Task OutdatedFindings_ChangeNothing()
    {
        using var host = await StartAsync(("1.png", Picture), ("unused.png", OtherPicture));
        var document = host.Document;
        using var snapshot = PackageSnapshot.Create(document);
        var findings = PackageValidator.Check(snapshot).Findings;
        Assert.That(findings.Select(finding => finding.RuleId), Has.Member("I11"));

        // The file has been used after the check
        GetTheme(host).Questions[0].Model.GetContent().First().Value = "unused.png";

        Assert.That(PackageFixer.Fix(document, snapshot, findings), Is.Zero);
        Assert.That(GetNames(document), Has.Member("unused.png"));
    }

    [AvaloniaTest]
    public async Task RenamedAndNewFiles_AreCorrected_BeforeSaving()
    {
        using var host = await StartAsync(("что?.png", Picture), ("b.png", OtherPicture));
        var document = host.Document;
        var storage = document.Images;
        var questions = GetTheme(host).Questions;

        // The same picture has been added once more and used in the second question. Nothing has been saved yet
        storage.Files.First(file => file.Name == "b.png").Model.Name = "c.png";
        storage.AddFile(TestImages.Save("copy.png", Picture));
        questions[1].Model.GetContent().First().Value = "copy.png";
        var before = PackageAssert.GetXml(document);

        Assert.That(Fix(document), Is.EqualTo(3), "The wrong name, the copy and the file which is not used any more");

        Assert.That(GetNames(document), Is.EqualTo(new[] { "что_.png" }));
        Assert.That(questions.Select(question => question.Model.GetContent().First().Value), Is.EqualTo(new[] { "что_.png", "что_.png" }));
        PackageAssert.IsSingleStep(document, before);

        // The corrected file is renamed by the user
        storage.Files.Single().Model.Name = "кто.png";
        await PackageAssert.IsSavedAsync(host);

        using (var archive = ZipFile.OpenRead(document.Path))
        {
            Assert.That(archive.Entries.Select(entry => Uri.UnescapeDataString(entry.FullName)), Is.EquivalentTo(new[] { "content.xml", "Images/кто.png" }));
            Assert.That(archive.Entries.First(entry => entry.Name != "content.xml").Length, Is.EqualTo(Picture.Length));
        }

        Assert.That(Check(document).Where(finding => finding.Severity != Severity.Info), Is.Empty);

        while (document.OperationsManager.Undo.CanExecute(null))
        {
            document.OperationsManager.Undo.Execute(null);
        }

        Assert.That(GetNames(document), Is.EqualTo(new[] { "b.png", "что?.png" }), "Everything is reverted even after saving");
        await PackageAssert.IsSavedAsync(host);
    }

    [AvaloniaTest]
    public async Task RenamedFile_IsRemoved_WithoutSaving()
    {
        using var host = await StartAsync(("1.png", Picture), ("unused.png", OtherPicture));
        var document = host.Document;
        document.Images.Files.First(file => file.Name == "unused.png").Model.Name = "unused2.png";

        Assert.That(Fix(document, "I11"), Is.EqualTo(1));
        await PackageAssert.IsSavedAsync(host);
        Assert.That(document.Document.Images, Is.EqualTo(new[] { "1.png" }));
    }
}
