using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Validation;
using SIQuester.Model;
using SkiaSharp;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Rules for the package file.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class PackageFileTests
{
    private const string Header = "<package name=\"1\" version=\"5\" id=\"1\" language=\"ru-RU\" xmlns=\"https://github.com/VladimirKhil/SI/blob/master/assets/siq_5.xsd\"><tags><tag>1</tag></tags><info><authors><author>1</author></authors></info>";
    private const string Question = "<question price=\"100\"><params><param name=\"question\" type=\"content\"><item type=\"image\" isRef=\"True\">1 (1).png</item></param></params><right><answer>1</answer></right></question>";

    [SetUp]
    public void SetUp() => AppSettings.Default = AppSettings.Create();

    private static string CreateContent(string questions = Question, string header = Header) =>
        $"{header}<rounds><round name=\"1\"><themes><theme name=\"1\"><questions>{questions}</questions></theme></themes></round></rounds></package>";

    /// <summary>
    /// Creates an archive with the picture used by the question.
    /// </summary>
    private static string CreateFile(string? content = null, string picture = "Images/1%20(1).png", params string[] otherEntries)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "package.siq");

        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        add("content.xml", Encoding.UTF8.GetBytes(content ?? CreateContent()));
        add(picture, TestPackages.Picture);

        foreach (var entry in otherEntries)
        {
            add(entry, Encoding.UTF8.GetBytes(entry));
        }

        return path;

        void add(string name, byte[] data)
        {
            using var stream = archive.CreateEntry(name, CompressionLevel.NoCompression).Open();
            stream.Write(name.EndsWith('/') ? [] : data);
        }
    }

    private static IReadOnlyList<Finding> Check(string path) => PackageValidator.CheckFile(path).Findings;

    private static IEnumerable<(string, Severity)> GetRules(string path) => Check(path).Select(finding => (finding.RuleId, finding.Severity));

    [Test]
    public void CorrectFile_HasNoFindings()
    {
        Assert.That(Check(CreateFile()).Select(finding => finding.Message), Is.Empty);
        Assert.That(Check(CreateFile(picture: "Images/1 (1).png")).Select(finding => finding.Message), Is.Empty, "Names without escaping are allowed");
    }

    [Test]
    public void C01_DamagedFile_IsReported()
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "package.siq");
        File.WriteAllText(path, "text");
        Assert.That(GetRules(path), Is.EqualTo(new[] { ("C01", Severity.Error) }));

        File.Delete(path);
        Assert.That(ArchiveRules.Check(path, null).Select(finding => (finding.RuleId, finding.Severity)), Is.EqualTo(new[] { ("C01", Severity.Warning) }));

        // A part of the file has not been downloaded
        var source = CreateFile();
        File.WriteAllBytes(path, File.ReadAllBytes(source)[..^200]);
        Assert.That(GetRules(path), Is.EqualTo(new[] { ("C01", Severity.Error) }));
    }

    [Test]
    public void C02_MissingContent_IsReported()
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "package.siq");

        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            archive.CreateEntry("Content.xml");
        }

        var finding = Check(path).Single(finding => finding.RuleId == "C02");
        Assert.That(finding.Severity, Is.EqualTo(Severity.Error));
        Assert.That(finding.Details, Does.Contain("Content.xml"));
    }

    [Test]
    public void C03_UnsupportedCompression_IsReported()
    {
        var path = CreateFile();
        var data = File.ReadAllBytes(path);

        // The compression method of the last entry is replaced by LZMA in both headers
        var local = data.AsSpan().LastIndexOf("PK\u0003\u0004"u8);
        var central = data.AsSpan().LastIndexOf("PK\u0001\u0002"u8);
        data[local + 8] = data[central + 10] = 14;
        File.WriteAllBytes(path, data);

        Assert.That(GetRules(path), Has.Member(("C03", Severity.Error)));
    }

    /// <summary>
    /// The advice to pack the archive again would not help here.
    /// </summary>
    [Test]
    public void C03_DamagedPicture_IsReported()
    {
        var path = CreateFile(picture: "Images/text.png");

        using (var archive = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            using var stream = archive.CreateEntry("Images/1%20(1).png", CompressionLevel.Optimal).Open();
            stream.Write([.. Enumerable.Range(0, 20000).Select(i => (byte)(i * 7 % 251))]);
        }

        var data = File.ReadAllBytes(path);
        var name = "Images/1%20(1).png"u8;
        data.AsSpan(data.AsSpan().IndexOf(name) + name.Length, 20).Fill(0xFF);
        File.WriteAllBytes(path, data);

        var finding = Check(path).Single(finding => finding.RuleId == "C03");
        Assert.That((finding.Severity, finding.Message), Is.EqualTo((Severity.Error, "Файл 1 (1).png повреждён, его нельзя прочитать")));
        Assert.That(finding.Target, Is.InstanceOf<SnapshotFile>(), "The file is shown when the user selects the line");
    }

    [TestCase("C04", 1, "Images/2.png", "Images/2.png")]
    [TestCase("C05", 2, "Images/")]
    [TestCase("C06", 1, "Images/sub/2.png")]
    [TestCase("C07", 1, "images/2.png")]
    [TestCase("C07", 0, "images/1 (1).png")]
    [TestCase("C07", 0, "Images\\1 (1).png")]
    [TestCase("C10", 2, "__MACOSX/Images/._2.png", ".DS_Store")]
    public void Entries_AreChecked(string rule, int severity, params string[] entries) =>
        Assert.That(GetRules(CreateFile(null, "Images/1%20(1).png", entries)), Has.Member((rule, (Severity)severity)));

    /// <summary>
    /// The game uses the file in the right place.
    /// </summary>
    [Test]
    public void ExtraFileInNestedFolder_IsReportedOnce() =>
        Assert.That(GetRules(CreateFile(null, "Images/1%20(1).png", "Images/sub/1 (1).png")), Is.EqualTo(new[] { ("I11", Severity.Warning) }));

    [Test]
    public void OrdinaryEntries_AreNotReported() =>
        Assert.That(
            Check(CreateFile(null, "Images/1%20(1).png", "[Content_Types].xml", "quality.marker", "Texts/authors2.xml")).Where(finding => finding.RuleId[0] == 'C').Select(finding => finding.Message),
            Is.Empty);

    [TestCase("Images/1%20%281%29.png")]
    [TestCase("Images/%31%20(1).png")]
    public void C08_UnusualEntryName_IsReported(string entry)
    {
        Assert.That(GetRules(CreateFile(picture: entry)), Is.EqualTo(new[] { ("C08", Severity.Error) }));
        Assert.That(Check(CreateFile(null, entry, "Images/1 (1).png")).Select(finding => finding.RuleId), Has.No.Member("C08"), "The game finds another entry");

        var reference = entry["Images/".Length..];
        Assert.That(GetRules(CreateFile(CreateContent(Question.Replace("1 (1).png", reference)), entry)), Is.EqualTo(new[] { ("C09", Severity.Warning) }), "The game finds the file by its name in the archive");
    }

    [Test]
    public void C06_FileInNestedFolder_IsReported() =>
        Assert.That(GetRules(CreateFile(picture: "Images/sub/1 (1).png")), Is.EqualTo(new[] { ("C06", Severity.Error) }));

    [TestCase("", "Файл пустой")]
    [TestCase("\uFEFF \r\n<!DOCTYPE HTML><html><body>404</body></html>", "веб-страница")]
    [TestCase("<html lang=\"ru\">", "веб-страница")]
    [TestCase("\0\0\0\u0018ftypheic\0\0\0\0mif1heic", "HEIC")]
    [TestCase("\0\0\0\u0018ftypavif\0\0\0\0mif1avif", null)]
    [TestCase("GIF89a", null)]
    [TestCase("<?xml version=\"1.0\"?><!-- Program which has created the picture and a lot of other information about it and its author --><!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\"><svg xmlns=\"http://www.w3.org/2000/svg\"/>", null)]
    [TestCase("<?xml version=\"1.0\"?><Error><Code>AccessDenied</Code></Error>", "не изображение")]
    [TestCase("%PDF-1.4", "не изображение")]
    [TestCase("\0\0\0\0\0\0\0\0\0\0\0\0", "не изображение")]
    public void C12_WrongContent_IsReported(string content, string? problem)
    {
        var path = CreateFile(picture: "Images/2.png");

        using (var archive = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            using var stream = archive.CreateEntry("Images/1 (1).png").Open();
            stream.Write(Encoding.UTF8.GetBytes(content));
        }

        var finding = Check(path).SingleOrDefault(finding => finding.RuleId == "C12");
        Assert.That(finding?.Details, problem == null ? Is.Null : Does.Contain(problem));
        Assert.That(finding?.Severity ?? Severity.Error, Is.EqualTo(Severity.Error));
    }

    /// <summary>
    /// The picture has not been copied completely.
    /// </summary>
    [TestCase(SKEncodedImageFormat.Jpeg)]
    [TestCase(SKEncodedImageFormat.Png)]
    public void C12_CutPicture_IsReported(SKEncodedImageFormat format)
    {
        var picture = TestImages.Create(200, 100, format);

        // Photos contain a small copy with its own end in the beginning
        var photo = format == SKEncodedImageFormat.Jpeg ? [0xFF, 0xD8, 0xFF, 0xE1, 0, 6, 0xFF, 0xD8, 0xFF, 0xD9, .. picture[2..]] : picture;

        Assert.That(MediaContent.Check(CreateFile(photo), photo), Is.Null);
        Assert.That(MediaContent.Check(CreateFile(photo), photo[..^20])?.Severity, Is.EqualTo(Severity.Warning));

        static SnapshotFile CreateFile(byte[] data) => new("Images", "1.jpg", data.Length, () => null);
    }

    /// <summary>
    /// A part of the package has been damaged on a disk or while copying. The archive itself can be opened.
    /// </summary>
    [Test]
    public void C12_ChangedContent_IsReported()
    {
        var path = CreateFile();
        var data = File.ReadAllBytes(path);
        var picture = data.AsSpan().IndexOf(TestPackages.Picture);
        data[picture + TestPackages.Picture.Length / 2] ^= 1;
        File.WriteAllBytes(path, data);

        Assert.That(GetRules(path), Is.EqualTo(new[] { ("C12", Severity.Warning) }));
    }

    /// <summary>
    /// A file with a wrong content is reported at once, not after saving.
    /// </summary>
    [AvaloniaTest]
    public async Task C12_NewFile_IsReported()
    {
        using var host = await AppHost.StartAsync(CreateFile());
        var document = host.Document;
        var folder = TestEnvironment.CreateFolder();
        var path = Path.Combine(folder, "страница.png");
        File.WriteAllText(path, "<html>404</html>");
        document.Images.AddFile(path);
        document.Images.AddFile(TestImages.Save("хорошая.jpg", TestImages.Create(20, 20, SKEncodedImageFormat.Jpeg)));

        var item = document.Package.Rounds[0].Themes[0].Questions[0].Model.GetContent().First();
        item.Value = "страница.png";
        Assert.That(GetProblems(), Is.EqualTo(new[] { "страница.png" }));

        await document.Save.ExecuteAsync(null);
        Assert.That(GetProblems(), Is.EqualTo(new[] { "страница.png" }), "The problem is reported once");

        item.Value = "хорошая.jpg";
        Assert.That(GetProblems(), Is.Empty);

        string[] GetProblems()
        {
            using var snapshot = PackageSnapshot.Create(document);
            return [.. PackageValidator.Check(snapshot).Findings.Where(finding => finding.RuleId == "C12").Select(finding => finding.Element)];
        }
    }

    private static IEnumerable<TestCaseData> ProblemsOfFile
    {
        get
        {
            const string picture = "Images/1 (1).png";
            static TestCaseData problem(string rule, string path, string name = "") => new TestCaseData(rule, path).SetName($"{rule} {name}");
            static string withQuestion(string question) => CreateFile(CreateContent(Question + question), picture);

            yield return problem("C02", CreateFolderFile());
            yield return problem("C04", CreateFile(null, picture, picture));
            yield return problem("C06", CreateFile(picture: "Images/sub/1 (1).png"));
            yield return problem("C08", CreateFile(picture: "Images/1%20%281%29.png"));
            yield return problem("X03", withQuestion("<question price=\"200\"/>"), "question");
            yield return problem("X03", CreateFile(CreateContent().Replace("<rounds>", "<rounds><round name=\"0\" type=\"final\"/>"), picture), "round");
            yield return problem("X09", withQuestion("<question price=\"200\"><params><param name=\"price\" type=\"numberSet\"></param></params></question>"));
        }
    }

    /// <summary>
    /// Creates an archive in the same way as Finder does when the folder of a package is compressed.
    /// </summary>
    private static string CreateFolderFile()
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "package.siq");

        using var source = ZipFile.OpenRead(CreateFile());
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);

        foreach (var entry in source.Entries)
        {
            using var stream = entry.Open();
            using var target = archive.CreateEntry($"Мой пакет/{entry.FullName}").Open();
            stream.CopyTo(target);
        }

        archive.CreateEntry("__MACOSX/Мой пакет/._content.xml");
        return path;
    }

    /// <summary>
    /// The editor reads such packages without losses and corrects them itself when they are saved, so an opened package needs only a reminder.
    /// </summary>
    [AvaloniaTest]
    [TestCaseSource(nameof(ProblemsOfFile))]
    public async Task ProblemsOfFile_AreOnlyInformation_WhenPackageIsOpened(string rule, string path)
    {
        Assert.That(GetRules(path), Has.Member((rule, rule == "C04" ? Severity.Warning : Severity.Error)));

        using var host = await AppHost.StartAsync(path);
        var findings = check();
        var finding = findings.Single(finding => finding.RuleId == rule);
        Assert.That((finding.Severity, finding.IsFixedBySaving, finding.Details), Is.EqualTo((Severity.Info, true, "Сохраните пакет: редактор исправит это сам")));
        Assert.That(ReportText.GetConclusion([finding]), Is.EqualTo("Ошибок нет. Сохраните пакет, и он будет готов к игре"));

        await PackageAssert.IsSavedAsync(host);
        Assert.That(check().Select(finding => finding.RuleId), Has.No.Member(rule), "The promise must be kept");
        Assert.That(Check(host.Document.Path).Select(finding => finding.RuleId), Has.No.Member(rule));

        IReadOnlyList<Finding> check()
        {
            using var snapshot = PackageSnapshot.Create(host.Document);
            return PackageValidator.Check(snapshot).Findings;
        }
    }

    [Test]
    public void C11_LargeFile_IsReported()
    {
        const int gap = 101 * 1024 * 1024;
        var path = CreateFile();
        var data = File.ReadAllBytes(path);

        // Free space is added between the files and the list of files
        var end = data.AsSpan().LastIndexOf("PK\u0005\u0006"u8);
        var listOffset = BitConverter.ToInt32(data, end + 16);
        BitConverter.TryWriteBytes(data.AsSpan(end + 16), listOffset + gap);

        using (var stream = File.Create(path))
        {
            stream.Write(data, 0, listOffset);
            stream.Position = listOffset + gap;
            stream.Write(data, listOffset, data.Length - listOffset);
        }

        Assert.That(ArchiveRules.Check(path, null).Select(finding => finding.RuleId), Has.Member("C11"));
        Assert.That(ArchiveRules.Check(CreateFile(), null).Select(finding => finding.RuleId), Has.No.Member("C11"));
    }

    [TestCase("windows-1251", true)]
    [TestCase("UTF-8", false)]
    [TestCase("utf-16", false)]
    public void X03_OldEncoding_IsReported(string encoding, bool isReported)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var path = CreateFile();

        using (var archive = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            archive.GetEntry("content.xml")!.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("content.xml").Open(), Encoding.GetEncoding(encoding));
            writer.Write($"<?xml version=\"1.0\" encoding=\"{encoding}\"?>{CreateContent().Replace("<answer>1", "<answer>Ответ")}");
        }

        Assert.That(GetRules(path), Is.EqualTo(isReported ? new[] { ("X03", Severity.Error) } : []));
    }

    /// <summary>
    /// The user must know about the problem before saving, and it must disappear as soon as the files have been reduced.
    /// </summary>
    [AvaloniaTest]
    public async Task C11_FollowsUnsavedChanges()
    {
        using var host = await AppHost.StartAsync(CreateFile());
        var document = host.Document;
        var path = Path.Combine(TestEnvironment.CreateFolder(), "big.mp4");

        using (var stream = File.Create(path))
        {
            stream.SetLength(101 * 1024 * 1024);
        }

        Assert.That(HasFinding(), Is.False);
        var file = document.Video.AddFile(path);
        Assert.That(HasFinding(), Is.True);
        await document.Save.ExecuteAsync(null);
        Assert.That(HasFinding(), Is.True);
        document.Video.DeleteItem.Execute(file);
        Assert.That(HasFinding(), Is.False);

        bool HasFinding()
        {
            using var snapshot = PackageSnapshot.Create(document);
            return PackageValidator.Check(snapshot).Findings.Any(finding => finding.RuleId == "C11");
        }
    }

    private static IEnumerable<TestCaseData> MarkupRulesSource
    {
        get
        {
            static TestCaseData rule(string id, string name, Severity severity, string wrong, string correct) =>
                new TestCaseData(id, (int)severity, wrong, correct).SetName($"{id} {name}");

            const string item = "<item type=\"image\" isRef=\"True\"{0}>1 (1).png</item>";
            static string withItem(string attributes) => CreateContent(Question.Replace(string.Format(item, ""), string.Format(item, attributes)));
            static string withParameter(string parameter) => CreateContent(Question.Replace("<params>", $"<params>{parameter}"));
            static string withHeader(string oldValue, string newValue) => CreateContent(header: Header.Replace(oldValue, newValue));
            const string price = "<numberSet minimum=\"1\" maximum=\"1\" step=\"0\" />";

            yield return rule("X00", "lost content", Severity.Error,
                withParameter("<param name=\"question\" type=\"content\"><item>1</item></param>"),
                withParameter("<param name=\"answer\" type=\"content\"><item>1</item></param>"));
            yield return rule("X01", "version", Severity.Error, withHeader("version=\"5\"", "version=\"6\""), withHeader("version=\"5\"", "version=\"5.0\""));
            yield return rule("X02", "old format", Severity.Error,
                CreateContent("<question price=\"100\"><scenario><atom>1</atom></scenario><right><answer>1</answer></right></question>"),
                CreateContent("<question price=\"100\"><scenario><atom>1</atom></scenario><right><answer>1</answer></right></question>", Header.Replace("version=\"5\"", "version=\"4\"")));
            yield return rule("X03", "empty element", Severity.Error, CreateContent(Question.Replace("<params>", "<info/><params>")), CreateContent(Question.Replace("<params>", "<info></info><params>")));
            yield return rule("X03", "empty round", Severity.Error,
                CreateContent().Replace("<rounds>", "<rounds><round name=\"0\" type=\"final\"/>"),
                CreateContent().Replace("<rounds>", "<rounds><round name=\"0\"/>"));
            yield return rule("X03", "empty step", Severity.Error,
                CreateContent(Question.Replace("<params>", "<script><step/></script><params>")),
                CreateContent(Question.Replace("<params>", "<script><step></step></script><params>")));
            yield return rule("X03", "typed step", Severity.Error,
                CreateContent(Question.Replace("<params>", "<script><step type=\"askAnswer\"><param name=\"mode\">button</param></step></script><params>")),
                CreateContent(Question.Replace("<params>", "<script><step type=\"askAnswer\"><param name=\"mode\">button</param><type></type></step></script><params>")));
            yield return rule("X04", "global data", Severity.Error,
                withHeader("<info>", "<global><Authors><Author id=\"1\"/></Authors></global><info>"),
                withHeader("<info>", "<global><Authors><Author id=\"1\"/></Authors></global>\n<info>"));
            yield return rule("X06", "duration", Severity.Warning, withItem(" duration=\"5\""), withItem(" duration=\"00:00:05\""));
            yield return rule("X07", "logical value", Severity.Warning, withItem(" waitForFinish=\"1\""), withItem(" waitForFinish=\"false\""));
            yield return rule("X08", "unknown attribute", Severity.Warning, withItem(" size=\"1\""), withItem(" placement=\"screen\""));
            yield return rule("X08", "unknown element", Severity.Warning, withHeader("<tags>", "<generator/><tags>"), withHeader("<tags>", "<!-- comment --><tags>"));
            yield return rule("X08", "extension", Severity.Warning, withHeader("<info>", "<info><extension><data/></extension>"), withHeader("<info>", "<info><extension>1</extension>"));
            yield return rule("X09", "no price", Severity.Error,
                withParameter("<param name=\"price\" type=\"numberSet\"></param>"),
                withParameter($"<param name=\"price\" type=\"numberSet\">{price}</param>"));
            yield return rule("X11", "price", Severity.Error, CreateContent(Question.Replace("price=\"100\"", "price=\"1 000\"")), CreateContent(Question.Replace("price=\"100\"", "price=\"1000\"")));
            yield return rule("X12", "markup", Severity.Error, CreateContent().Replace("</rounds>", ""), CreateContent());
            yield return rule("X12", "nested element", Severity.Error, CreateContent(Question.Replace("<answer>1", "<answer><b/>1")), CreateContent());
            yield return rule("X12", "document type", Severity.Error, "<!DOCTYPE package>" + CreateContent(), CreateContent());
            yield return rule("X12", "year", Severity.Error,
                withHeader("<info>", "<global><Sources><Source id=\"1\"><Year>давно</Year></Source></Sources></global>\n<info>"),
                withHeader("<info>", "<global><Sources><Source id=\"1\"><Year>1961</Year></Source></Sources></global>\n<info>"));
        }
    }

    [TestCaseSource(nameof(MarkupRulesSource))]
    public void Markup_IsChecked(string id, int severity, string wrong, string correct)
    {
        Assert.That(GetRules(CreateFile(wrong)), Has.Member((id, (Severity)severity)));
        Assert.That(Check(CreateFile(correct)).Where(finding => finding.RuleId == id).Select(finding => finding.Message), Is.Empty, "A false alarm");
    }

    [Test]
    public void MarkupProblem_KnowsItsPlace()
    {
        var finding = Check(CreateFile(CreateContent(Question + Question.Replace("price=\"100\"", "price=\"сто\"").Replace("<answer>1", "<answer>2")))).Single(finding => finding.RuleId == "X11");

        Assert.That(finding.Place, Is.EqualTo("1 › 1 › сто"));
        Assert.That(finding.Path, Is.EqualTo(new ItemPath(0, 0, 1)));
    }
}

