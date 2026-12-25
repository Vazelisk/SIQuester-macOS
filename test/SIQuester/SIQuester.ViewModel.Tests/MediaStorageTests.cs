using Microsoft.Extensions.DependencyInjection;
using SIPackages;
using SIPackages.Core;
using SIPackages.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Tests.Helpers;

namespace SIQuester.ViewModel.Tests;

/// <summary>
/// Checks that media files are never lost or mixed up, whatever is done with them before and after saving.
/// </summary>
[TestFixture]
internal sealed class MediaStorageTests
{
    private IServiceProvider _serviceProvider = null!;
    private IDocumentViewModelFactory _factory = null!;
    private string _folder = null!;
    private QDocument _document = null!;
    private string _path = null!;

    [SetUp]
    public async Task Setup()
    {
        IsolatedTempFolder.EnsureIsolated();

        _serviceProvider = TestHelper.CreateServiceProvider();
        _factory = _serviceProvider.GetRequiredService<IDocumentViewModelFactory>();
        _folder = Path.Combine(Path.GetTempPath(), "SIQuester.Tests", Guid.NewGuid().ToString());
        Directory.CreateDirectory(_folder);

        AppSettings.Default.AskToSetTagsOnSave = false;
        AppSettings.Default.SetRightAnswerFromFileName = false;
        AppSettings.Default.RemoveLinks = true;

        _path = Path.Combine(_folder, "package.siq");
        _document = CreateDocument(_path);

        // The first question refers to "a.png" (1) and "b.png" (2), the content of a file is a single byte
        Body(0).TryImportMedia(CreateFile("a.png", 1));
        Body(0).TryImportMedia(CreateFile("b.png", 2));
        await _document.Save.ExecuteAsync(null);
    }

    [TearDown]
    public void TearDown()
    {
        _document.Dispose();
        (_serviceProvider as IDisposable)?.Dispose();
    }

    private QDocument CreateDocument(string path = "")
    {
        var document = SIDocument.Create("Package", "Author");
        var theme = document.Package.CreateRound(RoundTypes.Standart, "Round").CreateTheme("Theme");

        for (var i = 0; i < 2; i++)
        {
            var question = new Question { Price = 100 * (i + 1) };

            question.Parameters[QuestionParameterNames.Question] = new StepParameter
            {
                Type = StepParameterTypes.Content,
                ContentValue = [new ContentItem { Type = ContentTypes.Text, Value = "Text" }]
            };

            question.Right.Add("Answer");
            theme.Questions.Add(question);
        }

        var viewModel = _factory.CreateViewModelFor(document, "Package");
        viewModel.Path = path;
        return viewModel;
    }

