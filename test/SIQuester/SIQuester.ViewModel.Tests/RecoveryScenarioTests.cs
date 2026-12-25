using SIPackages;
using SIQuester.Model;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Model;
using SIQuester.ViewModel.PlatformSpecific;
using SIQuester.ViewModel.Properties;
using SIQuester.ViewModel.Tests.Helpers;

namespace SIQuester.ViewModel.Tests;

/// <summary>
/// Checks restoring when the package file is not the one that has been auto-saved, or when there is no file at all.
/// </summary>
[TestFixture]
internal sealed class RecoveryScenarioTests
{
    private const string NewName = "An hour of work";

    private PackageLab _lab = null!;

    [SetUp]
    public void Setup() => _lab = new PackageLab();

    [TearDown]
    public void TearDown() => _lab.Dispose();

    private static void Close(params QDocument[] documents)
    {
        foreach (var document in documents)
        {
            document.Dispose();
        }
    }

    #region Another version of the package

    [Test]
    public void PackageChangedAfterCrash_IsNotReplacedByOldAutoSave() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        var document = _lab.Open(path);
        document.Package.Model.Name = "Before the crash";
        document.Images.AddFile(_lab.CreateFile("new.png", 5));
        await PackageLab.CrashAsync(document);

        // The author has worked on another computer, and a cloud drive has brought the result
        var other = _lab.OpenUnlocked(path);
        other.Package.Model.Name = "A week of work";
        other.Images.AddFile(_lab.CreateFile("new.png", 7));
        await other.SaveAsInternalAsync(path);
        other.Dispose();
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));

        var (_, documents) = await _lab.RestartAsync();
        Assert.That(documents.Select(item => (item.Path, item.Package.Model.Name, item.Changed)), Is.EqualTo(new[] { (path, "A week of work", false), ("", "Before the crash", true) }));
        Assert.That(documents.Select(PackageLab.DescribePictures), Is.EqualTo(new[] { "a.png=1, new.png=7", "a.png=1, new.png=5" }));
        Assert.That(_lab.User.Messages[^1], Is.EqualTo(string.Format(Resources.RestoredAsCopy, path)));

        _lab.User.SaveFileName = _lab.PathOf("copy.siq");
        await documents[1].Save.ExecuteAsync(null);
        Assert.That(PackageLab.ReadName(path), Is.EqualTo("A week of work"));
        Assert.That(PackageLab.ReadName(_lab.PathOf("copy.siq")), Is.EqualTo("Before the crash"));
        Close(documents);
    });

    /// <summary>
    /// The application has been terminated when the new file is already in its place and the auto-save has not been deleted yet.
    /// </summary>
    [Test]
    public void ChangesWhichHaveBeenSaved_AreNotRepeated() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1), ("b.png", 2));
        var document = _lab.OpenUnlocked(path);
        PackageLab.Picture(document, "a.png").Model.Name = "c.png";
        PackageLab.Body(document, 1).TryImportMedia(_lab.CreateFile("a.png", 9));
        var expected = PackageLab.DescribePictures(document);

        await document.SaveToTempAsync();
        var leftFiles = Directory.GetFiles(PackageLab.TempFolder, "*", SearchOption.AllDirectories).ToDictionary(file => file, File.ReadAllBytes);
        await document.Save.ExecuteAsync(null);
        document.Dispose();

        foreach (var (file, content) in leftFiles)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, content);
        }

        var (_, documents) = await _lab.RestartAsync();
        Assert.That(documents.Select(PackageLab.DescribePictures), Is.All.EqualTo(expected));
        Assert.That(PackageLab.References(documents[^1]).Concat(PackageLab.References(documents[^1], 1)), Is.EqualTo(new[] { "c.png", "b.png", "a.png" }));
        Close(documents);
    });

    #endregion

    #region Documents without a file

    [TestCase(true, TestName = "Package from a template is restored with its pictures")]
    [TestCase(false, TestName = "Downloaded package is restored with its pictures")]
    public void NeverSavedDocument_IsRestoredWithPictures(bool isTemplate) => UiLoop.Run(async () =>
    {
        var source = _lab.CreatePackage("source.siq", ("a.png", 1), ("b.png", 2));
        var main = _lab.CreateMain();

        if (isTemplate)
        {
            var page = new NewViewModel(AppSettings.Default, new TemplateList(source), _lab.Factory, Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
            page.CurrentTemplate = page.Templates.Single(template => template.FileName != null);
            main.DocList.Add(page);
            page.Create.Execute(null);
        }
        else
        {
            main.DocList.Add(_lab.Factory.CreateViewModelFor(SIDocument.Load(new MemoryStream(File.ReadAllBytes(source)))));
        }

        var document = main.DocList.OfType<QDocument>().Single();
        document.Package.Model.Name = NewName;
        PackageLab.Picture(document, "a.png").Model.Name = "c.png";
        document.Images.DeleteItem.Execute(PackageLab.Picture(document, "b.png"));
        document.Images.AddFile(_lab.CreateFile("added.png", 5));
        await PackageLab.CrashAsync(document);

        var (_, documents) = await _lab.RestartAsync();
        Assert.That(documents.Single().Package.Model.Name, Is.EqualTo(NewName));
        Assert.That(PackageLab.DescribePictures(documents[0]), Is.EqualTo("added.png=5, c.png=1"));
        Close(documents);
    });

    private sealed class TemplateList(string path) : IPackageTemplatesRepository
    {
        public ICollection<PackageTemplate> Templates { get; } = [new() { Name = "My template", FileName = path }];

        public void AddTemplate(PackageTemplate packageTemplate) { }

        public void RemoveTemplate(PackageTemplate packageTemplate) { }
    }

    [Test]
    public void CopyOpenedForSecondAutoSave_SurvivesNextCrash() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));

        foreach (var name in new[] { "First", "Second" })
        {
            var document = _lab.Open(path);
            document.Package.Model.Name = name;
            document.Images.AddFile(_lab.CreateFile("added.png", 5));
            await PackageLab.CrashAsync(document);
        }

        for (var i = 0; i < 2; i++)
        {
            var (_, documents) = await _lab.RestartAsync();
            Assert.That(documents.Select(document => document.Package.Model.Name), Is.EquivalentTo(new[] { "First", "Second" }));
            Assert.That(documents.Select(PackageLab.DescribePictures), Is.All.EqualTo("a.png=1, added.png=5"));

            foreach (var document in documents)
            {
                document.Document.Dispose(); // One more crash
            }
        }
    });

    [Test]
    public void PicturesOfKeptAutoSave_StayWhenRestoredTextsAreClosed() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        var document = _lab.Open(path);
        document.Images.AddFile(_lab.CreateFile("added.png", 5));
        await PackageLab.CrashAsync(document);
        File.Move(path, path + ".disconnected");

        _lab.User.Option = Resources.RestoreTextsOnly;
        var (main, documents) = await _lab.RestartAsync();
        _lab.User.Answer = false; // The author remembers about the disk and closes the tab without saving
        await documents.Single().Close.ExecuteAsync(null);
        Assert.That(main.DocList, Is.Empty);
        AutoSaveStorage.DeleteTempFiles();

        File.Move(path + ".disconnected", path);
        _lab.User.Answer = true;
        (_, documents) = await _lab.RestartAsync();
        Assert.That(PackageLab.DescribePictures(documents.Single()), Is.EqualTo("a.png=1, added.png=5"));
        Close(documents);
    });

    #endregion

    #region Writing of auto-saves

    [Test]
    public void ClosedDocument_IsNotOfferedForRestoring([Values(0, 2, 4, 6, 8, 10)] int delay) => UiLoop.Run(async () =>
    {
        var main = _lab.CreateMain();
        var document = (await main.OpenFileAsync(_lab.CreatePackage("p.siq")))!;
        document.Package.Model.Name = NewName;
        _lab.User.Answer = false;

        _lab.User.Asked = () =>
        {
            main.AutoSave(); // The timer works while the question is shown
            Thread.Sleep(delay);
        };

        await document.Close.ExecuteAsync(null);
        await Task.Delay(200);
        Assert.That(main.DocList, Is.Empty);
        Assert.That(AutoSaveStorage.GetFolders(), Is.Empty);
        Assert.That(_lab.User.Messages, Has.Count.EqualTo(1));
    });

    [Test]
    public void FailedAutoSave_KeepsPreviousOne() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1), ("b.png", 2));
        var document = _lab.Open(path);
        document.Package.Model.Name = NewName;
        await document.SaveToTempAsync();

        PackageLab.Question(document).Remove!.Execute(null); // The picture is deleted together with the question
        var obstacle = Path.Combine(AutoSaveStorage.Find(path)!.FullName, AutoSaveStorage.ContentFileName + ".new");
        Directory.CreateDirectory(obstacle); // There is no place for the biggest file

        try
        {
            await document.SaveToTempAsync();
            Assert.Fail("The auto-save cannot be written");
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
        {
            Directory.Delete(obstacle);
        }

        document.Document.Dispose();
        var (_, documents) = await _lab.RestartAsync();
        Assert.That(documents.Single().QuestionCount, Is.EqualTo(2));
        Assert.That(PackageLab.DescribePictures(documents[0]), Is.EqualTo("a.png=1, b.png=2"));
        Close(documents);
    });

    [Test]
    [Platform("Win")] // A locked file imitates a lost disk
    public void VersionKeptInOtherPlace_IsRestored() => UiLoop.Run(async () =>
    {
        var dataFolder = AppFolders.UserDataFolder;
        AppFolders.UserDataFolder = _lab.PathOf("data");

        try
        {
            var path = _lab.CreatePackage("p.siq", ("a.png", 1));
            var document = _lab.OpenUnlocked(path);
            document.Images.AddFile(_lab.CreateFile("added.png", 5));

            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                await document.Save.ExecuteAsync(null);
            }

            Assert.That(_lab.Errors, Has.Count.EqualTo(1));
            document.Package.Model.Name = NewName;
            await PackageLab.CrashAsync(document);

            var (_, documents) = await _lab.RestartAsync();
            Assert.That(documents.Single().Package.Model.Name, Is.EqualTo(NewName));
            Assert.That(PackageLab.DescribePictures(documents[0]), Is.EqualTo("a.png=1, added.png=5"));
            Close(documents);
        }
        finally
        {
            AppFolders.UserDataFolder = dataFolder;
        }
    });

    #endregion
}