/// <summary>
/// Checks of real packages.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class SamplePackageTests
{
    private static async Task<ValidationReport> CheckAsync(AppHost host)
    {
        var watch = Stopwatch.StartNew();
        using var snapshot = PackageSnapshot.Create(host.Document);
        var report = await Task.Run(() => PackageValidator.Check(snapshot));
        TestContext.Out.WriteLine($"{report.PackageName}: {watch.ElapsedMilliseconds} ms, {report.Totals}");

        foreach (var finding in report.Findings)
        {
            TestContext.Out.WriteLine($"{finding.RuleId} {finding.Severity} [{finding.Place}] {finding.Message} ({finding.Details})");
        }

        Assert.That(watch.ElapsedMilliseconds, Is.LessThan(5000));
        return report;
    }

    [AvaloniaTest]
    [TestCase("full.siq")]
    [TestCase("draft.siq")]
    public async Task UserPackage_HasNoErrors(string name)
    {
        using var host = await AppHost.StartAsync(ToolInput.GetSample(name));
        var report = await CheckAsync(host);

        Assert.That(report.Findings.Where(finding => finding.Severity != Severity.Info).Select(finding => finding.Message), Is.Empty);
        Assert.That(report.Findings.Select(finding => finding.RuleId), Is.EqualTo(name == "draft.siq" ? new[] { "P03", "Q19" } : ["P03"]), "The author does not need false alarms");
        Assert.That((report.Totals!.Rounds, report.Totals.Themes, report.Totals.Questions), Is.EqualTo((4, 22, 88)));
    }

    [AvaloniaTest]
    public async Task DemoPackage_HasOnlyKnownFindings()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var report = await CheckAsync(host);

        // The package shows a question of a custom type
        Assert.That(report.Findings.Where(finding => finding.Severity == Severity.Error).Select(finding => finding.RuleId), Is.EqualTo(new[] { "Q04" }));
    }
}
