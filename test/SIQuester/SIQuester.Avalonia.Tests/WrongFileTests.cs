using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces.TextImport;
using System.IO.Compression;
using System.Text;

namespace SIQuester.Mac.Tests;

/// <summary>
/// The user selects a wrong file or pastes wrong data: messages must be clear.
/// </summary>
internal sealed class WrongFileTests
{
    /// <summary>
    /// The application does it at the start, but some of the tests do not need the application.
    /// </summary>
    [OneTimeSetUp]
    public void RegisterEncodings() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>
    /// A document of a word processor was shown as a text for several minutes.
    /// </summary>
    [AvaloniaTest]
    public async Task Document_IsNotImportedAsText()
    {
        var data = new byte[300_000];
        new Random(1).NextBytes(data);

        using var host = await AppHost.StartAsync();
        host.Main.ImportTxt.Execute(TestImages.Save("Вопросы.docx", data));
        await host.LayoutAsync(200);

        var model = (SourceTextModel)host.Window.GetVisualDescendants().OfType<SourceTextView>().Single().DataContext!;
        Assert.That(model.Text, Is.Empty);
        Assert.That(model.Message, Does.StartWith("Содержимое файла не похоже на текст"));
    }

    [TestCase("utf-8")]
    [TestCase("windows-1251")]
    [TestCase("utf-16")]
    public void Text_IsRecognized(string encoding)
    {
        const string text = "Тема 1\n100. Вопрос — «кавычки», é, ½?\t\r\nОтвет: да\f\n";
        Assert.That(SourceTextModel.IsText(Encoding.GetEncoding(encoding).GetString(Encoding.GetEncoding(encoding).GetBytes(text))), Is.True);
    }

    /// <summary>
    /// Bullets are characters of a symbol font which do not exist in Unicode.
    /// </summary>
    [Test]
    public void ListFromWord_IsRecognized() => Assert.That(SourceTextModel.IsText("Тема 1\n\uF0B7 Да\n\uF0B7 Нет\n\uF0A7 Рио\n"), Is.True);

    [TestCase("utf-8")]
    [TestCase("windows-1251")]
    [TestCase("utf-16")]
    public void Archive_IsNotText(string encoding)
    {
        var data = new byte[30_000];
        new Random(1).NextBytes(data);
        Assert.That(SourceTextModel.IsText(Encoding.GetEncoding(encoding).GetString(data)), Is.False);
    }

    [AvaloniaTest]
    public async Task WrongClipboardData_IsExplained()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        Services.MacClipboardService.SetText("Привет");
        host.Document.Package.PasteInfo.Execute(null);
        Assert.That(host.Messages.Single(), Does.StartWith("В буфере обмена нет данных пакета"));
        Assert.That(host.Document.Changed, Is.False);
    }

    /// <summary>
    /// The user selects an archive with pictures instead of a package.
    /// </summary>
    [AvaloniaTest]
    public async Task ArchiveWithoutPackage_IsNotAttached()
    {
        using var content = new MemoryStream();

        using (var archive = new ZipArchive(content, ZipArchiveMode.Create, true))
        {
            archive.CreateEntry("readme.txt");
        }

        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        using var dialogs = new TestDialogs(App.Current!.PlatformManager) { OpenedFiles = [TestImages.Save("pictures.siq", content.ToArray())] };
        host.Document.ImportSiq.Execute(null);
        await host.LayoutAsync(200);
        Assert.That(host.Messages, Is.EqualTo(new[] { "Файл повреждён или не является пакетом" }));
        Assert.That(host.Document.Changed, Is.False);
    }

    /// <summary>
    /// An error in the middle of the deletion left the question deleted without a possibility to return it.
    /// </summary>
    [AvaloniaTest]
    public async Task QuestionWithUnknownContent_IsDeleted_AndRestored()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple());
        var theme = host.Document.Package.Rounds[0].Themes[0];
        var content = theme.Questions[0].Parameters.First(parameter => parameter.Key == QuestionParameterNames.Question).Value.ContentValue!;
        (content[0].Model.Type, content[0].Model.IsRef, content[0].Model.Value) = ("pdf", true, "file.pdf");
        var question = theme.Questions[0];

        question.Remove!.Execute(null);
        Assert.That(host.Messages, Is.Empty);
        Assert.That(theme.Questions, Has.Count.EqualTo(2));

        host.Document.OperationsManager.Undo.Execute(null);
        Assert.That(theme.Questions[0], Is.SameAs(question));
    }
}
