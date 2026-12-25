using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.Mac.Views.Workspaces.About;
using SIQuester.ViewModel;
using System.IO.Compression;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Page shown while a package is being opened, and the page "About".
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class LoaderViewTests
{
    private static string CreateFile(byte[] data)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "Пакет.siq");
        File.WriteAllBytes(path, data);
        return path;
    }

    private static string CreateArchive(string content)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), "Пакет.siq");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        using var writer = new StreamWriter(archive.CreateEntry("content.xml").Open());
        writer.Write(content);
        return path;
    }

    private static async Task<DocumentLoaderView> OpenAsync(AppHost host, string path)
    {
        host.Main.Open.Execute(path);
        await host.WaitAsync(() => host.Main.DocList is [DocumentLoaderViewModel { ErrorMessage: not null }]);
        var view = await host.WaitForPageAsync<DocumentLoaderView>();
        await host.WaitAsync(() => !string.IsNullOrEmpty(view.Get<SelectableTextBlock>("reason").Text));
        return view;
    }

    [AvaloniaTest]
    public async Task Error_IsExplained()
    {
        const string DamagedText = "Текст пакета повреждён";
        using var host = await AppHost.StartAsync();

        var cases = new Dictionary<string, string>
        {
            [Path.Combine(TestEnvironment.CreateFolder(), "missing.siq")] = "Файл не найден",
            [CreateFile([])] = "Файл пуст",
            [CreateFile("not a package"u8.ToArray())] = "Это не пакет вопросов",
            [CreateArchive("<package version=\"5\"><rounds>")] = DamagedText,
            [CreateArchive("<package name=\"x\" version=\"99\" xmlns=\"https://github.com/VladimirKhil/SI/blob/master/assets/siq_5.xsd\" />")] = "Версия пакета 99 не поддерживается",
        };

        foreach (var (path, reason) in cases)
        {
            var view = await OpenAsync(host, path);
            Assert.That(view.Get<SelectableTextBlock>("reason").Text, Does.StartWith(reason));
            Assert.That(view.Get<SelectableTextBlock>("details").IsVisible, Is.EqualTo(reason == DamagedText), "Only a place of an error is something new");
            Assert.That(view.FindDescendant<ProgressBar>(bar => bar.IsEffectivelyVisible), Is.Null);
            Assert.That(view.Get<Button>("closeButton").IsFocused, Is.True);

            host.Press(Key.Escape);
            await host.LayoutAsync();
            Assert.That(host.Main.DocList, Is.Empty);
        }
    }

    [AvaloniaTest]
    public async Task Retry_OpensRestoredFile()
    {
        using var host = await AppHost.StartAsync();
        var package = TestPackages.CreateSimple();
        var hidden = package + ".moved";
        File.Move(package, hidden);

        var view = await OpenAsync(host, package);
        File.Move(hidden, package);
        view.Get<Button>("retryButton").PerformClick();
        await host.WaitAsync(() => host.Main.ActiveDocument != null);

        Assert.That(host.Main.DocList, Has.Count.EqualTo(1), "The tab with the error is replaced");
        Assert.That(host.Document.Path, Is.EqualTo(package));
    }

    [AvaloniaTest]
    public async Task Cancel_ClosesTab_WhileLoading()
    {
        using var host = await AppHost.StartAsync();
        var isCancelled = false;
        var loader = new DocumentLoaderViewModel("Пакет из библиотеки");
        host.Main.DocList.Add(loader);

        _ = loader.LoadAsync(async token =>
        {
            token.Register(() => isCancelled = true);
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        });

        var view = await host.WaitForPageAsync<DocumentLoaderView>();
        Assert.That(view.FindDescendant<ProgressBar>()!.IsEffectivelyVisible, Is.True);

        view.Get<Button>("cancelButton").PerformClick();
        await host.LayoutAsync();
        Assert.That(host.Main.DocList, Is.Empty);
        Assert.That(isCancelled, Is.True);
    }

    [AvaloniaTest]
    public async Task DownloadError_AdvisesToCheckConnection()
    {
        using var host = await AppHost.StartAsync();
        var loader = new DocumentLoaderViewModel("Пакет из библиотеки");
        host.Main.DocList.Add(loader);
        Assert.ThrowsAsync<HttpRequestException>(() => loader.LoadAsync(_ => Task.FromException<QDocument>(new HttpRequestException("No such host is known"))));

        var view = await host.WaitForPageAsync<DocumentLoaderView>();
        await host.WaitAsync(() => view.Get<SelectableTextBlock>("details").IsVisible);
        Assert.That(view.Get<SelectableTextBlock>("reason").Text, Is.EqualTo("Пакет не удалось загрузить"));
        Assert.That(view.Get<SelectableTextBlock>("details").Text, Is.EqualTo("Нет связи с сервером. Проверьте подключение к интернету"));
        Assert.That(view.Get<Button>("retryButton").IsVisible, Is.False);
    }

    [AvaloniaTest]
    public async Task About_ShowsVersionsAndLicences()
    {
        using var host = await AppHost.StartAsync();
        host.Main.About.Execute(null);
        var view = await host.WaitForPageAsync<AboutView>();

        Assert.That(view.Get<SelectableTextBlock>("version").Text, Is.EqualTo($"Версия {typeof(App).Assembly.GetName().Version!.ToString(3)}"));
        Assert.That(view.Get<TextBlock>("origin").Text, Does.Contain("Неофициальная версия").And.Contain("Владимир Хиль"));

        var model = (AboutPageModel)view.Get<ScrollViewer>("root").DataContext!;
        var licences = model.Licenses;
        Assert.That(licences[0].Title, Is.EqualTo("SIQuester"));
        Assert.That(licences[0].Text, Does.StartWith("MIT License").And.Contain("VladimirKhil"));
        Assert.That(licences.Select(licence => licence.Title), Does.Contain("Polly").And.Contain("Modern UI Icons"));
        Assert.That(licences.Select(licence => licence.Title), Does.Not.Contain("MahApps.Metro"), "The library is used only on Windows");
        Assert.That(model.Components.Select(component => component.Name), Has.None.Matches<string>(name => licences.Any(licence => licence.Title.Contains(name))));
    }
}
