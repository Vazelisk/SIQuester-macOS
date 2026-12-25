using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.ViewModel;
using System.IO.Compression;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Import of XML and YAML files.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ImportFileTests
{
    private static void Import(AppHost host, TestDialogs dialogs, string file)
    {
        dialogs.OpenedFiles = [file];
        host.Messages.Clear();
        (Path.GetExtension(file) == ".xml" ? host.Main.ImportXml : host.Main.ImportYaml).Execute(null);
    }

    [AvaloniaTest]
    public async Task UnpackedPackage_IsImported_WithAllFiles()
    {
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(1, 1, 1));
        using var dialogs = new TestDialogs(App.Current!.PlatformManager);
        var document = host.Document;
        var folder = TestPictures.CreateFolder(["Рио_1.jpg", "кадр 2 [1].jpg", "film3.jpg"], 64, 36);
        var body = document.Package.Rounds[0].Themes[0].Questions[0].Parameters.First(parameter => parameter.Key == QuestionParameterNames.Question).Value.ContentValue!;

        foreach (var file in Directory.GetFiles(folder))
        {
            body.Add(new ContentItemViewModel(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = document.Images.AddFile(file).Model.Name }));
        }

        document.Save.Execute(null);
        await host.WaitAsync(() => !document.Changed && !document.IsSaving);
        var unpacked = TestEnvironment.CreateFolder();
        await ZipFile.ExtractToDirectoryAsync(document.Path, unpacked);

        Import(host, dialogs, Path.Combine(unpacked, "content.xml"));
        await host.WaitAsync(() => host.Main.ActiveDocument != document);
        Assert.That(host.Document.Images.Files.Select(file => file.Model.Name), Is.EquivalentTo(new[] { "Рио_1.jpg", "кадр 2 [1].jpg", "film3.jpg" }));
        Assert.That(host.Messages, Is.Empty);

        // Nothing is lost silently
        File.Delete(Directory.GetFiles(Path.Combine(unpacked, "Images"), "*film3*").Single());
        Import(host, dialogs, Path.Combine(unpacked, "content.xml"));
        Assert.That(host.Messages.Single(), Does.StartWith("Рядом с импортированным файлом нет файлов пакета (1): film3.jpg."));
    }

    [AvaloniaTest]
    [TestCase("empty.xml", "", "Файл повреждён или не является пакетом")]
    [TestCase("page.xml", "<html><body>Привет</body></html>", "Файл повреждён или не является пакетом")]
    [TestCase("text.xml", "просто текст", "Ошибка разметки: строка 1, позиция 1")]
    [TestCase("empty.yaml", "", "Файл повреждён или не является пакетом")]
    [TestCase("other.yaml", "version: 3\nservices:\n  web: nginx\n", "Ошибка разметки: строка 2, позиция 1")]
    [TestCase("tab.yaml", "name: Пакет\nrounds:\n  - name: 1\n\tthemes: []\n", "Ошибка разметки: строка ")]
    public async Task WrongFile_IsExplained(string name, string content, string message)
    {
        using var host = await AppHost.StartAsync();
        using var dialogs = new TestDialogs(App.Current!.PlatformManager);
        var path = Path.Combine(TestEnvironment.CreateFolder(), name);
        File.WriteAllText(path, content);
        Import(host, dialogs, path);
        Assert.That(host.Messages.Single(), Does.StartWith(message));
        Assert.That(host.Main.DocList, Is.Empty);
    }
}
