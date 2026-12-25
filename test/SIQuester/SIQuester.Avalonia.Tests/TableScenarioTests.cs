using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIPackages;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.Mac.Tools.Wizards.Views;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Everyday work with tables: from cells copied in a spreadsheet to the saved package and back.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class TableScenarioTests
{
    [AvaloniaTest]
    public async Task CopiedCells_AndFolder_BecomePackage()
    {
        // Cells copied in Excel: texts with line breaks and quotes are in quotes, the names of the round and themes are in merged cells
        using var dialogs = new FakeWizardDialogs
        {
            ClipboardText =
                "Раунд\tТема\tЦена\tВопрос\tОтвет\tКартинка\tДлительность\tКомментарий\r\n" +
                "Разминка\tКино\t100\t\"Назовите фильм\nпо кадрам\"\tТитаник; Titanic\tfilm01\t5\t\"Режиссёр \"\"Аватара\"\"\"\r\n" +
                "\t\t200\tНазовите фильм\tОлдбой / Oldboy\tfilm02_1.jpg; film02_2.jpg\t2,5\t\r\n" +
                "\tСтолицы\t1 000\tСтолица Франции\tПариж\t\t\t\r\n"
        };

        using var host = await AppHost.StartAsync();
        host.Click(host.Window.Get<Button>("tableImport"));
        var view = await host.GetPageAsync<TableImportView>();
        var viewModel = (TableImportViewModel)view.DataContext!;

        host.PressCommand(Key.V);
        await host.WaitAsync(() => viewModel.HasTable);
        Assert.That(viewModel.Preview.Problems.Single().Message, Is.EqualTo("Не найдено: 3 файла: film01 (строка 2), film02_1.jpg (строка 3), film02_2.jpg (строка 3)"));

        await host.DropFilesAsync(view, TestPictures.CreateFolder(["кадры/film01_1.jpg", "кадры/film01_2.jpg", "кадры/film02_1.jpg", "кадры/film02_2.jpg"]));
        await host.WaitAsync(() => viewModel.Draft.Media.Files.Count == 4);
        Assert.That(viewModel.Preview.Problems, Is.Empty);
        await host.ScreenshotAsync("scenario-cells");

        // The field for pasting has disappeared, the list of questions is ready for the keyboard
        host.Press(Key.Down);
        Assert.That(viewModel.Preview.SelectedRow, Is.Not.Null);
        host.PressCommand(Key.Enter);
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        using var saved = SIDocument.Load(File.OpenRead(await host.SaveAndCheckAsync()));

        Assert.That(PackageComparer.Describe(saved.Package), Is.EqualTo("""
            ROUND Разминка [standart]
              THEME Кино
                100 [] ( /  / Режиссёр "Аватара" / )
                  question = <text screen 0:00:00: Назовите фильм
            по кадрам> + <image@ screen 0:00:05: film01_1.jpg> + <image@ screen 0:00:05: film01_2.jpg>
                  right = Титаник | Titanic; wrong = 
                200 []
                  question = <text screen 0:00:00: Назовите фильм> + <image@ screen 0:00:02.5: film02_1.jpg> + <image@ screen 0:00:02.5: film02_2.jpg>
                  right = Олдбой | Oldboy; wrong = 
              THEME Столицы
                1000 []
                  question = <text screen 0:00:00: Столица Франции>
                  right = Париж; wrong = 
            """.Replace("\r", "")));
    }

    /// <summary>
    /// Tables saved by different programs contain the same questions.
    /// </summary>
    /// <param name="encoding">Encoding of the file.</param>
    /// <param name="delimiter">Delimiter of cells.</param>
    /// <param name="lineBreak">Line break: old versions of Excel for Mac write only "\r".</param>
    /// <param name="title">Text above the header: Numbers writes the name of the table there.</param>
    [AvaloniaTest]
    [TestCase("utf-8", ';', "\r\n", "")]
    [TestCase("utf-8", ',', "\n", "Таблица 1")]
    [TestCase("utf-16", '\t', "\r\n", "")]
    [TestCase("windows-1251", ';', "\r\n", "Вопросы для вечеринки")]
    [TestCase("x-mac-cyrillic", ';', "\r", "")]
    public async Task CsvFile_BecomesPackage(string encoding, char delimiter, string lineBreak, string title)
    {
        string[][] rows =
        [
            .. title.Length > 0 ? new[] { new[] { title, "", "", "", "" } } : [],
            ["Тема", "Цена", "Вопрос", "Ответ", "Картинка"],
            ["Кино", "100", "Кто сказал: «Привет, \"мир\"»;\nи где, когда?", "Маска, The Mask", "кадр 1.jpg"],
            ["", "200", "Ёлки", "Да; нет", ""],
        ];

        var folder = TestPictures.CreateFolder(["кадр 1.jpg", "лишний.jpg"]);
        var path = Path.Combine(folder, "Вечеринка.csv");
        var text = DelimitedText.Write(rows, delimiter).Replace("\r\n", "\n").Replace("\n", lineBreak);
        await File.WriteAllBytesAsync(path, TextDecoder.Encodings[encoding].GetBytes(text));

        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenTableWizardAsync();
        await host.DropFilesAsync(view, path);
        await host.WaitAsync(() => viewModel.Media.HasFolder && !viewModel.IsBusy);
        Assert.That(viewModel.Media.Folder, Is.EqualTo(folder), "Pictures are found near the table");
        Assert.That(viewModel.Preview.Problems, Is.Empty);

        host.Click(view.Get<Button>("create"));
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        Assert.That(host.Document.Package.Model.Name, Is.EqualTo("Вечеринка"));

        var theme = host.Document.Package.Rounds.Single().Themes.Single();
        Assert.That(theme.Model.Name, Is.EqualTo("Кино"));
        Assert.That(theme.Questions.Select(question => question.Model.Price), Is.EqualTo(new[] { 100, 200 }));
        Assert.That(theme.Questions[0].Model.GetContent().Select(item => item.Value), Is.EqualTo(new[] { "Кто сказал: «Привет, \"мир\"»;\nи где, когда?", "кадр 1.jpg" }));
        Assert.That(theme.Questions[0].Right, Is.EqualTo(new[] { "Маска, The Mask" }));
        Assert.That(theme.Questions[1].Right, Is.EqualTo(new[] { "Да", "нет" }));
        Assert.That(host.Document.Images.Files.Single().Model.Name, Is.EqualTo("кадр 1.jpg"));
        await host.SaveAndCheckAsync();
    }

    [AvaloniaTest]
    public async Task Table_IsEditedInSpreadsheet_AndReturned()
    {
        using var dialogs = new FakeWizardDialogs { SavePath = Path.Combine(TestEnvironment.CreateFolder(), "Вопросы.csv") };
        using var host = await AppHost.StartAsync(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage));
        var document = host.Document;
        document.Package.HasQualityControl = false;
        var before = PackageComparer.Describe(document.Package.Model);
        PackageWizards.ExportToTable(document);
        Assert.That(host.Messages.Single(), Does.StartWith("Таблица сохранена: 35 вопросов.").And.Not.Contain("не поместилось"));

        // Numbers writes commas, no byte order mark and other line breaks
        var rows = DelimitedText.Parse((await File.ReadAllTextAsync(dialogs.SavePath)).TrimStart('\uFEFF'), ';');
        var (question, answer) = (Array.IndexOf(rows[0], "Вопрос"), Array.IndexOf(rows[0], "Ответ"));
        var row = rows.First(cells => cells[question].Length > 0 && cells[answer].Length > 5);
        row[answer] = "Новый ответ; ещё один";
        await File.WriteAllTextAsync(dialogs.SavePath, DelimitedText.Write(rows, ',').Replace("\r\n", "\n"), new UTF8Encoding(false));

        var (viewModel, view) = await host.OpenTableWizardAsync();
        await host.DropFilesAsync(view, dialogs.SavePath);
        await host.WaitAsync(() => viewModel.HasTable && !viewModel.IsBusy && viewModel.Draft.MissingFileCount == 0);
        Assert.That(viewModel.TargetHint, Does.Contain("Заменить все раунды"));

        host.Click(view.Get<ComboBox>("target"));
        host.Press(Key.End);
        host.Press(Key.Enter);
        Assert.That(viewModel.CreateTitle, Is.EqualTo("Заменить"));
        host.Click(view.Get<Button>("create"));
        await host.WaitAsync(() => host.Main.ActiveDocument == document);

        var after = PackageComparer.Describe(document.Package.Model).Split('\n');
        var changed = after.Except(before.Split('\n')).Single();
        Assert.That(changed.Trim(), Does.StartWith("right = Новый ответ | ещё один"));
        Assert.That(after, Has.Length.EqualTo(before.Split('\n').Length));
        Assert.That(host.Messages, Has.Count.EqualTo(1), "Nothing to warn about");
    }
}
