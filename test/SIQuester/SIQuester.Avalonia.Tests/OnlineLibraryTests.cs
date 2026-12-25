using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.Mac.Views.Workspaces.Online;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Configuration;
using SIQuester.ViewModel.Contracts;
using SIStorage.Service.Contract.Models;
using SIStorage.Service.Contract.Requests;
using SIStorageService.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Import from online libraries. Real services are never used in tests.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class OnlineLibraryTests
{
    private const string Tour = """
        <tournament>
            <Title>первый тур.</Title>
            <FileName>one.1.txt</FileName>
            <Editors>Пётр Иванов</Editors>
            <question>
                <Question>Столицы
           10. Столица Франции.
           20. Столица Италии.</Question>
                <Answer>   10. париж.
           20. рим.</Answer>
                <Authors>Анна Орлова</Authors>
                <Sources></Sources>
                <Comments></Comments>
            </question>
        </tournament>
        """;

    private static IDocumentViewModelFactory DocumentFactory => App.Current!.Services.GetRequiredService<IDocumentViewModelFactory>();

    private static FakeTourDatabase CreateDatabase() => new()
    {
        Pages =
        {
            ["SVOYAK"] = FakeTourDatabase.CreateList(("Кубок Москвы", "Ч", "/moscow.txt"), ("Чемпионат Казани", "Ч", "/kazan.txt")),
            ["moscow"] = FakeTourDatabase.CreateList(("Первый тур", "Т", "one.1"), ("Сломанный тур", "Т", "one.2")),
            ["one.1"] = Tour,
            ["one.2"] = "<tournament><question><Question>Тема\n   10. Вопрос</Question><Answer>12</Answer><Authors/><Sources/></question></tournament>",
        }
    };

    private static async Task<(ImportDBStorageView view, TourDatabaseModel model)> OpenDatabaseAsync(AppHost host, FakeTourDatabase database)
    {
        host.Main.DocList.Add(new ImportDBStorageViewModel(DocumentFactory, database, new AppOptions()));
        Assert.That(database.Requests, Is.Empty, "Nothing is requested before the page is opened");
        var view = await host.WaitForPageAsync<ImportDBStorageView>();
        var model = (TourDatabaseModel)view.Get<Grid>("root").DataContext!;
        await host.WaitAsync(() => !model.IsLoading);
        return (view, model);
    }

    [AvaloniaTest]
    public async Task Database_IsBrowsedAndImported()
    {
        using var host = await AppHost.StartAsync();
        var database = CreateDatabase();
        var (view, model) = await OpenDatabaseAsync(host, database);

        Assert.That(model.Tours.Select(tour => tour.Name), Is.EqualTo(new[] { "Кубок Москвы 2024-05-01 (тем: 2)", "Чемпионат Казани 2024-05-01 (тем: 2)" }));
        await host.ScreenshotAsync("online-database");

        // Everything is done by the keyboard: the filter, then the tree
        host.Type(view.Get<TextBox>("filterBox"), "моск");
        Assert.That(model.Tours, Has.Count.EqualTo(1));

        var tree = view.Get<TreeView>("tree");
        tree.ContainerFromIndex(0)!.Focus();
        model.Selected = model.Tours[0];
        host.Press(Key.Right);
        await host.WaitAsync(() => model.Tours[0].ChildrenLoaded);
        await host.LayoutAsync();
        Assert.That(database.Requests, Is.EqualTo(new[] { "SVOYAK", "moscow" }));

        host.Press(Key.Right);
        Assert.That(model.Selected, Is.SameAs(model.Tours[0].Children[0]));
        await host.ScreenshotAsync("online-database-tour");
        host.Press(Key.Enter);
        await host.WaitAsync(() => host.Main.ActiveDocument != null);

        var package = host.Document.Document.Package;
        Assert.That(package.Name, Is.EqualTo("Первый тур"));
        Assert.That(package.Info.Authors[0], Does.Contain("Пётр Иванов"));
        var theme = package.Rounds[0].Themes[0];
        Assert.That(theme.Name, Is.EqualTo("Столицы"));
        Assert.That(theme.Questions.Select(question => $"{question.Price} {question.GetText()} = {question.Right[0]}"), Is.EqualTo(new[] { "10 Столица Франции = Париж", "20 Столица Италии = Рим" }));
        Assert.That(host.Document.Changed, Is.True, "An imported package must not be lost when it is closed");
    }

    [AvaloniaTest]
    public async Task Database_ShowsClearMessage_WhenOffline()
    {
        using var host = await AppHost.StartAsync();
        var database = CreateDatabase();
        database.IsOffline = true;
        var (view, model) = await OpenDatabaseAsync(host, database);

        Assert.That(view.Get<SelectableTextBlock>("error").Text, Does.StartWith("Нет связи с db.chgk.info. Проверьте подключение к интернету"));
        Assert.That(host.Messages, Is.Empty, "The message is shown on the page");
        await host.ScreenshotAsync("online-database-offline");

        database.IsOffline = false;
        view.Get<Button>("retryButton").PerformClick();
        await host.WaitAsync(() => model.IsLoaded);
        Assert.That(model.ErrorMessage, Is.Null);

        // A tournament which could not be opened is closed again, so the user can repeat
        database.IsOffline = true;
        await model.ExpandAsync(model.Tours[0]);
        Assert.That(model.Tours[0].IsExpanded, Is.False);
        Assert.That(model.ErrorMessage, Is.Not.Null);
        Assert.That(view.Get<Button>("retryButton").IsVisible, Is.False);
    }

    [AvaloniaTest]
    public async Task Database_ExplainsNonStandardTour()
    {
        using var host = await AppHost.StartAsync();
        var (_, model) = await OpenDatabaseAsync(host, CreateDatabase());
        await model.ExpandAsync(model.Tours[0]);
        model.Selected = model.Tours[0].Children[1];

        await model.ImportAsync();
        var view = await host.WaitForPageAsync<DocumentLoaderView>();
        Assert.That(view.Get<SelectableTextBlock>("details").Text, Is.EqualTo("вопросы этого тура записаны в базе в нестандартном виде"));
        Assert.That(host.Messages, Is.Empty);
    }

    private static async Task<(ImportSIStorageView view, LibraryModel model)> OpenLibraryAsync(AppHost host, FakeLibrary library)
    {
        var workspace = new ImportSIStorageViewModel(new StorageViewModel(library), new AppOptions(), DocumentFactory);
        host.Main.DocList.Add(workspace);
        var loading = workspace.OpenAsync();
        var view = await host.WaitForPageAsync<ImportSIStorageView>();
        await host.WaitAsync(() => loading.IsCompleted && !workspace.IsProgress);
        return (view, (LibraryModel)view.Get<Grid>("root").DataContext!);
    }

    private static FakeLibrary CreateLibrary(Uri? address = null)
    {
        var library = new FakeLibrary();

        for (var i = 1; i <= 30; i++)
        {
            library.Items.Add(new Package
            {
                Id = Guid.NewGuid(),
                Name = i == 1 ? "Угадай место по кадрам. Самый длинный выпуск с дополнительными вопросами" : $"Пакет {i}",
                PublisherId = i % 2 + 1,
                AuthorIds = [10, 11],
                TagIds = [i % 3 == 0 ? 20 : 21],
                RestrictionIds = i % 5 == 0 ? [30] : [],
                QuestionCount = (short)(i * 10),
                Size = i * 5_000_000L,
                Difficulty = 5,
                CreateDate = new DateOnly(2024, 1, i),
                LanguageId = 40,
                ContentUri = address ?? new Uri("http://127.0.0.1:9/none.siq"),
            });
        }

        return library;
    }

    [AvaloniaTest]
    public async Task Library_IsFiltered()
    {
        using var host = await AppHost.StartAsync();
        var library = CreateLibrary();
        var (view, model) = await OpenLibraryAsync(host, library);

        Assert.That(model.Packages, Has.Count.EqualTo(30));
        Assert.That(library.Requests, Has.Count.EqualTo(1), "Filling of the lists must not start new requests");
        Assert.That(library.Requests[0].LanguageId, Is.EqualTo(40), "Packages in the interface language are shown first");
        Assert.That(model.Packages[0].Details, Is.EqualTo("Клуб знатоков · 10 вопросов · 4,8 МБ · сложность 5 · 01.01.2024"));
        await host.ScreenshotAsync("online-library");

        // Every letter must not be a request
        host.Type(view.Get<TextBox>("filterBox"), "кадрам");
        await host.WaitAsync(() => library.Requests.Count > 1 && !model.IsLoading);
        Assert.That(library.Requests, Has.Count.EqualTo(2));
        Assert.That(library.Requests[1].SearchText, Is.EqualTo("кадрам"));
        Assert.That(model.CountInfo, Is.EqualTo("1 пакет"));

        view.Get<TextBox>("filterBox").Text = "";
        await host.WaitAsync(() => model.Packages.Count == 30);

        view.Get<ListBox>("publishers").SelectedIndex = 2;
        await host.WaitAsync(() => model.Packages.Count == 15);
        Assert.That(library.Requests[^1].PublisherId, Is.EqualTo(1));

        view.Get<ComboBox>("tagBox").SelectedIndex = 2;
        await host.WaitAsync(() => model.Packages.Count == 5);
        Assert.That(library.Requests[^1].TagIds, Is.EqualTo(new[] { 20 }));

        view.Get<OptionPicker>("sortBox").Value = "new";
        await host.WaitAsync(() => !model.IsLoading);
        Assert.That(library.Orders[^1].SortMode, Is.EqualTo(PackageSortMode.CreatedDate));
        Assert.That(library.Orders[^1].SortDirection, Is.EqualTo(PackageSortDirection.Descending));
        Assert.That(host.Messages, Is.Empty);
    }

    [AvaloniaTest]
    public async Task Library_PackageIsDownloaded()
    {
        using var host = await AppHost.StartAsync();
        using var server = new FileServer(TestPackages.CreateSimple(2, 2, 2));
        var (view, model) = await OpenLibraryAsync(host, CreateLibrary(server.Address));
        Assert.That(view.Get<Button>("importButton").IsEnabled, Is.False, "Nothing is selected");

        var list = view.Get<ListBox>("packages");
        list.SelectedIndex = 3;
        await host.WaitAsync(() => list.ContainerFromIndex(3) != null);
        list.ContainerFromIndex(3)!.Focus();
        Assert.That(view.Get<Button>("importButton").IsEnabled, Is.True);
        host.Press(Key.Enter);
        await host.WaitAsync(() => host.Main.ActiveDocument != null);

        Assert.That(host.Document.Package.Rounds, Has.Count.EqualTo(2));
        Assert.That(host.Document.Document.Package.Rounds[1].Themes[1].Questions[1].Right[0], Is.EqualTo("R2T2Q2"));
        Assert.That(host.Main.DocList, Has.Count.EqualTo(2), "The library stays opened");
        Assert.That(model.Selected, Is.Not.Null);
    }

    [AvaloniaTest]
    public async Task Library_ShowsClearMessage_WhenOffline()
    {
        using var host = await AppHost.StartAsync();
        var library = CreateLibrary();
        library.IsOffline = true;
        var (view, model) = await OpenLibraryAsync(host, library);

        Assert.That(view.Get<SelectableTextBlock>("error").Text, Does.StartWith("Нет связи с vladimirkhil.com. Проверьте подключение к интернету"));
        Assert.That(host.Messages, Is.Empty, "The message is shown on the page");
        await host.ScreenshotAsync("online-library-offline");

        library.IsOffline = false;
        view.Get<Button>("retryButton").PerformClick();
        await host.WaitAsync(() => model.Packages.Count == 30);
        Assert.That(model.ErrorMessage, Is.Null);
    }
}
