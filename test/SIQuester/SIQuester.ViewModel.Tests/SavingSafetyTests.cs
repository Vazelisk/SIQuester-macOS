using SIPackages;
using SIPackages.Core;
using SIQuester.Model;
using SIQuester.ViewModel.PlatformSpecific;
using SIQuester.ViewModel.Properties;
using SIQuester.ViewModel.Tests.Helpers;
using System.IO.Compression;

namespace SIQuester.ViewModel.Tests;

/// <summary>
/// Checks that nothing is lost when a package is saved in unusual conditions.
/// </summary>
[TestFixture]
internal sealed class SavingSafetyTests
{
    private const string NewName = "An hour of work";

    private PackageLab _lab = null!;

    [SetUp]
    public void Setup() => _lab = new PackageLab();

    [TearDown]
    public void TearDown() => _lab.Dispose();

    #region Closing and tabs

    [Test]
    public void Closing_WaitsForSaving() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        var stream = new GateStream(File.OpenRead(path));
        var document = _lab.Open(path, stream);
        document.Closed += item => item.Dispose();
        document.Package.Model.Name = NewName;

        stream.Pause();
        var saving = document.Save.ExecuteAsync(null);
        await stream.Reading;

        _lab.User.Answer = false; // "Do not save": the user has just done it
        var closing = document.Close.ExecuteAsync(null);
        stream.Resume();
        await saving;
        await closing;

