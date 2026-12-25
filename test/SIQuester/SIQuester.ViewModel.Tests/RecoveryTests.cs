using SIQuester.Model;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Properties;
using SIQuester.ViewModel.Tests.Helpers;

namespace SIQuester.ViewModel.Tests;

/// <summary>
/// Checks auto-saves and restoring of documents after a crash.
/// </summary>
[TestFixture]
internal sealed class RecoveryTests
{
    private const string NewName = "An hour of work";

    private PackageLab _lab = null!;

    [SetUp]
    public void Setup() => _lab = new PackageLab();

    [TearDown]
    public void TearDown() => _lab.Dispose();

    /// <summary>
    /// Creates an auto-save of the package with a new name and an added picture.
    /// </summary>
    private async Task CrashAsync(string path, string name = NewName)
    {
        var document = _lab.Open(path);
        document.Package.Model.Name = name;
        document.Images.AddFile(_lab.CreateFile("added.png", 5));
        await PackageLab.CrashAsync(document);
    }

    private async Task<QDocument[]> RestartAsync()
    {
        var main = _lab.CreateMain();
        await main.InitializeAsync();
        return [.. main.DocList.OfType<QDocument>()];
    }

    private static void Close(params QDocument[] documents)
    {
        foreach (var document in documents)
        {
            document.Dispose();
        }
    }

    [Test]
    public void Package_IsRestored() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        await CrashAsync(path);

        var document = (await RestartAsync()).Single();
        Assert.That(document.Path, Is.EqualTo(path));
        Assert.That(document.Changed, Is.True);
        await document.Save.ExecuteAsync(null);

