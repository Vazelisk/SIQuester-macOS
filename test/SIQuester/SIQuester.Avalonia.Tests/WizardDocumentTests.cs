using Avalonia.Headless.NUnit;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SIPackages;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Contracts;
using SkiaSharp;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Creation of documents from package drafts.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class WizardDocumentTests
{
    private static IDocumentViewModelFactory Factory => App.Current!.Services.GetRequiredService<IDocumentViewModelFactory>();

    private static PackageInfo Info => new() { Name = "Угадай фильм", Authors = ["Автор"], Comment = "Комментарий", Tags = ["Кино"], Language = "ru-RU" };

    private static PackageDraft CreateDraft(string folder, string answers, int questionsPerTheme = 4, int rounds = 1, MediaPackageOptions? options = null)
    {
        var groups = new GroupCorrections().Group(MediaFolderScanner.Scan([folder]).Files).Groups;
        options ??= new MediaPackageOptions();
        return MediaPackagePlanner.Build(groups, AnswerList.Parse(answers), options with { Structure = new StructureOptions { QuestionsPerTheme = questionsPerTheme, RoundCount = rounds } });
    }

    private static async Task<QDocument> CreateDocumentAsync(AppHost host, PackageDraft draft, PackageInfo info, PictureReduction? reduction = null)
    {
        var files = await DraftPreparer.PrepareAsync(draft.Media.Files, reduction, info.HasQualityControl);
        var document = await Task.Run(() => DraftInstaller.CreateDocument(draft, info, files, Factory));
        host.Main.DocList.Add(document);
        await host.WaitAsync(() => host.Main.ActiveDocument == document);
        return document;
    }

    private static async Task<string> SaveAsync(QDocument document)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "result.siq");
        await document.SaveAsInternalAsync(path);
        return path;
    }

    private static string DescribeRounds(QDocument document) => PackageComparer.Describe(document.Package.Model);

    /// <summary>
    /// Every reference must lead to a file of the package.
    /// </summary>
    private static void AssertMedia(SIDocument document)
    {
        foreach (var item in document.Package.Rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions).SelectMany(question => question.GetContent()).Where(item => item.IsRef))
        {
            Assert.That(document.GetCollection(item.Type), Has.Some.EqualTo(item.Value));
        }
    }

    [AvaloniaTest]
    public async Task CreatedPackage_IsSaved_WithAllMedia()
    {
        using var host = await AppHost.StartAsync();
        var folder = TestPictures.CreateFolder(WizardActions.GetFilmNames(8, 6));
        var draft = CreateDraft(folder, string.Join('\n', Enumerable.Range(1, 8).Select(index => $"Фильм {index} / Movie {index}")), rounds: 2);

        var document = await CreateDocumentAsync(host, draft, Info);

        Assert.That(document.Path, Is.Empty);
        Assert.That(document.Changed, Is.True, "A new document must be auto-saved");
        Assert.That(document.Header, Is.EqualTo("Угадай фильм*"));
        Assert.That(document.OperationsManager.Undo.CanExecute(null), Is.False, "A new document has nothing to undo");
        Assert.That(document.Images.Files, Has.Count.EqualTo(48));
        Assert.That(document.QuestionCount, Is.EqualTo(8));
        Assert.That(document.FilledQuestionCount, Is.EqualTo(8));

        Directory.Delete(folder, true); // The user can remove source files at once
        var path = await SaveAsync(document);

        using var saved = SIDocument.Load(File.OpenRead(path));
        Assert.That(PackageComparer.Describe(saved.Package), Is.EqualTo(DescribeRounds(document)));
        Assert.That(saved.Images.Count(), Is.EqualTo(48));
        AssertMedia(saved);

        Assert.That(saved.Package.Name, Is.EqualTo("Угадай фильм"));
        Assert.That(saved.Package.Info.Authors, Is.EqualTo(new[] { "Автор" }));
        Assert.That(saved.Package.Info.Comments.Text, Is.EqualTo("Комментарий"));
        Assert.That(saved.Package.Tags, Is.EqualTo(new[] { "Кино" }));
        Assert.That(saved.Package.ID, Is.Not.Empty);
        Assert.That(saved.Package.Date, Is.EqualTo(DateTime.Now.ToString("dd.MM.yyyy")));
    }

    [AvaloniaTest]
    public async Task CreatedPackage_IsAutoSaved_AndCanBeEdited()
    {
        using var host = await AppHost.StartAsync();
        var document = await CreateDocumentAsync(host, CreateDraft(TestPictures.CreateFolder(WizardActions.GetFilmNames(2, 2)), "А\nБ"), Info);

        await document.SaveToTempAsync();
        var autoSaveFolder = Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.AutoSaveSimpleFolderName);
        var changes = Directory.GetFiles(autoSaveFolder, "changes.json", SearchOption.AllDirectories).Single();
        Assert.That(await File.ReadAllTextAsync(changes), Does.Contain("film01_1.jpg"));

        // Changes of the new document are tracked as usual
        var question = document.Package.Rounds[0].Themes[0].Questions[0];
        question.Right[0] = "Новый ответ";
        question.Model.Price = 700;
        document.OperationsManager.Undo.Execute(null);
        document.OperationsManager.Undo.Execute(null);
        Assert.That(question.Right[0], Is.EqualTo("А"));
        Assert.That(document.OperationsManager.Undo.CanExecute(null), Is.False);

        document.Images.DeleteItem.Execute(document.Images.Files[0]);
        Assert.That(document.OperationsManager.Undo.CanExecute(null), Is.True, "Media changes are recorded after creation");
    }

    [AvaloniaTest]
    public async Task Draft_IsAdded_AsOneUndoStep()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(rounds: 2, themes: 2, questions: 3));
        var document = host.Document;
        var before = DescribeRounds(document);

        var draft = CreateDraft(TestPictures.CreateFolder(WizardActions.GetFilmNames(4, 2)), "А\nБ\nВ\nГ", questionsPerTheme: 2);
        var files = await DraftPreparer.PrepareAsync(draft.Media.Files);

        var added = DraftInstaller.AddToDocument(document, draft, files, DraftPlacement.NewRounds);
        Assert.That(added, Is.SameAs(document.Package.Rounds[2]));
        Assert.That(document.QuestionCount, Is.EqualTo(16));
        Assert.That(document.Images.Files, Has.Count.EqualTo(8));
        Assert.That(document.Changed, Is.True);
        var after = DescribeRounds(document);

        document.OperationsManager.Undo.Execute(null);
        Assert.That(DescribeRounds(document), Is.EqualTo(before));
        Assert.That(document.Images.Files, Is.Empty);
        Assert.That(document.OperationsManager.Undo.CanExecute(null), Is.False, "There must be only one step");

        document.OperationsManager.Redo.Execute(null);
        Assert.That(DescribeRounds(document), Is.EqualTo(after));

        var path = await SaveAsync(document);
        using var saved = SIDocument.Load(File.OpenRead(path));
        Assert.That(PackageComparer.Describe(saved.Package), Is.EqualTo(after));
        AssertMedia(saved);
    }

    [AvaloniaTest]
    public async Task Themes_AreAdded_ToExistingRound()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(rounds: 2, themes: 1, questions: 1));
        var document = host.Document;
        var draft = CreateDraft(TestPictures.CreateFolder(WizardActions.GetFilmNames(4, 1).Append("x_1.jpg")), "А\nБ\nВ\nГ\nД", questionsPerTheme: 2, rounds: 2);

        var added = DraftInstaller.AddToDocument(document, draft, await DraftPreparer.PrepareAsync(draft.Media.Files), DraftPlacement.ExistingRound, document.Package.Rounds[0]);

        Assert.That(document.Package.Rounds, Has.Count.EqualTo(2));
        Assert.That(document.Package.Rounds[0].Themes.Select(theme => theme.Model.Name), Is.EqualTo(new[] { "R1T1", "Тема 1", "Тема 2", "Тема 3" }), "Themes of all new rounds go to the selected one");
        Assert.That(added, Is.SameAs(document.Package.Rounds[0].Themes[1]));
        Assert.That(document.Package.Rounds[0].Model.Themes, Has.Count.EqualTo(4));
    }

    [AvaloniaTest]
    public async Task FilesWithEqualNames_AreReused_OrRenamed()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var document = host.Document;
        var folder = TestPictures.CreateFolder(["film01_1.jpg", "film01_2.jpg", "film02_1.jpg", "film02_2.jpg"]);

        await AddAsync();
        Assert.That(document.Images.Files, Has.Count.EqualTo(4));

        // The same files are not added again; a changed file must not replace the existing one
        TestPictures.Create(Path.Combine(folder, "film01_1.jpg"), seed: 100);
        await AddAsync();

        Assert.That(document.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(new[] { "film01_1.jpg", "film01_2.jpg", "film02_1.jpg", "film02_2.jpg", "film01_1_0.jpg" }));

        var content = document.Package.Rounds[2].Themes[0].Questions[0].Parameters.First().Value.ContentValue!;
        Assert.That(content.Select(item => item.Model.Value), Is.EqualTo(new[] { "film01_1_0.jpg", "film01_2.jpg" }));
        Assert.That(document.Package.Rounds[1].Themes[0].Questions[0].Parameters.First().Value.ContentValue![0].Model.Value, Is.EqualTo("film01_1.jpg"));

        async Task AddAsync()
        {
            var draft = CreateDraft(folder, "А\nБ");
            var files = await DraftPreparer.PrepareAsync(draft.Media.Files, existingFiles: DraftPreparer.FindExistingFiles(document, draft.Media.Files));
            DraftInstaller.AddToDocument(document, draft, files, DraftPlacement.NewRounds);
        }
    }

    [AvaloniaTest]
    public async Task EditedTable_ReplacesQuestions_AndKeepsMedia()
    {
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var document = host.Document;
        document.Package.HasQualityControl = false;
        var before = DescribeRounds(document);
        var images = document.Images.Files.Select(file => file.Model.Name).ToArray();

        // The user changes one answer in a spreadsheet
        var rows = TableWriter.Write(document.Document).Select(row => row.ToArray()).ToList();
        var answerColumn = Array.IndexOf(rows[0], "Ответ");
        var row = rows.First(cells => cells[answerColumn].Length > 5);
        var oldAnswer = row[answerColumn];
        row[answerColumn] = "Исправленный ответ";

        var storages = new[] { document.Images, document.Audio, document.Video, document.Html };
        var items = storages.SelectMany(storage => storage.Files.Select(item => (storage, item))).ToArray();
        var library = await Task.Run(() => MediaLibrary.Create(items));
        var draft = TableImporter.Import(rows, ColumnRecognizer.RecognizeHeader(rows[0]), new TableImportOptions(), library);
        var files = await DraftPreparer.PrepareAsync(draft.Media.Files, existingFiles: DraftPreparer.FindExistingFiles(document, draft.Media.Files));

        Assert.That(files.All(file => file.Path == null), Is.True, "Files of the same document are not copied");
        DraftInstaller.AddToDocument(document, draft, files, DraftPlacement.Replace);

        var after = DescribeRounds(document);
        Assert.That(after, Is.Not.EqualTo(before));
        Assert.That(after, Does.Contain("Исправленный ответ"));
        Assert.That(after.Replace("right = Исправленный ответ", $"right = {string.Join(" | ", CellFormats.ParseList(oldAnswer))}"), Is.EqualTo(before));
        Assert.That(document.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(images));

        document.OperationsManager.Undo.Execute(null);
        Assert.That(DescribeRounds(document), Is.EqualTo(before));
        Assert.That(document.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(images));
    }

    [AvaloniaTest]
    public async Task Pictures_AreReduced_AndConverted()
    {
        using var host = await AppHost.StartAsync();
        var folder = TestPictures.CreateFolder(["film01_1.jpg", "film01_2.png"], 1600, 900);
        TestPictures.CreateBmp(Path.Combine(folder, "film02_1.bmp"));
        TestPictures.Create(Path.Combine(folder, "film02_2.jpg"), 200, 100);

        var progress = new List<WizardProgress>();
        var draft = CreateDraft(folder, "А\nБ");
        Assert.That(draft.Problems.Select(problem => problem.Message), Is.EqualTo(new[] { "Будет преобразовано в JPEG: 1 файл" }));

        var files = await DraftPreparer.PrepareAsync(draft.Media.Files, new PictureReduction(800, 80), progress: new SyncProgress(progress));
        var sizes = files.ToDictionary(file => file.File.Name, file => GetSize(file.Path!));

        Assert.That(sizes, Is.EquivalentTo(new Dictionary<string, (int, int)>
        {
            ["film01_1.jpg"] = (800, 450),
            ["film01_2.png"] = (800, 450),
            ["film02_1.jpg"] = (40, 20),
            ["film02_2.jpg"] = (200, 100),
        }));

        Assert.That(progress.Max(item => item.Done), Is.EqualTo(4));

        var document = await CreateDocumentAsync(host, draft, Info with { HasQualityControl = true }, new PictureReduction(800, 80));
        Assert.That(document.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(sizes.Keys));
        Assert.That(document.Document.Package.HasQualityControl, Is.True);

        static (int, int) GetSize(string path)
        {
            using var codec = SKCodec.Create(path);
            return (codec.Info.Width, codec.Info.Height);
        }
    }

    [AvaloniaTest]
    public async Task UnusableFiles_AreReported_BeforeDocumentIsCreated()
    {
        using var host = await AppHost.StartAsync();
        var folder = TestPictures.CreateFolder(["film01_1.jpg", "film02_1.jpg", "film03_1.jpg"]);
        File.WriteAllText(Path.Combine(folder, "film01_1.jfif"), "not a picture");
        var draft = CreateDraft(folder, "А\nБ\nВ");
        File.Delete(Path.Combine(folder, "film02_1.jpg"));

        var error = await CatchAsync<InvalidDataException>(() => DraftPreparer.PrepareAsync(draft.Media.Files));
        Assert.That(error!.Message, Does.Contain("film01_1.jfif: не удалось прочитать картинку"));
        Assert.That(error.Message, Does.Contain("film02_1.jpg: файл не найден"));

        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        Assert.That(await CatchAsync<OperationCanceledException>(() => DraftPreparer.PrepareAsync(draft.Media.Files, cancellationToken: cancellation.Token)), Is.Not.Null);
    }

    /// <summary>
    /// Assert.ThrowsAsync cannot be used here: it blocks the UI thread.
    /// </summary>
    private static async Task<T?> CatchAsync<T>(Func<Task> action) where T : Exception
    {
        try
        {
            await action();
            return null;
        }
        catch (T exc)
        {
            return exc;
        }
    }

    [AvaloniaTest]
    public async Task QualityControl_ForbidsBigFiles()
    {
        using var host = await AppHost.StartAsync();
        var folder = TestEnvironment.CreateFolder();
        await File.WriteAllBytesAsync(Path.Combine(folder, "a.mp3"), new byte[6 * 1024 * 1024]);
        await File.WriteAllBytesAsync(Path.Combine(folder, "b.wav"), new byte[1024]);
        var draft = CreateDraft(folder, "А\nБ");

        var error = await CatchAsync<InvalidDataException>(() => DraftPreparer.PrepareAsync(draft.Media.Files, hasQualityControl: true));
        Assert.That(error!.Message, Does.Contain("a.mp3: 6 МБ, допустимо не больше 5 МБ"));
        Assert.That(error.Message, Does.Contain("b.wav: формат запрещён контролем качества"));

        var document = await CreateDocumentAsync(host, draft, Info);
        Assert.That(document.Audio.Files, Has.Count.EqualTo(2), "Without quality control limits are only recommendations");
    }

    private sealed class SyncProgress(List<WizardProgress> items) : IProgress<WizardProgress>
    {
        public void Report(WizardProgress value)
        {
            lock (items)
            {
                items.Add(value);
            }
        }
    }
}
