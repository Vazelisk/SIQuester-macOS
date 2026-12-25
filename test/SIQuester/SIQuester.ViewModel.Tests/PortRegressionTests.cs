using Microsoft.Extensions.DependencyInjection;
using SIPackages;
using SIPackages.Core;
using SIQuester.Model;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Tests.Helpers;
using System.Text;

namespace SIQuester.ViewModel.Tests;

/// <summary>
/// Defects of the original editor found while porting it to macOS. Most of them silently lost user data.
/// </summary>
[TestFixture]
internal sealed class PortRegressionTests
{
    private static readonly byte[] Picture = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private IServiceProvider _serviceProvider = null!;
    private IDocumentViewModelFactory _factory = null!;
    private string _folder = null!;

    [SetUp]
    public void Setup()
    {
        IsolatedTempFolder.EnsureIsolated();

        _serviceProvider = TestHelper.CreateServiceProvider();
        _factory = _serviceProvider.GetRequiredService<IDocumentViewModelFactory>();
        _folder = Path.Combine(Path.GetTempPath(), "SIQuester.Tests", Guid.NewGuid().ToString());
        Directory.CreateDirectory(_folder);

        AppSettings.Default.AskToSetTagsOnSave = false;
        AppSettings.Default.SetRightAnswerFromFileName = false;
        AppSettings.Default.RemoveLinks = true;
    }

    [TearDown]
    public void TearDown()
    {
        AppSettings.Default.SetRightAnswerFromFileName = false;
        (_serviceProvider as IDisposable)?.Dispose();
    }

    private QDocument CreateDocument(string? path = null)
    {
        var document = SIDocument.Create("Package", "Author");
        var round = new Round { Name = "Round" };
        var theme = new Theme { Name = "Theme" };

        for (var i = 0; i < 3; i++)
        {
            theme.Questions.Add(CreateQuestion(100 * (i + 1), $"Question {i + 1}"));
        }

        round.Themes.Add(theme);
        document.Package.Rounds.Add(round);

        var viewModel = _factory.CreateViewModelFor(document, "Package");
        viewModel.Path = path ?? "";
        return viewModel;
    }

    private static Question CreateQuestion(int price, string text)
    {
        var question = new Question { Price = price };

        question.Parameters[QuestionParameterNames.Question] = new StepParameter
        {
            Type = StepParameterTypes.Content,
            ContentValue = [new ContentItem { Type = ContentTypes.Text, Value = text }]
        };

        question.Right.Add("Answer");
        return question;
    }

    private static QuestionViewModel FirstQuestion(QDocument document) => document.Package.Rounds[0].Themes[0].Questions[0];

    private static ContentItemsViewModel Body(QuestionViewModel question) =>
        question.Parameters.First(p => p.Key == QuestionParameterNames.Question).Value.ContentValue!;

    private string CreateFile(string name)
    {
        var path = Path.Combine(_folder, Guid.NewGuid().ToString("N"), name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Picture);
        return path;
    }

    private QDocument Open(string path)
    {
        var viewModel = _factory.CreateViewModelFor(SIDocument.Load(File.OpenRead(path)), "Package");
        viewModel.Path = path;
        return viewModel;
    }

    /// <summary>
    /// Simulates a crash: the document disappears, its auto-save stays.
    /// </summary>
    private async Task<DirectoryInfo> CrashAsync(QDocument document)
    {
        await document.SaveToTempAsync();

        document.Document.Dispose(); // Only the file is closed: a crashed application does not clean its temporary files
        return AutoSaveStorage.Find(document.Path)!;
    }

