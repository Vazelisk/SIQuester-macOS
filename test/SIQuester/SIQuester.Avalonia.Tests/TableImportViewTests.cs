using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.Mac.Tools.Wizards.Views;
using SIQuester.Mac.Views.Dialogs;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Page which creates packages from tables, export to a table.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TableImportViewTests
{
    /// <summary>
    /// Cells as they are copied from a spreadsheet: separated by tabs, texts with line breaks are in quotes.
    /// </summary>
    private const string CopiedCells =
        "Раунд\tТема\tЦена\tТип\tВопрос\tВариант A\tВариант B\tВариант C\tОтвет\tКартинка\tДлительность\tКомментарий\n" +
        "1-й раунд\tСтолицы\t100\t\tСтолица Франции\tЛондон\tПариж\tРим\tПариж\t\t\t\n" +
        "\t\t200\tСо ставкой\t\"Столица\nАвстралии\"\t\t\t\tКанберра; Canberra\t\t\tНе Сидней\n" +
        "\tКино\t100\t\tНазовите фильм\t\t\t\tТитаник\tfilm01\t5\t\n" +
        "\t\tсто\t\tНазовите фильм\t\t\t\t\tfilm99.jpg\t\t\n" +
        "Финал\tЛитература\t\t\tАвтор «Войны и мира»\t\t\t\tЛев Толстой\t\t\t\n";

    private static string DescribeRounds(QDocument document) => PackageComparer.Describe(document.Package.Model);

    private static int GetFileCount(QDocument document) => document.Images.Files.Count + document.Audio.Files.Count + document.Video.Files.Count + document.Html.Files.Count;

    private static string[] GetMessages(TableImportViewModel viewModel) => [.. viewModel.Preview.Problems.Select(problem => problem.Message)];

    [AvaloniaTest]
    public async Task PastedTable_IsNotLost_WhenTabIsClosedByMistake()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var user = new TestUser(host);
        await user.ClickAsync("Из таблицы");
        var view = await host.GetPageAsync<TableImportView>();
        var viewModel = (TableImportViewModel)view.DataContext!;
        viewModel.LoadText("Вопрос\tОтвет\nКто это?\tРио");
        await host.LayoutAsync();

        host.Answer = (_, buttons) => buttons.First(button => button.IsCancel).Result;
        host.Window.CloseActive();
        await host.LayoutAsync();
        Assert.That(host.Main.DocList, Does.Contain(viewModel));
        Assert.That(viewModel.HasTable);

        host.Answer = (_, buttons) => buttons.First(button => button.IsDefault).Result;
        host.Window.CloseActive();
        await host.LayoutAsync();
        Assert.That(host.Main.DocList, Is.Empty);
        Assert.That(host.Messages, Has.Count.EqualTo(2));
    }

    [AvaloniaTest]
    public async Task EmptyPage_ExplainsWhatToDo()
    {
        using var dialogs = new FakeWizardDialogs { SavePath = Path.Combine(TestEnvironment.CreateFolder(), "пример.csv") };
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await host.OpenTableWizardAsync();
        await host.ScreenshotAsync("table-empty");

        // The example must be readable by the page itself and by spreadsheets
        viewModel.SaveTemplate.Execute(null);
        var data = await File.ReadAllBytesAsync(dialogs.SavePath);
        Assert.That(data.AsSpan(0, 3).ToArray(), Is.EqualTo(Encoding.UTF8.GetPreamble()));

        await viewModel.LoadFileAsync(dialogs.SavePath);
        await host.WaitAsync(() => !viewModel.IsBusy);
        Assert.That(viewModel.Draft.Rounds.Select(round => round.Model.Type), Is.EqualTo(new[] { RoundTypes.Standart, RoundTypes.Final }));
        Assert.That(viewModel.Draft.Questions.Count(), Is.EqualTo(7));
        Assert.That(viewModel.Columns.Select(column => column.KindValue), Has.None.EqualTo(TableColumnKind.Ignore));
        Assert.That(GetMessages(viewModel).Where(message => !message.Contains("film01_")), Is.Empty, "Only files of the example are absent");
        await host.ScreenshotAsync("table-example");
    }

    [AvaloniaTest]
    public async Task CopiedCells_BecomePackage()
    {
        var folder = TestPictures.CreateFolder(["кадры/film01_1.jpg", "кадры/film01_2.jpg", "кадры/film01_3.jpg"]);
        using var dialogs = new FakeWizardDialogs { ClipboardText = CopiedCells, Folder = folder };
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenTableWizardAsync();
        viewModel.Info.HasQualityControl = false;

        viewModel.PasteTable.Execute(null);
        await host.LayoutAsync();
        Assert.That(viewModel.SourceInfo, Is.EqualTo("Строк: 5, столбцов: 12"));
        Assert.That(GetMessages(viewModel), Has.Some.EqualTo("Не найдено: 2 файла: film01 (строка 4), film99.jpg (строка 5)"));

        viewModel.SelectMediaFolder.Execute(null);
        await host.WaitAsync(() => viewModel.Media.HasFolder && !viewModel.IsBusy);
        Assert.That(viewModel.Draft.Media.Files, Has.Count.EqualTo(3), "«film01» means all frames of the film");

        Assert.That(GetMessages(viewModel), Is.EquivalentTo(new[]
        {
            "Строка 5: неверная цена «сто»",
            "Строка 5: нет ответа",
            "Не найдено: 1 файл: film99.jpg (строка 5)",
        }));

        await host.ScreenshotAsync("table-preview");

        // The meaning of a column can be changed
        viewModel.Columns.Single(column => column.Header == "Комментарий").Kind = nameof(TableColumnKind.Source);
        viewModel.UpdateNow();
        Assert.That(viewModel.Draft.Questions.ElementAt(1).Model.Info.Sources, Is.EqualTo(new[] { "Не Сидней" }));

        // Errors are not hidden: the user confirms that the rest will be fixed manually
        host.Answer = (_, buttons) => buttons.First(button => button.IsCancel).Result;
        viewModel.Create.Execute(null);
        await host.LayoutAsync();
        Assert.That(host.Messages.Single(), Does.StartWith("В исходных данных есть ошибки (2)"));
        Assert.That(host.Main.ActiveDocument, Is.Null);

        host.Answer = null;
        viewModel.Create.Execute(null);
        await host.WaitAsync(() => host.Main.ActiveDocument != null);

        var package = host.Document.Package;
        Assert.That(package.Rounds.Select(round => round.Model.Name), Is.EqualTo(new[] { "1-й раунд", "Финал" }));
        Assert.That(package.Rounds[0].Themes[0].Questions[0].Right, Is.EqualTo(new[] { "B" }));
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(3));
        Assert.That(view.IsAttachedToVisualTree(), Is.False);
    }

    [AvaloniaTest]
    public async Task Page_LooksGood_InDarkThemeAndNarrowWindow()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenTableWizardAsync();
        viewModel.LoadText(CopiedCells);
        await host.LayoutAsync();

        var options = view.FindDescendant<ScrollViewer>(control => control.Name == "options")!;
        options.Offset = new Vector(0, 640);
        await host.ScreenshotAsync("table-options");
        options.Offset = default;

        AppSettings.Default.Theme = ThemeOption.Dark;
        await host.ScreenshotAsync("table-dark");

        AppSettings.Default.Theme = ThemeOption.Light;
        host.Window.Width = 760;
        await host.ScreenshotAsync("table-760");

        foreach (var control in options.GetVisualDescendants().OfType<Control>().Where(control => control is TextBox or Button or ComboBox or CheckBox && control.IsEffectivelyVisible))
        {
            Assert.That(control.TranslatePoint(new Point(control.Bounds.Width, 0), options)!.Value.X, Is.LessThanOrEqualTo(options.Bounds.Width + 0.5), $"{control.GetType().Name} {control.Name}");
        }
    }

    [AvaloniaTest]
    public async Task PasteField_ReadsTable()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenTableWizardAsync();

        var box = view.FindDescendant<TextBox>(control => control.Name == "pasteBox")!;
        box.Focus();
        box.Text = "Вопрос\tОтвет\nСтолица Италии\tРим\n";
        await host.LayoutAsync();

        Assert.That(viewModel.Draft.Questions.Single().Model.Right, Is.EqualTo(new[] { "Рим" }));
        Assert.That(viewModel.SourceName, Is.EqualTo("Из буфера обмена"));
    }

    [AvaloniaTest]
    public async Task FileFormat_CanBeChanged()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await host.OpenTableWizardAsync();
        var path = Path.Combine(TestEnvironment.CreateFolder(), "вопросы.csv");
        await File.WriteAllBytesAsync(path, TextDecoder.Encodings["windows-1251"].GetBytes("Тема,Вопрос,Ответ\r\nСтолицы,\"Столица, Италии\",Рим\r\n"));

        await viewModel.LoadFileAsync(path);
        Assert.That(viewModel.Draft.Themes.Single().Model.Name, Is.EqualTo("Столицы"));
        Assert.That(viewModel.Info.Name, Is.EqualTo("вопросы"));
        Assert.That(viewModel.IsFile, Is.True);

        // Headers cannot be recognized in a wrong encoding: the page explains it and returns to normal with the right one
        viewModel.Encoding = "koi8-r";
        Assert.That(viewModel.HasNoQuestions, Is.True);
        await host.ScreenshotAsync("table-wrong-encoding");
        viewModel.Encoding = "windows-1251";
        Assert.That(viewModel.HasNoQuestions, Is.False);
        Assert.That(viewModel.Draft.Questions.Count(), Is.EqualTo(1));
        viewModel.Delimiter = ";";
        Assert.That(viewModel.Columns, Has.Count.EqualTo(1));
        viewModel.Delimiter = ",";
        Assert.That(viewModel.Columns, Has.Count.EqualTo(3));

        // Columns set by the user are not recognized again
        viewModel.Columns[0].Kind = nameof(TableColumnKind.Comment);
        viewModel.HasHeader = false;
        Assert.That(viewModel.Columns[0].KindValue, Is.EqualTo(TableColumnKind.Comment));
        Assert.That(viewModel.Draft.Questions.Count(), Is.EqualTo(2), "The first row is a question now");
    }

    [AvaloniaTest]
    public async Task Spreadsheet_IsNotReadDirectly_AndUserIsTold()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await host.OpenTableWizardAsync();

        await viewModel.LoadFileAsync("C:/questions.xlsx");
        Assert.That(host.Messages.Single(), Does.Contain("Скопируйте ячейки"));
        viewModel.PasteTable.Execute(null);
        Assert.That(host.Messages[^1], Does.StartWith("В буфере обмена нет таблицы"));
        Assert.That(viewModel.HasTable, Is.False);
    }

    [AvaloniaTest]
    public async Task ExportedTable_IsEdited_AndReplacesQuestions()
    {
        using var dialogs = new FakeWizardDialogs { SavePath = Path.Combine(TestEnvironment.CreateFolder(), "таблица.csv") };
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var document = host.Document;
        document.Package.HasQualityControl = false;
        var before = DescribeRounds(document);
        var fileCount = GetFileCount(document);

        PackageWizards.ExportToTable(document);
        Assert.That(host.Messages.Single(), Does.StartWith("Таблица сохранена: 35 вопросов."));
        var text = await File.ReadAllTextAsync(dialogs.SavePath);
        Assert.That(text, Does.StartWith("Раунд;"));

        var (viewModel, _) = await host.OpenTableWizardAsync();
        await viewModel.LoadFileAsync(dialogs.SavePath);
        await host.WaitAsync(() => !viewModel.IsBusy && viewModel.Media.Info.StartsWith("В пакете"));
        viewModel.Target.Selected = viewModel.Target.Options.Single(option => option.Placement == DraftPlacement.Replace);
        viewModel.UpdateNow();
        Assert.That(GetMessages(viewModel).Where(message => message.StartsWith("Не найдено")), Is.Empty, "Files are taken from the opened package");
        Assert.That(viewModel.CreateTitle, Is.EqualTo("Заменить"));

        viewModel.Create.Execute(null);
        await host.WaitAsync(() => host.Main.ActiveDocument == document);

        Assert.That(DescribeRounds(document), Is.EqualTo(before), "An unchanged table changes nothing");
        Assert.That(GetFileCount(document), Is.EqualTo(fileCount));
        Assert.That(host.Messages, Has.Count.EqualTo(1), "Nothing to confirm");

        document.OperationsManager.Undo.Execute(null);
        Assert.That(DescribeRounds(document), Is.EqualTo(before));
        Assert.That(document.OperationsManager.Undo.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task ExportedTable_BecomesNewPackage_WithMedia()
    {
        using var dialogs = new FakeWizardDialogs { SavePath = Path.Combine(TestEnvironment.CreateFolder(), "таблица.csv") };
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var source = host.Document;
        PackageWizards.ExportToTable(source);

        var (viewModel, _) = await host.OpenTableWizardAsync();
        await viewModel.LoadFileAsync(dialogs.SavePath);
        await host.WaitAsync(() => !viewModel.IsBusy && viewModel.Media.Info.StartsWith("В пакете"));
        viewModel.Create.Execute(null);
        await host.WaitAsync(() => host.Main.ActiveDocument != null && host.Main.ActiveDocument != source);
        var document = host.Document;

        // Media must not depend on the source package
        source.Changed = false;
        await source.Close.ExecuteAsync(null);
        var path = Path.Combine(TestEnvironment.CreateFolder(), "copy.siq");
        await document.SaveAsInternalAsync(path);

        using var saved = SIDocument.Load(File.OpenRead(path));
        using var original = SIDocument.Load(File.OpenRead(TestEnvironment.DemoPackage));
        Assert.That(PackageComparer.Describe(saved.Package), Is.EqualTo(PackageComparer.Describe(original.Package)));
        Assert.That(PackageProperties.Write(saved.Package), Is.EqualTo(PackageProperties.Write(original.Package)), "Name, tags, logo, difficulty...");
        Assert.That(saved.Images, Is.EquivalentTo(original.Images));
        Assert.That(saved.Audio, Is.EquivalentTo(original.Audio));
        Assert.That(saved.Video, Is.EquivalentTo(original.Video));
    }

    /// <summary>
    /// Creates a package with a card of its author.
    /// </summary>
    private static string CreateDescribedPackage()
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "Моя игра.siq");
        using var stream = File.Create(path);
        using var document = SIDocument.Create("Моя игра", "@1", stream);
        var package = document.Package;
        package.Global.Authors.Add(new AuthorInfo { Id = "1", Name = "Иван", Surname = "Петров" });
        (package.Difficulty, package.Info.Comments.Text) = (8, "О пакете");
        package.Tags.Add("Кино");

        var question = TestPackages.CreateQuestion(100, "Вопрос", "Ответ");
        question.Info.Authors.Add("@1");
        package.Rounds.Add(new Round { Name = "Раунд", Themes = { new Theme { Name = "Тема", Questions = { question } } } });
        document.Save();
        return path;
    }

    [AvaloniaTest]
    public async Task DescriptionEditedInTable_IsReturned([Values] bool isAccepted)
    {
        using var dialogs = new FakeWizardDialogs { SavePath = Path.Combine(TestEnvironment.CreateFolder(), "таблица.csv") };
        using var host = await AppHost.StartAsync(CreateDescribedPackage());
        var document = host.Document;
        var package = document.Package.Model;
        PackageWizards.ExportToTable(document);

        var (viewModel, view) = await host.OpenTableWizardAsync();
        await viewModel.LoadFileAsync(dialogs.SavePath);
        viewModel.Target.Selected = viewModel.Target.Options[^1];
        viewModel.UpdateNow();
        Assert.That(viewModel.Info.Changes, Is.Empty, "Nothing has been changed");

        var table = await File.ReadAllTextAsync(dialogs.SavePath);
        await File.WriteAllTextAsync(dialogs.SavePath, table.Replace("Имя пакета=Моя игра", "Имя пакета=Наша игра").Replace("Теги=Кино", "Теги=Кино; Музыка").Replace("Сложность=8\r\n", "").Replace("Сложность=8\n", "").Replace(";О пакете;", ";;"));
        await viewModel.LoadFileAsync(dialogs.SavePath);
        viewModel.UpdateNow();
        Assert.That(viewModel.Info.Changes, Is.EqualTo("Обновить описание пакета: имя пакета, теги, сложность, комментарий"));
        await host.LayoutAsync();
        view.Get<ScrollViewer>("options").ScrollToEnd();
        await host.ScreenshotAsync("table-description");
        Assert.That(view.Get<CheckBox>("updateDescription").IsEffectivelyVisible, Is.True);

        viewModel.Info.AreChangesAccepted = isAccepted;
        viewModel.Create.Execute(null);
        await host.WaitAsync(() => host.Main.ActiveDocument == document);

        Assert.That(package.Info.Authors, Is.EqualTo(new[] { "@1" }), "Cards of authors are not replaced with their names");
        Assert.That(package.Rounds[0].Themes[0].Questions[0].Info.Authors, Is.EqualTo(new[] { "@1" }));
        var (oldState, newState) = (("Моя игра", 8, "О пакете", "Кино"), ("Наша игра", 5, "", "Кино, Музыка"));
        Assert.That(GetState(), Is.EqualTo(isAccepted ? newState : oldState));

        document.OperationsManager.Undo.Execute(null);
        Assert.That(GetState(), Is.EqualTo(oldState));
        Assert.That(document.OperationsManager.Undo.CanExecute(null), Is.False, "Questions and the description are changed together");

        (string, int, string, string) GetState() => (package.Name, package.Difficulty, package.Info.Comments.Text, string.Join(", ", package.Tags));
    }

    [AvaloniaTest]
    public async Task PartOfTable_ReplacesQuestions_OnlyAfterConfirmation()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(2, 2));
        var document = host.Document;
        var (viewModel, _) = await host.OpenTableWizardAsync();
        viewModel.LoadText("Вопрос\tОтвет\nСтолица Италии\tРим\n");
        viewModel.Target.Selected = viewModel.Target.Options[^1];

        host.Answer = (_, buttons) => buttons.First(button => button.IsCancel).Result;
        viewModel.Create.Execute(null);
        Assert.That(host.Messages.Single(), Does.StartWith("Сейчас в пакете 12 вопросов, а после замены будет 1 вопрос."));
        Assert.That(document.QuestionCount, Is.EqualTo(12));

        host.Answer = null;
        viewModel.Create.Execute(null);
        await host.WaitAsync(() => host.Main.ActiveDocument == document);
        Assert.That(document.QuestionCount, Is.EqualTo(1));
        document.OperationsManager.Undo.Execute(null);
        Assert.That(document.QuestionCount, Is.EqualTo(12));
    }

    [AvaloniaTest]
    public async Task MissingFiles_AreFound_InPackageOpenedLater()
    {
        using var dialogs = new FakeWizardDialogs { SavePath = Path.Combine(TestEnvironment.CreateFolder(), "таблица.csv") };
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        PackageWizards.ExportToTable(host.Document);
        await host.Document.Close.ExecuteAsync(null);

        var (viewModel, _) = await host.OpenTableWizardAsync();
        await viewModel.LoadFileAsync(dialogs.SavePath);
        await host.WaitAsync(() => !viewModel.IsBusy);
        Assert.That(viewModel.Media.Info, Does.StartWith("Не хватает: 12 файлов. Укажите папку с ними или откройте пакет, в котором они лежат"));

        App.Current!.OpenFile(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        await host.WaitAsync(() => viewModel.Draft.MissingFileCount == 0);
        Assert.That(viewModel.Media.Info, Does.StartWith("В пакете «SIGameTestNew»: "));

        // Files of a closed package are not available any more
        var document = host.Main.DocList.OfType<QDocument>().Single();
        await document.Close.ExecuteAsync(null);
        await host.WaitAsync(() => viewModel.Draft.MissingFileCount == 12);
    }

    [AvaloniaTest]
    public async Task Description_IsFilledByTable_UntilUserChangesIt()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await host.OpenTableWizardAsync();
        const string Questions = "Вопрос\tОтвет\tАвтор\tКомментарий\tПрочие параметры\n\t\tИванов; Петров\tО пакете\t\"Имя пакета=Кино\nТеги=Фильмы; Музыка\nКонтроль качества=нет\nСложность=8\"\n1\t2\t\t\t\n";

        viewModel.LoadText(Questions);
        Assert.That((viewModel.Info.Name, viewModel.Info.Author, viewModel.Info.Tags, viewModel.Info.Comment), Is.EqualTo(("Кино", "Иванов; Петров", "Фильмы, Музыка", "О пакете")));
        Assert.That(viewModel.Info.HasQualityControl, Is.False);
        Assert.That(GetMessages(viewModel), Is.Empty);

        viewModel.Info.Author = "Сидоров";
        viewModel.LoadText(Questions.Replace("Имя пакета=Кино", "Имя пакета=Театр"));
        Assert.That((viewModel.Info.Name, viewModel.Info.Author), Is.EqualTo(("Театр", "Сидоров")));

        viewModel.LoadText("Вопрос\tОтвет\n1\t2\n");
        Assert.That((viewModel.Info.Name, viewModel.Info.Author, viewModel.Info.Tags), Is.EqualTo(("Вопросы SIGame", "Сидоров", "")));

        viewModel.LoadText(Questions.Replace("Теги=Фильмы; Музыка", "Теги=Кино, театр; Музыка"));
        Assert.That(viewModel.Info.CreateInfo(viewModel.Draft.Info).Tags, Is.EqualTo(new[] { "Кино, театр", "Музыка" }));

        viewModel.LoadText(Questions);
        viewModel.Create.Execute(null);
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        var package = host.Document.Package.Model;
        Assert.That((package.Name, package.Difficulty, package.Info.Comments.Text), Is.EqualTo(("Кино", 8, "О пакете")));
        Assert.That(package.Info.Authors, Is.EqualTo(new[] { "Сидоров" }));
        Assert.That(package.Tags, Is.EqualTo(new[] { "Фильмы", "Музыка" }));
    }

    [AvaloniaTest]
    public async Task Export_TellsWhatIsAbsentInTable()
    {
        using var dialogs = new FakeWizardDialogs { SavePath = Path.Combine(TestEnvironment.CreateFolder(), "таблица.csv") };
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(2, 2));
        host.Document.Package.Model.Rounds[0].Themes[1].Questions[2].Script = new Script();

        PackageWizards.ExportToTable(host.Document);
        var message = host.Messages.Single();
        Assert.That(message, Does.StartWith("Таблица сохранена: 12 вопросов.\n\nВ таблицу не поместилось:\n• Сценарии вопросов: R1 › R1T2 › 300\n\n"));
        Assert.That(message, Does.Contain("«Заменить все раунды»").And.Not.Contain("Картинки"));

        var window = new MessageDialog(message, MessageKind.Warning, [new DialogButton("OK", 0, true)]);
        window.Show();
        await host.ScreenshotAsync("table-export-message", window);
        window.Close();
    }

    [AvaloniaTest]
    public async Task RowsAboveHeader_AreExplained()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await host.OpenTableWizardAsync();
        viewModel.LoadText("Мои вопросы\t\n\t\nВопрос\tОтвет\nСтолица Италии\tРим\n");

        Assert.That(viewModel.SourceInfo, Is.EqualTo("Строк: 1, столбцов: 2. Заголовки — в строке 3, строки выше не используются"));
        Assert.That(viewModel.Draft.Questions.Single().Number, Is.EqualTo(4));

        viewModel.HasHeader = false;
        Assert.That(viewModel.SourceInfo, Is.EqualTo("Строк: 3, столбцов: 2"));
    }

    [AvaloniaTest]
    public async Task MissingAnswers_AreMarked_OnlyWhenNecessary()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, _) = await host.OpenTableWizardAsync();

        viewModel.LoadText(
            "Цена\tТип\tВопрос\tA\tB\tОтвет\tТип ответа\n" +
            "100\t\tВопрос\t\t\tОтвет\t\n" +
            "200\t\tВопрос\tДа\tНет\t\t\n" +
            "300\tС секретом без вопроса\t\t\t\t\t\n" +
            "400\t\tСыграйте\t\t\t\tМини-игра\n" +
            "(пустой)\t\t\t\t\t\t\n");

        Assert.That(viewModel.Preview.Rows.OfType<QuestionRow>().Select(row => (row.Answer, row.IsAnswerMissing)), Is.EqualTo(new[]
        {
            ("Ответ", false), ("", true), ("", false), ("", false), ("", false)
        }));

        Assert.That(GetMessages(viewModel), Is.EqualTo(new[] { "Строка 3: нет ответа" }));
    }

    [AvaloniaTest]
    public async Task EmptyColumns_AreNotShown()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenTableWizardAsync();
        viewModel.LoadText("Вопрос\t\tОтвет\t\t\nСтолица Италии\t\tРим\t\t\n");
        await host.LayoutAsync();

        Assert.That(viewModel.SourceInfo, Is.EqualTo("Строк: 1, столбцов: 2"));
        Assert.That(view.Get<ItemsControl>("columns").GetVisualDescendants().OfType<FieldRow>().Where(row => row.IsEffectivelyVisible).Select(row => row.Caption), Is.EqualTo(new[] { "Вопрос", "Ответ" }));
        Assert.That(viewModel.Draft.Questions.Single().Model.Right, Is.EqualTo(new[] { "Рим" }));
    }

    [AvaloniaTest]
    public async Task CommandEnter_CreatesPackage()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenTableWizardAsync();
        viewModel.LoadText("Вопрос\tОтвет\nСтолица Италии\tРим\n");
        await host.LayoutAsync();

        view.FindDescendant<TextBox>(box => box.Name == "packageName")!.Focus();
        Dispatcher.UIThread.RunJobs();
        host.Window.KeyPress(Key.Enter, RawInputModifiers.Control, PhysicalKey.None, null);
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        Assert.That(host.Document.QuestionCount, Is.EqualTo(1));
    }
}