    private string CreateFile(string name, params byte[] content)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_folder, Guid.NewGuid().ToString("N")));
        var path = Path.Combine(folder.FullName, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    private ContentItemsViewModel Body(int question, QDocument? document = null) =>
        (document ?? _document).Package.Rounds[0].Themes[0].Questions[question].Parameters
            .First(parameter => parameter.Key == QuestionParameterNames.Question).Value.ContentValue!;

    private MediaItemViewModel GetFile(string name) => _document.Images.Files.Single(file => file.Model.Name == name);

    private void Undo() => _document.OperationsManager.Undo.Execute(null);

    private void Redo() => _document.OperationsManager.Redo.Execute(null);

    private static byte[] Read(MediaStorageViewModel storage, string name)
    {
        using var stream = storage.TryGetStreamInfo(name)!.Stream;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    /// <summary>
    /// Checks images of the opened document and of the file on disk: names, content and references of the first question.
    /// </summary>
    private async Task CheckAsync(params (string Name, byte Content)[] files)
    {
        await CheckSavedAsync(files);

        // Reopened package must be the same
        using var saved = SIDocument.Load(File.OpenRead(_path));

        Assert.Multiple(() =>
        {
            Assert.That(saved.Images, Is.EquivalentTo(files.Select(file => file.Name)));

            foreach (var (name, content) in files)
            {
                using var stream = saved.Images.GetFile(name)!.Stream;
                Assert.That(stream.ReadByte(), Is.EqualTo(content), $"{name} in the package");
                Assert.That(saved.TryGetFileHash("Images", name, out var hash), Is.True);
                Assert.That(hash, Is.EqualTo(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData([content]))), $"Hash of {name}");
            }
        });
    }

    private async Task CheckSavedAsync((string Name, byte Content)[] files)
    {
        checkDocument("before saving");
        await _document.Save.ExecuteAsync(null);
        checkDocument("after saving");

        Assert.That(_document.Changed, Is.False);
        Assert.That(_document.Images.HasPendingChanges, Is.False);

        void checkDocument(string moment) => Assert.Multiple(() =>
        {
            Assert.That(_document.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(files.Select(file => file.Name)), moment);

            foreach (var (name, content) in files)
            {
                Assert.That(Read(_document.Images, name), Is.EqualTo(new[] { content }), $"{name} {moment}");
            }
        });
    }

    private string[] GetReferences() => [.. Body(0).Where(item => item.Model.IsRef).Select(item => item.Model.Value)];

    #region Renaming

    [Test]
    public async Task RenamedFile_CanBeDeletedBeforeSaving()
    {
        GetFile("a.png").Model.Name = "c.png";
        _document.Images.DeleteItem.Execute(GetFile("c.png"));

        await CheckAsync(("b.png", 2));
    }

    [Test]
    public async Task File_CanBeRenamedManyTimes()
    {
        var file = GetFile("a.png");

        foreach (var name in new[] { "x.png", "a.png", "x.png", "y.png", "a.png", "z.png" })
        {
            file.Model.Name = name;
            Assert.That(GetReferences()[0], Is.EqualTo(name));
            Assert.That(async () => await _document.SaveToTempAsync(), Throws.Nothing);
        }

        await CheckAsync(("z.png", 1), ("b.png", 2));
        Assert.That(GetReferences(), Is.EqualTo(new[] { "z.png", "b.png" }));
    }

    [Test]
    public async Task Files_CanExchangeNames()
    {
        GetFile("a.png").Model.Name = "temp.png";
        GetFile("b.png").Model.Name = "a.png";
        GetFile("temp.png").Model.Name = "b.png";

        await CheckAsync(("b.png", 1), ("a.png", 2));
        Assert.That(GetReferences(), Is.EqualTo(new[] { "b.png", "a.png" }));

        // Names have changed their meaning: cached copies of old files must not be used
        GetFile("a.png").Model.Name = "c.png";
        await CheckAsync(("b.png", 1), ("c.png", 2));
    }

    [Test]
    public async Task Rename_IsOneUndoStep_WithReferencesAndLogo()
    {
        _document.Package.Model.Logo = "@a.png";
        GetFile("a.png").Model.Name = "c.png";

        Assert.That(GetReferences(), Is.EqualTo(new[] { "c.png", "b.png" }));
        Assert.That(_document.Package.Model.Logo, Is.EqualTo("@c.png"));

        Undo();
        Assert.That(GetReferences(), Is.EqualTo(new[] { "a.png", "b.png" }));
        Assert.That(_document.Package.Model.Logo, Is.EqualTo("@a.png"));
        Assert.That(_document.Images.HasPendingChanges, Is.False);

        Redo();
        Assert.That(GetReferences(), Is.EqualTo(new[] { "c.png", "b.png" }));
        Assert.That(_document.Package.Model.Logo, Is.EqualTo("@c.png"));
        await CheckAsync(("c.png", 1), ("b.png", 2));

        Undo();
        Assert.That(GetReferences(), Is.EqualTo(new[] { "a.png", "b.png" }));
        await CheckAsync(("a.png", 1), ("b.png", 2));
    }

    [TestCase("50%.png", "50.png")]
    [TestCase("x/y.png", "x_y.png")]
    [TestCase("a:b*c?.png", "a_b_c_.png")]
    [TestCase("  c.png ", "c.png")]
    [TestCase("без расширения", "без расширения.png")]
    [TestCase("", "a.png")]
    [TestCase("   ", "a.png")]
    [TestCase("b.png", "a.png", TestName = "Used name is refused")]
    public async Task EnteredName_IsCorrected(string name, string expected)
    {
        var file = GetFile("a.png");
        file.Model.Name = name;

        Assert.That(file.Model.Name, Is.EqualTo(expected));
        Assert.That(GetReferences(), Is.EqualTo(new[] { expected, "b.png" }));
        await CheckAsync((expected, 1), ("b.png", 2));
    }

    [Test]
    public async Task RestoredFile_CanBeRenamed()
    {
        _document.Images.DeleteItem.Execute(GetFile("a.png"));
        Undo();
        GetFile("a.png").Model.Name = "c.png";

        Assert.That(GetReferences(), Is.EqualTo(new[] { "c.png", "b.png" }));
        await CheckAsync(("c.png", 1), ("b.png", 2));
    }

    #endregion

    #region Deleting and replacing

    [Test]
    public async Task Deletion_CanBeUndone_BeforeAndAfterSaving()
    {
        var index = _document.Images.Files.IndexOf(GetFile("a.png"));
        _document.Images.DeleteItem.Execute(GetFile("a.png"));
        Undo();
        Assert.That(_document.Images.Files.IndexOf(GetFile("a.png")), Is.EqualTo(index));
        Assert.That(_document.Images.HasPendingChanges, Is.False);

        Redo();
        await CheckAsync(("b.png", 2));

        Undo();
        await CheckAsync(("a.png", 1), ("b.png", 2));

        Redo();
        await CheckAsync(("b.png", 2));
    }

    [Test]
    public async Task DeletedQuestion_ReturnsWithMedia_AfterSaving()
    {
        _document.Package.Rounds[0].Themes[0].Questions[0].Remove!.Execute(null);
        Assert.That(_document.Images.Files, Is.Empty);
        await CheckAsync();

        Undo();
        Assert.That(GetReferences(), Is.EqualTo(new[] { "a.png", "b.png" }));
        await CheckAsync(("a.png", 1), ("b.png", 2));
    }

    /// <summary>
    /// The question is deleted while its picture is waiting for loading. After "Undo" there was a warning instead of the picture until the package was opened again.
    /// </summary>
    [Test]
    public async Task PictureOfReturnedQuestion_IsLoaded([Values] bool isWholeRound)
    {
        AppSettings.Default.RemoveLinks = false;
        var round = _document.Package.Rounds[0];
        var picture = Body(0).First(item => item.Model.IsRef);
        (isWholeRound ? round.Remove : round.Themes[0].Questions[0].Remove)!.Execute(null);

        Assert.That(await picture.LoadMediaAsync(), Is.Null);
        Assert.That(picture.ErrorMessage, Is.Null);

        Undo();
        Assert.That(await picture.LoadMediaAsync(), Is.Not.Null);
        Assert.That(picture.ErrorMessage, Is.Null);
    }

    [Test]
    public async Task ReplacedFile_IsWritten_AndUndone()
    {
        var newFile = _document.Images.ReplaceFile(GetFile("a.png"), CreateFile("other.png", 9));
        Assert.That(newFile.Model.Name, Is.EqualTo("a.png"));
        Assert.That(_document.Images.GetLength("a.png"), Is.EqualTo(1));
        await CheckAsync(("a.png", 9), ("b.png", 2));

        Undo();
        await CheckAsync(("a.png", 1), ("b.png", 2));

        Redo();
        await CheckAsync(("a.png", 9), ("b.png", 2));
    }

    [Test]
    public async Task RenamedAndReplacedFile_IsWrittenOnce()
    {
        GetFile("a.png").Model.Name = "b1.png";
        _document.Images.ReplaceFile(GetFile("b1.png"), CreateFile("other.png", 9));

        await CheckAsync(("b1.png", 9), ("b.png", 2));
    }

    [Test]
    public async Task NameOfDeletedFile_CanBeUsedAgain()
    {
        _document.Images.DeleteItem.Execute(GetFile("a.png"));
        _document.Images.AddFile(CreateFile("a.png", 7));
        await CheckAsync(("a.png", 7), ("b.png", 2));

        // Another file gets the name of a file that has already been unpacked
        _document.Images.DeleteItem.Execute(GetFile("a.png"));
        GetFile("b.png").Model.Name = "a.png";
        await CheckAsync(("a.png", 2));
    }

    #endregion

    #region Adding

    [Test]
    public async Task OriginalFile_IsNotNeeded_AfterAdding()
    {
        var path = CreateFile("c.png", 3);
        _document.Images.AddFile(path);
        File.Delete(path);

        await CheckAsync(("a.png", 1), ("b.png", 2), ("c.png", 3));

        _document.Images.DeleteItem.Execute(GetFile("c.png"));
        await CheckAsync(("a.png", 1), ("b.png", 2));

        Undo();
        await CheckAsync(("a.png", 1), ("b.png", 2), ("c.png", 3));
    }

    [Test]
    public async Task ChangeOfOriginalFile_DoesNotAffectPackage()
    {
        var path = CreateFile("c.png", 3);
        _document.Images.AddFile(path);
        File.WriteAllBytes(path, [4, 5, 6]);

        await CheckAsync(("a.png", 1), ("b.png", 2), ("c.png", 3));
    }

    [Test]
    public void NamesThatDifferOnlyByCase_AreNotCreated()
    {
        var item = _document.Images.AddFile(CreateFile("A.PNG", 3));
        Assert.That(item.Model.Name, Is.EqualTo("A_0.PNG"));
    }

    [Test]
    public void MissingFile_IsNotAdded()
    {
        var count = _document.Images.Files.Count;
        Assert.That(() => _document.Images.AddFile(Path.Combine(_folder, "missing.png")), Throws.InstanceOf<FileNotFoundException>());
        Assert.That(_document.Images.Files, Has.Count.EqualTo(count));

        var itemCount = Body(0).Count;
        Body(0).TryImportMedia(Path.Combine(_folder, "missing.png"));
        Assert.That(Body(0), Has.Count.EqualTo(itemCount), "A reference without a file must not be created");
    }

    [Test]
    public void ImportedMedia_IsOneUndoStep()
    {
        Body(1).TryImportMedia(CreateFile("c.png", 3));
        Undo();

        Assert.That(_document.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(new[] { "a.png", "b.png" }));
        Assert.That(Body(1).Single().Model.Value, Is.EqualTo("Text"));
    }

    [Test]
    public void Files_AreSortedLikeInFileManagers()
    {
        var names = new[] { "film10_1.jpg", "film2_10.jpg", "Film2_2.jpg", "film1.jpg", "ёж.jpg", "елка.jpg" };

        Assert.That(
            names.Order(FileNameComparer.Instance),
            Is.EqualTo(new[] { "film1.jpg", "Film2_2.jpg", "film2_10.jpg", "film10_1.jpg", "ёж.jpg", "елка.jpg" }));
    }

    #endregion

    #region Saving in background

    [Test]
    public async Task ChangesMadeDuringSaving_StayUnsaved()
    {
        _document.Package.Model.Name = "Before";
        var saving = _document.Save.ExecuteAsync(null);
        Assert.That(_document.IsSaving, Is.True, "The data has already been captured");

        _document.Package.Model.Name = "Changed during saving";
        GetFile("a.png").Model.Name = "c.png";
        _document.Images.AddFile(CreateFile("d.png", 4));
        await saving;

        Assert.That(_document.IsSaving, Is.False);
        Assert.That(_document.Changed, Is.True);
        Assert.That(_document.Images.HasPendingChanges, Is.True);

        using (var saved = SIDocument.Load(File.OpenRead(_path)))
        {
            Assert.That(saved.Package.Name, Is.EqualTo("Before"));
            Assert.That(saved.Images, Is.EquivalentTo(new[] { "a.png", "b.png" }));
        }

        await CheckAsync(("c.png", 1), ("b.png", 2), ("d.png", 4));

        using var savedAgain = SIDocument.Load(File.OpenRead(_path));
        Assert.That(savedAgain.Package.Name, Is.EqualTo("Changed during saving"));
    }

    [Test]
    public async Task MediaIsAvailable_WhileDocumentIsBeingSaved()
    {
        _document.Images.AddFile(CreateFile("big.png", new byte[20_000_000]));
        var saving = _document.Save.ExecuteAsync(null);

        // The interface thread is blocked here. Saving must not need it, otherwise the application hangs forever
        var reading = Task.Run(() => Read(_document.Images, "a.png"));
        Assert.That(reading.Wait(TimeSpan.FromSeconds(20)), Is.True);
        Assert.That(reading.Result, Is.EqualTo(new byte[] { 1 }));

        await saving;
    }

    [Test]
    public async Task ParallelSaves_AreExecutedOneByOne()
    {
        var tasks = new List<Task>();

        for (var i = 0; i < 5; i++)
        {
            _document.Package.Model.Name = $"Name {i}";
            tasks.Add(_document.Save.ExecuteAsync(null));
            tasks.Add(_document.SaveToTempAsync().AsTask());
        }

        await Task.WhenAll(tasks);

        Assert.That(_document.Changed, Is.False);
        using var saved = SIDocument.Load(File.OpenRead(_path));
        Assert.That(saved.Package.Name, Is.EqualTo("Name 4"));
    }

    [Test]
    public async Task PackageWithInvisibleCharacters_IsSavedAndAutoSaved()
    {
        _document.Package.Rounds[0].Themes[0].Model.Name = "Те\u000Bма\u0001";

        Assert.That(async () => await _document.SaveToTempAsync(), Throws.Nothing);
        await _document.Save.ExecuteAsync(null);

        using var saved = SIDocument.Load(File.OpenRead(_path));
        Assert.That(saved.Package.Rounds[0].Themes[0].Name, Is.EqualTo("Те\nма"));
    }

    #endregion

    #region Other documents

    [Test]
    public async Task SeveralFilesOfOneItem_DoNotReplaceEachOther()
    {
        // "a.png" is occupied in the target by another picture, and the new name "a_0.png" is used by the item itself
        var target = CreateDocument();
        Body(0, target).TryImportMedia(CreateFile("a.png", 100));

        Body(0).TryImportMedia(CreateFile("a_0.png", 5));
        await _document.Save.ExecuteAsync(null);

        var question = (Question)target.ImportItem(new InfoOwnerData(_document, _document.Package.Rounds[0].Themes[0].Questions[0]));
        var images = question.GetContent().Where(item => item.IsRef).Select(item => Read(target.Images, item.Value)[0]);

        Assert.That(images, Is.EqualTo(new byte[] { 1, 2, 5 }));
        target.Dispose();
    }

    [Test]
    public async Task SelectedThemes_ContainUnsavedMedia()
    {
        Body(0).TryImportMedia(CreateFile("new.png", 3));

        var selection = new SelectThemesViewModel(_document, _factory);
        QDocument? result = null;
        selection.NewItem += item => result = (QDocument)item;
        selection.Themes.Single().IsSelected = true;
        selection.Select2.Execute(null);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(new[] { "a.png", "b.png", "new.png" }));
        Assert.That(Read(result.Images, "new.png"), Is.EqualTo(new byte[] { 3 }));

        var path = Path.Combine(_folder, "selected.siq");
        await result.SaveAsInternalAsync(path);
        using var saved = SIDocument.Load(File.OpenRead(path));
        Assert.That(saved.Images, Has.Count.EqualTo(3));
        result.Dispose();
    }

    #endregion
}