    private static string GetXml(QDocument document)
    {
        using var stream = new MemoryStream();
        document.Document.SaveXml(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    #region Change tracking and undo

    [Test]
    public async Task EditingOfAddedContent_IsTracked()
    {
        var document = CreateDocument(Path.Combine(_folder, "a.siq"));
        var body = Body(FirstQuestion(document));
        body.AddText.Execute(null);
        await document.Save.ExecuteAsync(null);
        Assert.That(document.Changed, Is.False);

        body[^1].Model.Value = "New text";

        Assert.That(document.Changed, Is.True);
        document.OperationsManager.Undo.Execute(null);
        Assert.That(body[^1].Model.Value, Is.Empty);
        document.Dispose();
    }

    /// <summary>
    /// A new item takes the focus as soon as its editor is shown. If the package is closed before that, editors of other packages must not wait for it.
    /// </summary>
    [Test]
    public void AddedItem_IsForgotten_WhenPackageIsClosed()
    {
        var document = CreateDocument();
        document.Package.AddRound.Execute(null);
        Assert.That(QDocument.ActivatedObject, Is.Not.Null);
        document.Dispose();
        Assert.That(QDocument.ActivatedObject, Is.Null);
    }

    [Test]
    public void SwappedContentItems_AreTrackedOnce()
    {
        var document = CreateDocument();
        var body = Body(FirstQuestion(document));
        body.AddText.Execute(null);
        body.CurrentItem = body[1];
        body.MoveLeft.Execute(null);

        body[0].Model.Value = "First";
        document.OperationsManager.Undo.Execute(null);

        Assert.That(body[0].Model.Value, Is.Empty, "One undo must revert exactly one change");
        Assert.That(body[1].Model.Value, Is.EqualTo("Question 1"));
    }

    [Test]
    public void ItemsInsideClonedTheme_AreTracked()
    {
        var document = CreateDocument();
        var theme = document.Package.Rounds[0].Themes[0];
        theme.Clone.Execute(null);
        var clone = document.Package.Rounds[0].Themes[1];
        Assert.That(document.QuestionCount, Is.EqualTo(6));

        clone.Questions[0].TypeName = QuestionTypes.Secret;
        Assert.That(clone.Questions[0].Parameters.Any(p => p.Key == QuestionParameterNames.Theme), Is.True);

        document.OperationsManager.Undo.Execute(null);
        Assert.That(clone.Questions[0].TypeName, Is.EqualTo(QuestionTypes.Default));
        Assert.That(clone.Questions[0].Parameters.Any(p => p.Key == QuestionParameterNames.Theme), Is.False);
    }

    [Test]
    public void NestedChanges_AreRevertedTogether()
    {
        var document = CreateDocument();
        var before = GetXml(document);

        using (var outer = document.OperationsManager.BeginComplexChange())
        {
            FirstQuestion(document).Model.Price = 777;

            using (var inner = document.OperationsManager.BeginComplexChange())
            {
                FirstQuestion(document).Right.Add("Second");
                inner.Commit();
            }

            using (document.OperationsManager.BeginComplexChange())
            {
                FirstQuestion(document).Right.Add("Cancelled");
            }

            outer.Commit();
        }

        Assert.That(FirstQuestion(document).Right, Is.EqualTo(new[] { "Answer", "Second" }));
        document.OperationsManager.Undo.Execute(null);
        Assert.That(GetXml(document), Is.EqualTo(before));
    }

    #endregion

    #region Auto-save

    [Test]
    public async Task ClosingOfNewDocument_KeepsAutoSavesOfOthers()
    {
        var path = Path.Combine(_folder, "kept.siq");
        var document = CreateDocument(path);
        FirstQuestion(document).Model.Price = 500;
        await document.SaveToTempAsync();
        Assert.That(AutoSaveStorage.Find(path), Is.Not.Null);

        CreateDocument().Dispose();

        Assert.That(AutoSaveStorage.Find(path), Is.Not.Null);
        document.Dispose();
        Assert.That(AutoSaveStorage.Find(path), Is.Null);
    }

    [Test]
    public async Task NewDocument_IsAutoSaved()
    {
        var before = AutoSaveStorage.GetFolders().Select(folder => folder.Name).ToArray();
        var document = CreateDocument();
        FirstQuestion(document).Model.Price = 500;

        await document.SaveToTempAsync();

        var created = AutoSaveStorage.GetFolders().Single(folder => !before.Contains(folder.Name));
        Assert.That(AutoSaveStorage.GetOriginalPath(created), Is.Empty);

        var restored = _factory.CreateViewModelFor(SIDocument.Create("", ""), "");
        await restored.RestoreFromFolderAsync(created);

        Assert.That(FirstQuestion(restored).Model.Price, Is.EqualTo(500));
        Assert.That(restored.FileName, Is.EqualTo("Package"));
        Assert.That(GetXml(restored), Is.EqualTo(GetXml(document)));
        document.Dispose();
    }

    [Test]
    public async Task LongCyrillicPath_IsAutoSaved()
    {
        var path = "/Users/пользователь/" + string.Join('/', Enumerable.Repeat("Очень длинное имя папки с вопросами", 6)) + "/Пакет.siq";
        var document = CreateDocument(path);
        FirstQuestion(document).Model.Price = 500;

        await document.SaveToTempAsync();

        Assert.That(AutoSaveStorage.Find(path), Is.Not.Null);
        document.Dispose();
    }

    [Test]
    public async Task Restore_ReturnsEverything()
    {
        var path = Path.Combine(_folder, "restore.siq");
        var source = CreateDocument(path);
        await source.Save.ExecuteAsync(null);

        var package = source.Package;
        package.Model.ContactUri = "https://example.org";
        package.Model.Restriction = "18+";
        package.HasQualityControl = true;
        package.Info.ShowmanComments.Text = "Package showman comment";
        package.Rounds[0].Info.ShowmanComments.Text = "Round showman comment";
        FirstQuestion(source).Info.ShowmanComments.Text = "Question showman comment";
        FirstQuestion(source).SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        source.Authors.Collection.Add(new AuthorInfo { Id = "a1", Name = "Global author" });

        // The added file is renamed: the reference must point to an existing file after restoring
        var image = source.Images.AddFile(CreateFile("source.png"));
        image.Model.Name = "renamed.png";
        Body(FirstQuestion(source)).Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "renamed.png" }));
        package.Model.Logo = "@renamed.png";
        var expected = GetXml(source);