        Assert.That(PackageLab.ReadName(path), Is.EqualTo(NewName));
        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["a.png"] = 1, ["added.png"] = 5 }));
        Assert.That(_lab.User.Messages.Single(), Does.StartWith(Resources.RestoreConfirmation).And.EndWith("p.siq"));
        Assert.That(AutoSaveStorage.GetFolders(), Is.Empty);
        Close(document);
    });

    [Test]
    public void RestoredPackage_SurvivesNextCrash() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        await CrashAsync(path);

        for (var i = 0; i < 2; i++)
        {
            var restored = (await RestartAsync()).Single();
            Assert.That(restored.Package.Model.Name, Is.EqualTo(NewName));
            Assert.That(PackageLab.Read(restored.Images, "added.png"), Is.EqualTo(new byte[] { 5 }));
            restored.Document.Dispose(); // One more crash right after restoring
        }
    });

    [Test]
    public void AllAutoSaves_AreRestored_InDifferentTabs() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        await CrashAsync(path, "First");
        await CrashAsync(path, "Second"); // Restoring has been postponed

        var documents = await RestartAsync();

        Assert.That(documents.Select(document => document.Package.Model.Name), Is.EqualTo(new[] { "First", "Second" }));
        Assert.That(documents.Select(document => document.Path), Is.EqualTo(new[] { path, "" }));
        Assert.That(documents.Select(document => document.Images.Files.Count), Is.All.EqualTo(2));

        _lab.User.SaveFileName = _lab.PathOf("copy.siq");
        await documents[1].Save.ExecuteAsync(null);
        Assert.That(PackageLab.ReadPictures(_lab.PathOf("copy.siq")), Is.EqualTo(new Dictionary<string, int> { ["a.png"] = 1, ["added.png"] = 5 }));
        Close(documents);
    });

    [TestCase(true)]
    [TestCase(false)]
    public void RefusedAutoSave_IsDeleted_AndPostponedOneIsKept(bool isPostponed) => UiLoop.Run(async () =>
    {
        await CrashAsync(_lab.CreatePackage("p.siq"));

        _lab.User.Answer = isPostponed ? null : false;
        Assert.That(await RestartAsync(), Is.Empty);
        AutoSaveStorage.DeleteTempFiles(); // The application is closed

        _lab.User.Answer = true;
        var documents = await RestartAsync();
        Assert.That(documents, Has.Length.EqualTo(isPostponed ? 1 : 0));

        if (isPostponed)
        {
            Assert.That(PackageLab.Read(documents[0].Images, "added.png"), Is.EqualTo(new byte[] { 5 }));
        }

        Close(documents);
    });

    [Test]
    public void TemporaryFiles_AreDeleted()
    {
        var document = _lab.Open(_lab.CreatePackage("p.siq", ("a.png", 1)));
        document.Images.Wrap("a.png");
        Assert.That(Directory.Exists(PackageLab.TempFolder), Is.True);

        AutoSaveStorage.DeleteTempFiles();

        Assert.That(Directory.Exists(PackageLab.TempFolder), Is.False);
        Close(document);
    }

    [Test]
    public void Restoring_CanBePostponed_WhenPackageIsNotAvailable() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        await CrashAsync(path);
        File.Move(path, path + ".disconnected");

        _lab.User.Option = Resources.RestoreLater;
        Assert.That(await RestartAsync(), Is.Empty);
        Assert.That(_lab.User.Messages[^1], Is.EqualTo(string.Format(Resources.RestoreWithoutOriginal, path)));

        File.Move(path + ".disconnected", path);
        var document = (await RestartAsync()).Single();
        Assert.That(document.Package.Model.Name, Is.EqualTo(NewName));
        Assert.That(document.Images.Files, Has.Count.EqualTo(2));
        Close(document);
    });

    [Test]
    public void Texts_AreRestored_WithoutPackage() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        await CrashAsync(path);
        File.Delete(path);

        _lab.User.Option = Resources.RestoreTextsOnly;
        var document = (await RestartAsync()).Single();
        Assert.That(document.Path, Is.Empty);
        Assert.That(document.FileName, Is.EqualTo("p"));
        Assert.That(document.Package.Model.Name, Is.EqualTo(NewName));
        Assert.That(document.Images.Files.Single().Model.Name, Is.EqualTo("added.png"));
        Assert.That(AutoSaveStorage.Find(path), Is.Not.Null, "The package can be found later");

        _lab.User.SaveFileName = _lab.PathOf("restored.siq");
        await document.Save.ExecuteAsync(null);
        Assert.That(AutoSaveStorage.GetFolders(), Is.Empty);
        Assert.That(PackageLab.ReadPictures(_lab.PathOf("restored.siq")), Is.EqualTo(new Dictionary<string, int> { ["added.png"] = 5 }));
        Close(document);
    });

    [Test]
    public void ForbiddenFile_IsRestored_WhenQualityControlHasBeenSwitchedOff() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        PackageLab.AddEntry(path, "quality.marker", 0);

        var document = _lab.Open(path);
        Assert.That(document.Package.HasQualityControl, Is.True);
        document.Package.HasQualityControl = false;
        document.Images.AddFile(_lab.CreateFile("picture.bmp", 5));
        await PackageLab.CrashAsync(document);

        var restored = (await RestartAsync()).Single();
        Assert.That(restored.Package.HasQualityControl, Is.False);
        Assert.That(restored.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(new[] { "a.png", "picture.bmp" }));
        Close(restored);
    });

    [Test]
    public void MissingFile_DoesNotPreventRestoring() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        var document = _lab.Open(path);
        document.Images.AddFile(_lab.CreateFile("lost.png", 5));
        document.Images.AddFile(_lab.CreateFile("added.png", 6));
        File.Delete(document.Images.Wrap("lost.png").Uri);
        document.Package.Model.Name = NewName;
        await PackageLab.CrashAsync(document);

        var restored = (await RestartAsync()).Single();
        Assert.That(restored.Package.Model.Name, Is.EqualTo(NewName));
        Assert.That(restored.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(new[] { "a.png", "added.png" }));
        Assert.That(_lab.User.Messages[^1], Does.EndWith("lost.png"));
        Close(restored);
    });

    [Test]
    public async Task AutoSave_IsWritten_OnlyAfterChanges()
    {
        var path = _lab.CreatePackage("p.siq");
        var document = _lab.Open(path);
        await document.SaveToTempAsync();
        Assert.That(AutoSaveStorage.GetFolders(), Is.Empty);

        document.Package.Model.Name = "First";
        await document.SaveToTempAsync();
        var content = Path.Combine(AutoSaveStorage.Find(path)!.FullName, AutoSaveStorage.ContentFileName);
        File.Delete(content);

        await document.SaveToTempAsync();
        Assert.That(File.Exists(content), Is.False, "Nothing has been changed");

        document.Package.Model.Name = "Second";
        await document.SaveToTempAsync();
        Assert.That(File.ReadAllText(content), Does.Contain("Second"));

        await document.Save.ExecuteAsync(null);
        Assert.That(AutoSaveStorage.GetFolders(), Is.Empty);
        Close(document);
    }

    [Test]
    public void ChangesMadeDuringSaving_AreAutoSaved() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        var stream = new GateStream(File.OpenRead(path));
        var document = _lab.Open(path, stream);
        document.Package.Model.Name = "Saved";
        await document.SaveToTempAsync();

        stream.Pause();
        var saving = document.Save.ExecuteAsync(null);
        await stream.Reading;
        document.Package.Model.Name = NewName;
        var autoSaving = document.SaveToTempAsync(); // It waits for the end of saving
        stream.Resume();
        await saving;
        await autoSaving;

        Assert.That(PackageLab.ReadName(path), Is.EqualTo("Saved"));
        Assert.That(document.Changed, Is.True);
        document.Document.Dispose();

        var restored = (await RestartAsync()).Single();
        Assert.That(restored.Package.Model.Name, Is.EqualTo(NewName));
        Close(restored);
    });
}