        Assert.That(PackageLab.ReadName(path), Is.EqualTo(NewName));
        Assert.That(_lab.Reports, Is.Empty, "There is nothing to ask about");
    });

    [Test]
    public void File_IsOpenedOnce() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("Пакет й.siq");
        var main = _lab.CreateMain();

        // Impatient second double click, other letter case and the Unicode form used by macOS
        var documents = await Task.WhenAll(
            main.OpenFileAsync(path),
            main.OpenFileAsync(path),
            main.OpenFileAsync(Path.Combine(Path.GetDirectoryName(path)!, "пакет й.siq")));

        Assert.That(documents[1], Is.SameAs(documents[0]));
        Assert.That(documents[2], Is.SameAs(documents[0]));
        Assert.That(main.DocList, Is.EqualTo(new[] { documents[0] }));

        Assert.That(await main.OpenFileAsync(path.Normalize(System.Text.NormalizationForm.FormD)), Is.SameAs(documents[0]));
        documents[0]!.Dispose();
    });

    [Test]
    public void SaveAs_RefusesFile_OpenedInOtherTab() => UiLoop.Run(async () =>
    {
        var firstPath = _lab.CreatePackage("first.siq");
        var secondPath = _lab.CreatePackage("second.siq");
        var main = _lab.CreateMain();
        var (first, second) = (_lab.OpenUnlocked(firstPath), _lab.OpenUnlocked(secondPath));
        main.DocList.Add(first);
        main.DocList.Add(second);
        first.Package.Model.Name = NewName;

        _lab.User.SaveFileName = secondPath;
        await first.SaveAs.ExecuteAsync(null);

        Assert.That(PackageLab.ReadName(secondPath), Is.EqualTo("Package"));
        Assert.That(first.Path, Is.EqualTo(firstPath));
        Assert.That(first.Changed, Is.True);
        Assert.That(_lab.User.Messages, Is.EqualTo(new[] { string.Format(Resources.FileOpenedInOtherTab, secondPath) }));

        main.DocList.Remove(second);
        await first.SaveAs.ExecuteAsync(null);
        Assert.That(PackageLab.ReadName(secondPath), Is.EqualTo(NewName));
    });

    [Test]
    public async Task ClosingOfOtherPackage_DoesNotAffectPictures()
    {
        var other = _lab.Open(_lab.CreatePackage("other.siq", ("1.png", 10)));
        var path = _lab.CreatePackage("mine.siq", ("1.png", 1), ("11.png", 2), ("2.png", 3));
        var document = _lab.Open(path);

        var previews = new[] { "1.png", "11.png" }.Select(name => document.Images.Wrap(name).Uri).ToArray();
        document.Images.ReplaceFile(PackageLab.Picture(document, "2.png"), _lab.CreateFile("new.png", 9));
        PackageLab.Question(document).Remove!.Execute(null);
        await document.Save.ExecuteAsync(null);

        other.Images.Wrap("1.png");
        other.Dispose();
        Assert.That(previews.All(File.Exists), Is.True);

        document.OperationsManager.Undo.Execute(null);
        document.OperationsManager.Undo.Execute(null);
        await document.Save.ExecuteAsync(null);

        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["1.png"] = 1, ["11.png"] = 2, ["2.png"] = 3 }));
        Assert.That(PackageLab.References(document), Is.EqualTo(new[] { "1.png" }));
        document.Dispose();
    }

    [Test]
    public async Task PictureFromOtherTab_Stays_WhenThatTabIsClosed()
    {
        var other = _lab.Open(_lab.CreatePackage("other.siq", ("picture.png", 10)));
        var path = _lab.CreatePackage("mine.siq");
        var document = _lab.Open(path);

        document.Images.AddFile(other.Images.Wrap("picture.png").Uri, "picture.png");
        other.Dispose();
        await document.Save.ExecuteAsync(null);

        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["picture.png"] = 10 }));
        document.Dispose();
    }

    #endregion

    #region Files

    [Test]
    public async Task FileChangedByOtherProgram_IsNotOverwrittenSilently()
    {
        var path = _lab.CreatePackage("p.siq");
        var document = _lab.OpenUnlocked(path);
        ChangeOutside(path);
        document.Package.Model.Name = NewName;

        await document.Save.ExecuteAsync(null); // Cancelled
        Assert.That(PackageLab.ReadName(path), Is.EqualTo("Changed outside"));
        Assert.That(document.Changed, Is.True);
        Assert.That(_lab.User.Messages, Is.EqualTo(new[] { string.Format(Resources.FileChangedOutside, path) }));

        _lab.User.Option = Resources.SaveUnderOtherName;
        _lab.User.SaveFileName = _lab.PathOf("copy.siq");
        await document.Save.ExecuteAsync(null);
        Assert.That(PackageLab.ReadName(path), Is.EqualTo("Changed outside"));
        Assert.That(PackageLab.ReadName(_lab.PathOf("copy.siq")), Is.EqualTo(NewName));
        Assert.That(document.Changed, Is.False);
        document.Dispose();
    }

    [Test]
    public async Task FileChangedByOtherProgram_CanBeOverwritten()
    {
        var path = _lab.CreatePackage("p.siq");
        var document = _lab.OpenUnlocked(path);
        ChangeOutside(path);
        document.Package.Model.Name = NewName;

        _lab.User.Option = Resources.Overwrite;
        await document.Save.ExecuteAsync(null);
        Assert.That(PackageLab.ReadName(path), Is.EqualTo(NewName));
        Assert.That(_lab.User.Messages, Has.Count.EqualTo(1));

        document.Package.Info.Comments.Text = "One more change";
        await document.Save.ExecuteAsync(null);
        Assert.That(_lab.User.Messages, Has.Count.EqualTo(1), "The question must not be repeated");
        document.Dispose();
    }

    /// <summary>
    /// A package has been unpacked, changed in Finder and packed again.
    /// </summary>
    [TestCase("Images/.DS_Store")]
    [TestCase("Images/Thumbs.db")]
    public async Task PackageWithServiceFiles_IsSaved(string file)
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        PackageLab.AddEntry(path, file, 5);
        var document = _lab.Open(path);
        Assert.That(document.Images.Files.Select(item => item.Name), Is.EqualTo(new[] { "a.png" }));

        document.Package.Model.Name = NewName;
        await document.Save.ExecuteAsync(null);

        Assert.That(_lab.Reports, Is.Empty);
        Assert.That(document.Changed, Is.False);
        Assert.That(PackageLab.ReadName(path), Is.EqualTo(NewName));
        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["a.png"] = 1 }));
        document.Dispose();
    }

    private void ChangeOutside(string path)
    {
        var otherPath = _lab.CreatePackage("other.siq", ("new.png", 2));
        var other = _lab.Open(otherPath);
        other.Package.Model.Name = "Changed outside";
        other.SaveAsInternalAsync(otherPath).AsTask().Wait();
        other.Dispose();

        File.Copy(otherPath, path, true);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task UnreadableFile_IsOpenedAgain(bool saveAs)
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        var stream = new GateStream(File.OpenRead(path));
        var document = _lab.Open(path, stream);
        document.Package.Model.Name = NewName;

        stream.Break(); // A network volume has been connected again after sleep. The file is available by its path
        var target = saveAs ? _lab.PathOf("copy.siq") : path;
        _lab.User.SaveFileName = target;
        await (saveAs ? document.SaveAs : document.Save).ExecuteAsync(null);

        Assert.That(_lab.Reports, Is.Empty);
        Assert.That(PackageLab.ReadName(target), Is.EqualTo(NewName));
        Assert.That(PackageLab.ReadPictures(target), Is.EqualTo(new Dictionary<string, int> { ["a.png"] = 1 }));
        document.Dispose();
    }

    [Test]
    public async Task FailedSaving_KeepsChanges()
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        var document = _lab.Open(path);
        document.Images.AddFile(_lab.CreateFile("b.png", 2));
        document.Package.Model.Name = NewName;

        _lab.User.SaveFileName = _lab.PathOf(Path.Combine("disconnected disk", "copy.siq"));
        await document.SaveAs.ExecuteAsync(null);
        Assert.That(_lab.Errors, Has.Count.EqualTo(1));
        Assert.That(document.Changed, Is.True);
        Assert.That(document.Path, Is.EqualTo(path));

        await document.Save.ExecuteAsync(null);
        Assert.That(PackageLab.ReadName(path), Is.EqualTo(NewName));
        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["a.png"] = 1, ["b.png"] = 2 }));
        document.Dispose();
    }

    [Test]
    [Platform("Win")] // A locked file imitates a lost disk. On macOS an opened file can be replaced
    public async Task NewVersion_IsKept_WhenTargetCannotBeWritten()
    {
        var dataFolder = AppFolders.UserDataFolder;
        AppFolders.UserDataFolder = _lab.PathOf("data");

        try
        {
            var path = _lab.CreatePackage("p.siq", ("a.png", 1), ("b.png", 2));
            var document = _lab.OpenUnlocked(path);
            PackageLab.Picture(document, "a.png").Model.Name = "renamed.png";
            document.Package.Model.Name = NewName;

            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                await document.Save.ExecuteAsync(null);
            }

            var expected = new Dictionary<string, int> { ["renamed.png"] = 1, ["b.png"] = 2 };
            var keptPath = Directory.GetFiles(_lab.PathOf("data"), "p.siq", SearchOption.AllDirectories).Single();
            Assert.That(_lab.Errors.Single().Message, Does.EndWith(string.Format(Resources.NewVersionKept, keptPath)));
            Assert.That(PackageLab.ReadPictures(keptPath), Is.EqualTo(expected));
            Assert.That(document.Changed, Is.True);

            // Copies of the package are not accumulated while the user tries again
            document.Package.Model.Name = NewName + "!";

            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                await document.Save.ExecuteAsync(null);
            }

            keptPath = GetKeptFiles().Single();
            Assert.That(PackageLab.ReadName(keptPath), Is.EqualTo(NewName + "!"));
            Assert.That(PackageLab.ReadPictures(keptPath), Is.EqualTo(expected));

            // Work can be continued and saved to another disk
            Assert.That(PackageLab.Read(document.Images, "renamed.png"), Is.EqualTo(new byte[] { 1 }));
            await document.SaveAsInternalAsync(_lab.PathOf("copy.siq"));
            Assert.That(PackageLab.ReadName(_lab.PathOf("copy.siq")), Is.EqualTo(NewName + "!"));
            Assert.That(PackageLab.ReadPictures(_lab.PathOf("copy.siq")), Is.EqualTo(expected));
            Assert.That(GetKeptFiles(), Is.Empty);
            document.Dispose();

            string[] GetKeptFiles() => Directory.GetFiles(_lab.PathOf("data"), "p*.siq", SearchOption.AllDirectories);
        }
        finally
        {
            AppFolders.UserDataFolder = dataFolder;
        }
    }

    [Test]
    public async Task ForgottenTemporaryFile_IsDeleted()
    {
        var path = _lab.CreatePackage("p.siq");
        var (old, recent) = (_lab.PathOf(".p.tmp"), _lab.PathOf(".other.tmp"));
        File.WriteAllText(old, "The application has been terminated while saving");
        File.WriteAllText(recent, "Other package is being saved now");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));

        var document = _lab.Open(path);
        document.Package.Model.Name = NewName;
        await document.Save.ExecuteAsync(null);
        document.Dispose();

        Assert.That(File.Exists(old), Is.False);
        Assert.That(File.Exists(recent), Is.True);
    }

    [Test]
    public void Template_ContainsRightPictures_WhenPackageIsBeingSaved() => UiLoop.Run(async () =>
    {
        var dataFolder = AppFolders.UserDataFolder;
        AppFolders.UserDataFolder = _lab.PathOf("data");

        try
        {
            var path = _lab.CreatePackage("p.siq", ("a.png", 1), ("b.png", 2));
            var stream = new GateStream(File.OpenRead(path));
            var document = _lab.Open(path, stream);

            // Names are exchanged
            var (a, b) = (PackageLab.Picture(document, "a.png"), PackageLab.Picture(document, "b.png"));
            a.Model.Name = "temp.png";
            b.Model.Name = "a.png";
            a.Model.Name = "b.png";

            stream.Pause();
            var saving = document.Save.ExecuteAsync(null);
            await stream.Reading;

            _lab.User.Text = "My template";
            var templateSaving = document.SaveAsTemplate.ExecuteAsync(null);
            stream.Resume();
            await saving;
            await templateSaving;

            var template = Directory.GetFiles(_lab.PathOf("data"), "*.siq", SearchOption.AllDirectories).Single();
            var expected = new Dictionary<string, int> { ["b.png"] = 1, ["a.png"] = 2 };

            Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(expected));
            Assert.That(PackageLab.ReadPictures(template), Is.EqualTo(expected));
            document.Dispose();
        }
        finally
        {
            AppFolders.UserDataFolder = dataFolder;
        }
    });

    #endregion

    #region Unusual packages

    [Test]
    public async Task FileInNestedFolder_CanBeRenamedAndDeleted()
    {
        var path = _lab.CreatePackage("nested.siq", ("b.png", 1), ("c.png", 2));
        PackageLab.RenameEntry(path, "Images/b.png", "Images/sub/b.png");
        PackageLab.RenameEntry(path, "Images/c.png", "Images/sub/c.png");
        var document = _lab.Open(path);

        PackageLab.Picture(document, "b.png").Model.Name = "renamed.png";
        document.Images.DeleteItem.Execute(PackageLab.Picture(document, "c.png"));
        await document.Save.ExecuteAsync(null);

        Assert.That(_lab.Errors, Is.Empty);
        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["renamed.png"] = 1 }));
        document.Dispose();
    }

    [Test]
    public async Task DuplicatedFile_CanBeReplacedAndDeleted()
    {
        var path = _lab.CreatePackage("duplicates.siq", ("a.png", 1), ("c.png", 2));
        PackageLab.AddEntry(path, "Images/a.png", 7);
        PackageLab.AddEntry(path, "Images/c.png", 8);

        var document = _lab.Open(path);
        document.Images.ReplaceFile(PackageLab.Picture(document, "a.png"), _lab.CreateFile("new.png", 9));
        document.Images.DeleteItem.Execute(PackageLab.Picture(document, "c.png"));
        await document.Save.ExecuteAsync(null);

        Assert.That(_lab.Errors, Is.Empty);
        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["a.png"] = 9 }));
        document.Dispose();
    }

    [Test]
    public async Task PictureStoredUnderTwoNames_CanBeReplacedAndDeleted()
    {
        var path = _lab.CreatePackage("p.siq", ("a b.png", 1), ("c d.png", 2)); // They are written as a%20b.png and c%20d.png
        PackageLab.AddEntry(path, "Images/a b.png", 3); // The author has put new versions there with an archiver
        PackageLab.AddEntry(path, "Images/c d.png", 4);

        var document = _lab.Open(path);
        document.Images.ReplaceFile(PackageLab.Picture(document, "a b.png"), _lab.CreateFile("new.png", 9));
        document.Images.DeleteItem.Execute(PackageLab.Picture(document, "c d.png"));
        await document.Save.ExecuteAsync(null);

        Assert.That(_lab.Reports, Is.Empty);
        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["a b.png"] = 9, ["a b (2).png"] = 1, ["c d (2).png"] = 2 }), "The author sees every file");
        document.Dispose();
    }

    [Test]
    public async Task PictureWithEscapedSlash_DoesNotPreventSaving()
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        PackageLab.RenameEntry(path, "Images/a.png", "Images/1%2F2.png", "a.png", "1/2.png");

        var document = _lab.Open(path);
        document.Package.Model.Name = NewName;
        await document.Save.ExecuteAsync(null);

        Assert.That(_lab.Reports, Is.Empty);
        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["1/2.png"] = 1 }));
        document.Dispose();
    }

    [Test]
    public async Task PackageWithDamagedHeaderOfPicture_CanBeSaved_AfterDeletingIt()
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1), ("b.png", 2));
        var bytes = File.ReadAllBytes(path);
        bytes.AsSpan(bytes.AsSpan().IndexOf("Images/a.png"u8) - 30, 4).Clear();
        File.WriteAllBytes(path, bytes);

        var document = _lab.Open(path);
        document.Package.Model.Name = NewName;
        await document.Save.ExecuteAsync(null);
        Assert.That(_lab.Errors.Single().Message, Does.Contain("a.png"), "The author must know which file is lost");
        Assert.That(document.Changed, Is.True);

        document.Images.DeleteItem.Execute(PackageLab.Picture(document, "a.png"));
        await document.Save.ExecuteAsync(null);
        Assert.That(PackageLab.ReadName(path), Is.EqualTo(NewName));
        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["b.png"] = 2 }));
        document.Dispose();
    }

    [Test]
    public async Task EmptyFinal_IsSaved()
    {
        var path = _lab.CreatePackage("p.siq");
        var document = _lab.Open(path);

        foreach (var name in new[] { "Final", "Extra round" })
        {
            document.Package.AddRound.Execute(null);
            document.Package.Rounds[^1].Model.Name = name;
        }

        document.Package.Rounds[1].Model.Type = RoundTypes.Final;
        document.Package.Rounds[2].AddTheme.Execute(null);
        await document.Save.ExecuteAsync(null);
        document.Dispose();

        document = _lab.Open(path);
        Assert.That(_lab.Reports, Is.Empty);

        Assert.That(
            document.Package.Rounds.Select(round => $"{round.Model.Name}, {round.Model.Type}, {round.Themes.Count}"),
            Is.EqualTo(new[] { "Round, standart, 1", "Final, final, 0", "Extra round, standart, 1" }));

        document.Dispose();
    }

    [Test]
    public void PackageCompressedWithFolder_IsCorrected() => UiLoop.Run(async () =>
    {
        var source = _lab.CreatePackage("source.siq", ("a.png", 1));
        var path = _lab.PathOf("compressed.siq");

        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var sourceArchive = ZipFile.OpenRead(source);

            foreach (var entry in sourceArchive.Entries)
            {
                using var from = entry.Open();
                using var to = archive.CreateEntry($"Мой пакет/{entry.FullName}").Open();
                from.CopyTo(to);
            }
        }

        var document = (await _lab.CreateMain().OpenFileAsync(path))!;
        Assert.That(document.QuestionCount, Is.EqualTo(2));
        Assert.That(document.Changed, Is.True);
        Assert.That(_lab.User.Messages, Is.EqualTo(new[] { Resources.PackageStructureCorrected }));

        await document.Save.ExecuteAsync(null);
        document.Dispose();

        using var result = ZipFile.OpenRead(path);
        Assert.That(result.GetEntry("content.xml"), Is.Not.Null);
        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["a.png"] = 1 }));
    });

    [TestCase(false)]
    [TestCase(true)]
    public async Task PackageWithDamagedPicture_CanBeSaved(bool deletePicture)
    {
        var path = _lab.CreatePackage("damaged.siq");

        using (var archive = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            using var picture = archive.CreateEntry("Images/a.png", CompressionLevel.Optimal).Open();
            picture.Write([.. Enumerable.Range(0, 20000).Select(i => (byte)(i * 7 % 251))]);
        }

        // Several bytes of the compressed data are damaged
        var bytes = File.ReadAllBytes(path);
        var name = "Images/a.png"u8;
        bytes.AsSpan(bytes.AsSpan().IndexOf(name) + name.Length, 20).Fill(0xFF);
        File.WriteAllBytes(path, bytes);

        var document = _lab.Open(path);
        document.Package.Model.Name = NewName;

        if (deletePicture)
        {
            document.Images.DeleteItem.Execute(PackageLab.Picture(document, "a.png"));
        }

        await document.Save.ExecuteAsync(null);

        Assert.That(_lab.Errors, Is.Empty);
        Assert.That(PackageLab.ReadName(path), Is.EqualTo(NewName));
        document.Dispose();
    }

    #endregion

    #region Copying and undo

    [Test]
    public async Task PastedQuestion_GetsPortableFileNames()
    {
        var sourcePath = _lab.CreatePackage("source.siq", ("x.png", 5));
        PackageLab.RenameEntry(sourcePath, "Images/x.png", "Images/AC%2FDC.png", "x.png", "AC/DC.png");
        var source = _lab.Open(sourcePath);
        Assert.That(PackageLab.Read(source.Images, "AC/DC.png"), Is.EqualTo(new byte[] { 5 }));

        var path = _lab.CreatePackage("target.siq");
        var document = _lab.Open(path);
        CopyQuestion(source, document);
        source.Dispose();
        await document.Save.ExecuteAsync(null);

        Assert.That(_lab.Reports, Is.Empty);
        var name = PackageLab.References(document, 2).Single();
        Assert.That(name, Does.Not.Contain("/"));
        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { [name] = 5 }));
        document.Dispose();
    }

    [Test]
    public void PastedQuestion_DoesNotShowOtherPicture_WhenCopiedFilesHaveBeenDeleted()
    {
        var source = _lab.Open(_lab.CreatePackage("source.siq", ("1.png", 1)));
        source.ActiveNode = PackageLab.Question(source);
        source.Copy.Execute(null);
        source.Dispose();
        Directory.Delete(PackageLab.TempFolder, true); // The application has been restarted, and the system clipboard keeps the data

        var document = _lab.Open(_lab.CreatePackage("target.siq", ("1.png", 77)));
        document.ActiveNode = document.Package.Rounds[0].Themes[0];
        document.Paste.Execute(null);

        Assert.That(PackageLab.References(document, 2).Single(), Is.Not.EqualTo("1.png"));
        Assert.That(_lab.User.Messages, Is.EqualTo(new[] { string.Format(Resources.PastedMediaMissing, "1.png") }));
        document.Dispose();
    }

    [Test]
    public async Task FilesOfScripts_AreKeptRenamedAndCopied()
    {
        var path = _lab.CreatePackage("p.siq", ("script.png", 1), ("unused.png", 2), ("1 (1).png", 3));
        var document = _lab.Open(path);

        // A question of a custom type shows its picture by a script. The other one refers to a file by its name inside the archive
        var step = new Step { Type = StepTypes.ShowContent };
        var item = new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "script.png" };
        step.Parameters[StepParameterNames.Content] = new StepParameter { Type = StepParameterTypes.Content, ContentValue = [item] };
        PackageLab.Question(document).Model.Script = new Script { Steps = { step } };
        PackageLab.Body(document).RemoveAt(1);
        PackageLab.Body(document, 1)[1].Model.Value = "1 (1).png";
        PackageLab.Body(document, 2)[1].Model.Value = "1%20(1).png";

        _lab.User.Answer = true;
        await document.RemoveUnusedFilesAsync();
        Assert.That(document.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(new[] { "script.png", "1 (1).png" }));

        PackageLab.Picture(document, "script.png").Model.Name = "renamed.png";
        Assert.That(item.Value, Is.EqualTo("renamed.png"));
        document.OperationsManager.Undo.Execute(null);
        Assert.That(item.Value, Is.EqualTo("script.png"));
        document.OperationsManager.Redo.Execute(null);

        var target = _lab.Open(_lab.CreatePackage("target.siq"));
        CopyQuestion(document, target);
        Assert.That(target.Images.Files.Select(file => file.Model.Name), Is.EqualTo(new[] { "renamed.png" }));
        document.Dispose();
        target.Dispose();
    }

    private static void CopyQuestion(QDocument source, QDocument target)
    {
        source.ActiveNode = PackageLab.Question(source);
        source.Copy.Execute(null);
        target.ActiveNode = target.Package.Rounds[0].Themes[0];
        target.Paste.Execute(null);
    }

    [Test]
    public void UndoOfRenaming_RestoresBrokenReference()
    {
        var document = _lab.Open(_lab.CreatePackage("p.siq", ("a.png", 1), ("b.png", 2)));
        PackageLab.Body(document, 1)[1].Model.Value = "missing.png";

        PackageLab.Picture(document, "a.png").Model.Name = "missing.png";
        Assert.That(PackageLab.References(document), Is.EqualTo(new[] { "missing.png" }));

        document.OperationsManager.Undo.Execute(null);
        Assert.That(PackageLab.References(document), Is.EqualTo(new[] { "a.png" }));
        Assert.That(PackageLab.References(document, 1), Is.EqualTo(new[] { "missing.png" }));

        document.OperationsManager.Redo.Execute(null);
        Assert.That(PackageLab.References(document), Is.EqualTo(new[] { "missing.png" }));
        Assert.That(document.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(new[] { "missing.png", "b.png" }));
        document.Dispose();
    }

    [Test]
    public async Task UndoOfReplacement_KeepsPicture_WhenPreviousVersionIsNotAvailable()
    {
        var path = _lab.CreatePackage("p.siq");
        var document = _lab.Open(path);
        var picture = document.Images.AddFile(_lab.CreateFile("a.png", 1));
        var previousFile = document.Images.Wrap("a.png").Uri;
        document.Images.ReplaceFile(picture, _lab.CreateFile("new.png", 2));
        File.Delete(previousFile); // The temporary folder has been cleaned by the user

        document.OperationsManager.Undo.Execute(null);
        Assert.That(_lab.Errors, Has.Count.EqualTo(1));

        await document.Save.ExecuteAsync(null);
        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["a.png"] = 2 }));
        document.Dispose();
    }

    #endregion
}