        var folder = await CrashAsync(source);
        var restored = Open(path);
        await restored.RestoreFromFolderAsync(folder);
        Assert.That(Directory.Exists(folder.FullName), Is.False, "Restored content must not be offered again");

        Assert.Multiple(() =>
        {
            Assert.That(GetXml(restored), Is.EqualTo(expected));
            Assert.That(restored.Package.HasQualityControl, Is.True);
            Assert.That(restored.Images.Files.Select(file => file.Model.Name), Is.EqualTo(new[] { "renamed.png" }));
        });

        await restored.Save.ExecuteAsync(null);
        using var saved = SIDocument.Load(File.OpenRead(path));
        Assert.That(saved.Images.ToArray(), Is.EqualTo(new[] { "renamed.png" }));
        Assert.That(saved.Package.HasQualityControl, Is.True);
        Assert.That(saved.Package.Info.Authors, Is.EqualTo(new[] { "Author" }));
        restored.Dispose();
    }

    [Test]
    public async Task Restore_RepeatsMediaChangesInRightOrder()
    {
        var path = Path.Combine(_folder, "media.siq");
        var source = CreateDocument(path);
        source.Images.AddFile(CreateFile("a.png"));
        source.Images.AddFile(CreateFile("b.png"));
        await source.Save.ExecuteAsync(null);

        // "a" is replaced with a new file of the same name, "b" is renamed twice
        source.Images.DeleteItem.Execute(source.Images.Files.First(f => f.Model.Name == "a.png"));
        source.Images.AddFile(CreateFile("a.png"));
        var second = source.Images.Files.First(f => f.Model.Name == "b.png");
        second.Model.Name = "c.png";
        second.Model.Name = "d.png";
        FirstQuestion(source).Model.Price = 1;

        var folder = await CrashAsync(source);
        var restored = Open(path);
        await restored.RestoreFromFolderAsync(folder);
        Assert.That(restored.Images.Files.Select(f => f.Model.Name), Is.EquivalentTo(new[] { "a.png", "d.png" }));

        await restored.Save.ExecuteAsync(null);
        using var saved = SIDocument.Load(File.OpenRead(path));
        Assert.That(saved.Images.ToArray(), Is.EquivalentTo(new[] { "a.png", "d.png" }));
        restored.Dispose();
    }

    #endregion

    #region Saving

    [Test]
    public async Task SaveAs_ToTheSameFile_KeepsData()
    {
        var path = Path.Combine(_folder, "same.siq");
        var document = CreateDocument(path);
        Body(FirstQuestion(document)).TryImportMedia(CreateFile("picture.png"));
        await document.Save.ExecuteAsync(null);
        FirstQuestion(document).Model.Price = 700;

        await document.SaveAsInternalAsync(path);

        using var saved = SIDocument.Load(File.OpenRead(path));
        Assert.That(saved.Package.Rounds[0].Themes[0].Questions[0].Price, Is.EqualTo(700));
        Assert.That(saved.Images.ToArray(), Is.EqualTo(new[] { "picture.png" }));
        document.Dispose();
    }

    [Test]
    public async Task Save_LeavesNoTemporaryFiles_AndKeepsFileVisible()
    {
        var folder = Path.Combine(_folder, "clean");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "Пакет.siq");
        var document = CreateDocument(path);
        await document.Save.ExecuteAsync(null);
        FirstQuestion(document).Model.Price = 700;
        await document.Save.ExecuteAsync(null);

        Assert.That(Directory.GetFiles(folder), Is.EqualTo(new[] { path }));
        Assert.That(File.GetAttributes(path) & FileAttributes.Hidden, Is.EqualTo((FileAttributes)0), "Hidden files are not shown in Finder");
        document.Dispose();
    }

    [Test]
    public async Task FailedSave_KeepsPendingMedia()
    {
        var path = Path.Combine(_folder, "failed.siq");
        var document = CreateDocument(path);
        await document.Save.ExecuteAsync(null);
        Body(FirstQuestion(document)).TryImportMedia(CreateFile("picture.png"));

        // Folder with the same name makes the target unavailable
        var badPath = Path.Combine(_folder, "folder.siq");
        Directory.CreateDirectory(badPath);
        Assert.That(async () => await document.SaveAsInternalAsync(badPath), Throws.InstanceOf<Exception>());

        Assert.That(document.Images.HasPendingChanges, Is.True);
        Assert.That(document.Path, Is.EqualTo(path));

        await document.Save.ExecuteAsync(null);
        using var saved = SIDocument.Load(File.OpenRead(path));
        Assert.That(saved.Images.ToArray(), Is.EqualTo(new[] { "picture.png" }));
        document.Dispose();
    }

    [Test]
    public async Task RenamedImage_IsLoaded_BeforeAndAfterSave()
    {
        var path = Path.Combine(_folder, "rename.siq");
        var document = CreateDocument(path);
        document.Images.AddFile(CreateFile("a.png"));
        await document.Save.ExecuteAsync(null);

        var item = document.Images.Files[0];
        item.Model.Name = "b.png";
        item.Model.Name = "c.png";
        Assert.That(document.Images.Wrap("c.png").StreamLength, Is.EqualTo(Picture.Length));

        await document.Save.ExecuteAsync(null);
        Assert.That(document.Images.Wrap("c.png").StreamLength, Is.EqualTo(Picture.Length));
        document.Dispose();
    }

    [Test]
    public async Task LogoImage_IsKept_WhenQuestionWithTheSameImageIsRemoved()
    {
        var path = Path.Combine(_folder, "logo.siq");
        var document = CreateDocument(path);
        Body(FirstQuestion(document)).TryImportMedia(CreateFile("logo.png"));
        document.Package.Model.Logo = "@logo.png";

        FirstQuestion(document).Remove!.Execute(null);
        await document.Save.ExecuteAsync(null);

        using var saved = SIDocument.Load(File.OpenRead(path));
        Assert.That(saved.Images.ToArray(), Is.EqualTo(new[] { "logo.png" }));
        document.Dispose();
    }

    #endregion

    #region Copying between documents

    [Test]
    public void ImportedItem_KeepsItsOwnMedia_WhenNamesAreTheSame()
    {
        var source = CreateDocument();
        Body(FirstQuestion(source)).TryImportMedia(CreateFile("1.png"));

        var target = CreateDocument();
        var otherFile = CreateFile("1.png");
        File.WriteAllBytes(otherFile, [1, 2, 3]);
        Body(FirstQuestion(target)).TryImportMedia(otherFile);

        var question = (Question)target.ImportItem(new InfoOwnerData(source, FirstQuestion(source)));

        var newName = question.GetContent().Last().Value;
        Assert.That(newName, Is.Not.EqualTo("1.png"));
        Assert.That(target.Images.Files.Select(file => file.Model.Name), Is.EqualTo(new[] { "1.png", newName }));
        Assert.That(target.Images.Wrap(newName).StreamLength, Is.EqualTo(Picture.Length));

        // The same file must not be duplicated
        target.ImportItem(new InfoOwnerData(source, FirstQuestion(source)));
        var again = (Question)target.ImportItem(new InfoOwnerData(target, target.Package.Rounds[0].Themes[0].Questions[0]));
        Assert.That(again.GetContent().Last().Value, Is.EqualTo("1.png"));
    }

    [Test]
    public void ItemWithBrokenReference_CanBeCopied()
    {
        var document = CreateDocument();
        Body(FirstQuestion(document)).Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "missing.png" }));

        var target = CreateDocument();
        var question = (Question)target.ImportItem(new InfoOwnerData(document, FirstQuestion(document)));

        Assert.That(question.GetContent().Last().Value, Is.EqualTo("missing.png"));
        Assert.That(target.Images.Files, Is.Empty);
    }

    [Test]
    public void AuthorLinks_AreCopiedForNestedItems()
    {
        var source = CreateDocument();
        source.Authors.Collection.Add(new AuthorInfo { Id = "a1", Name = "Linked author" });
        FirstQuestion(source).Info.Authors.Add("@a1");

        var target = CreateDocument();
        target.ImportItem(new InfoOwnerData(source, source.Package.Rounds[0]));

        Assert.That(target.Document.Authors.Select(author => author.Id), Is.EqualTo(new[] { "a1" }));
    }

    #endregion

    #region Questions and answers

    [Test]
    public void AnswerDuration_IsKept_WhenQuestionTypeIsChanged()
    {
        var question = FirstQuestion(CreateDocument());
        question.AnswerDuration = 15;

        question.TypeName = QuestionTypes.Stake;

        Assert.That(question.AnswerDuration, Is.EqualTo(15));
    }

    [Test]
    public void AnswerDuration_CanBeSetAgain_AfterUndo()
    {
        var document = CreateDocument();
        var question = FirstQuestion(document);
        question.SetAnswerTime.Execute(null);
        Assert.That(question.SetAnswerTime.CanBeExecuted, Is.False);

        document.OperationsManager.Undo.Execute(null);

        Assert.That(question.AnswerDuration, Is.Null);
        Assert.That(question.SetAnswerTime.CanBeExecuted, Is.True);
    }

    [Test]
    public void AnswerTypeProperties_AreRaised_OnUndo()
    {
        var document = CreateDocument();
        var question = FirstQuestion(document);
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);

        var raised = new HashSet<string?>();
        question.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        document.OperationsManager.Undo.Execute(null);

        Assert.That(raised, Is.SupersetOf(new[]
        {
            nameof(QuestionViewModel.AnswerOptions),
            nameof(QuestionViewModel.IsNumericAnswer),
            nameof(QuestionViewModel.IsPointAnswer)
        }));

        Assert.That(question.Right, Is.EqualTo(new[] { "Answer" }));
    }

    [Test]
    public void AnswerType_IsRaised_WhenNumberIsChangedToPoint()
    {
        var question = FirstQuestion(CreateDocument());
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Number);

        var raised = new List<string?>();
        ((System.ComponentModel.INotifyPropertyChanged)question.Parameters).PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Point);

        Assert.That(raised, Does.Contain(nameof(StepParametersViewModel.AnswerType)));
        Assert.That(question.Right, Is.EqualTo(new[] { "" }), "A number is not a point");
    }

    [Test]
    public void NumericAnswer_ReplacesTextAnswer()
    {
        var document = CreateDocument();
        var question = FirstQuestion(document);

        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Number);
        Assert.That(question.Right, Is.EqualTo(new[] { "0" }));

        question.NumericAnswer!.Answer = -5;
        Assert.That(question.Right, Is.EqualTo(new[] { "-5" }));

        document.OperationsManager.Undo.Execute(null);
        Assert.That(question.NumericAnswer!.Answer, Is.Zero);

        document.OperationsManager.Undo.Execute(null);
        Assert.That(question.Right, Is.EqualTo(new[] { "Answer" }));
        Assert.That(question.NumericAnswer, Is.Null);
    }

    [Test]
    public void NumericAnswer_KeepsNumber()
    {
        var question = FirstQuestion(CreateDocument());
        question.Right[0] = "1961";

        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Number);

        Assert.That(question.Right, Is.EqualTo(new[] { "1961" }));
    }

    [Test]
    public void RemovedOption_DoesNotChangeRightAnswer()
    {
        var document = CreateDocument();
        var question = FirstQuestion(document);
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        var options = question.AnswerOptions!.GroupValue!;

        for (var i = 0; i < options.Count; i++)
        {
            options[i].Value.ContentValue![0].Model.Value = $"Option {i + 1}";
        }

        options.MakeRight.Execute(options[1]);
        Assert.That(question.Right, Is.EqualTo(new[] { "B" }));
        var before = GetXml(document);

        options.DeleteItem.Execute(options[0]);

        Assert.That(options.Select(option => option.Key), Is.EqualTo(new[] { "A", "B", "C" }));
        Assert.That(options.First(option => option.Key == question.Right[0]).Value.ContentValue![0].Model.Value, Is.EqualTo("Option 2"));

        document.OperationsManager.Undo.Execute(null);
        Assert.That(GetXml(document), Is.EqualTo(before));
    }

    [TestCase(StepParameterValues.SetAnswerTypeType_Number)]
    [TestCase(StepParameterValues.SetAnswerTypeType_Point)]
    [TestCase(StepParameterValues.SetAnswerTypeType_ManagedByClient)]
    [TestCase(StepParameterValues.SetAnswerTypeType_Select)]
    public void FileName_IsNotUsedAsAnswer_ForNonTextAnswers(string answerType)
    {
        AppSettings.Default.SetRightAnswerFromFileName = true;
        var question = FirstQuestion(CreateDocument());
        question.SetAnswerType.Execute(answerType);
        var expected = question.Right.ToArray();

        Body(question).TryImportMedia(CreateFile("Film.png"));

        Assert.That(question.Right, Is.EqualTo(expected));
        Assert.That(Body(question)[^1].Model.Value, Is.EqualTo("Film.png"));
    }

    [TestCase(StepParameterValues.SetAnswerTypeType_Number)]
    [TestCase(StepParameterValues.SetAnswerTypeType_Point)]
    [TestCase(StepParameterValues.SetAnswerTypeType_ManagedByClient)]
    [TestCase(StepParameterValues.SetAnswerTypeType_Select)]
    [TestCase(StepParameterValues.SetAnswerTypeType_Number, StepParameterValues.SetAnswerTypeType_Select)]
    public void TextAnswers_AreReturned_AfterWrongChoiceOfType(params string[] answerTypes)
    {
        var document = CreateDocument();
        var question = FirstQuestion(document);
        question.Right[0] = "Рио";
        question.Right.Add("RIO");
        question.Wrong.Add("Блю");
        var before = GetXml(document);

        foreach (var answerType in answerTypes)
        {
            question.SetAnswerType.Execute(answerType);
        }

        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Text);

        Assert.That(question.Right, Is.EqualTo(new[] { "Рио", "RIO" }));
        Assert.That(question.Wrong, Is.EqualTo(new[] { "Блю" }));
        Assert.That(GetXml(document), Is.EqualTo(before));
    }

    [Test]
    public void EditedAnswer_IsKept_WhenTypeIsChangedToText()
    {
        var question = FirstQuestion(CreateDocument());
        question.Right[0] = "Рио";
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Number);
        question.Right[0] = "1969";
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Text);
        Assert.That(question.Right, Is.EqualTo(new[] { "1969" }));

        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        question.AnswerOptions!.GroupValue![0].Value.ContentValue![0].Model.Value = "1970";
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Text);
        Assert.That(question.Right, Is.EqualTo(new[] { "1970" }));
    }

    [Test]
    public void ImportedFileName_IsPortable()
    {
        AppSettings.Default.SetRightAnswerFromFileName = true;
        var document = CreateDocument();
        var question = FirstQuestion(document);
        question.Right[0] = "";

        // macOS returns names in the decomposed form: such an answer would never match the text typed by a player
        Body(question).TryImportMedia(CreateFile("Чужой.png".Normalize(NormalizationForm.FormD)));

        Assert.That(document.Images.Files[0].Model.Name, Is.EqualTo("Чужой.png".Normalize(NormalizationForm.FormC)));
        Assert.That(question.Right, Is.EqualTo(new[] { "Чужой".Normalize(NormalizationForm.FormC) }));
        Assert.That(MediaStorageViewModel.GetPortableName("Кто это? 1:2 100%.png"), Is.EqualTo("Кто это_ 1_2 100.png"));
    }

    [Test]
    public void CancelledFileDialog_DoesNotCreateEmptyAnswer()
    {
        var question = FirstQuestion(CreateDocument());

        question.Right.AddFile.Execute(ContentTypes.Image);

        Assert.That(question.Parameters.HasComplexAnswer, Is.False);
    }

    [Test]
    public void OptionAddedAfterRemoval_IsWrittenLast()
    {
        var document = CreateDocument();
        var question = FirstQuestion(document);
        question.SetAnswerType.Execute(StepParameterValues.SetAnswerTypeType_Select);
        var options = question.AnswerOptions!.GroupValue!;

        options.DeleteItem.Execute(options[1]);
        options.AddItem.Execute(question);

        Assert.That(options.Select(option => option.Key), Is.EqualTo(new[] { "A", "B", "C", "D" }));
        Assert.That(options.Model.Keys, Is.EqualTo(new[] { "A", "B", "C", "D" }));
    }

    [Test]
    public void Search_IgnoresCase()
    {
        var document = CreateDocument();
        Body(FirstQuestion(document))[0].Model.Value = "Столица Франции";

        document.Search("франции", CancellationToken.None);

        Assert.That(document.SearchResults!.Results, Is.EqualTo(new object[] { FirstQuestion(document) }));
    }

    [Test]
    public void EmptyQuestion_StaysEmpty_WhenPricesAreSet()
    {
        var theme = CreateDocument().Package.Rounds[0].Themes[0];
        theme.Questions[1].SwitchEmpty.Execute(null);

        theme.SetCosts.Execute(new CostSetter(10));

        Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 10, Question.InvalidPrice, 30 }));
    }

    #endregion
}
