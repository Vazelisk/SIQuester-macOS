using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.Mac.Views.Workspaces.FolderSearch;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Search for a text in packages of a folder.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class SearchFolderTests
{
    /// <summary>
    /// Creates a folder with two packages, a subfolder with one more package and a damaged file.
    /// </summary>
    private static string CreateFolder()
    {
        var folder = TestEnvironment.CreateFolder();
        var subfolder = Path.Combine(folder, "Архив", "2025");
        Directory.CreateDirectory(subfolder);

        File.Copy(TestPackages.CreateSimple(2, 2, 3), Path.Combine(folder, "б.siq"));
        File.Copy(TestPackages.CreateSimple(1, 1, 1), Path.Combine(folder, "а.siq"));
        File.Copy(TestPackages.CreateSimple(3, 1, 2), Path.Combine(subfolder, "в.SIQ"));
        File.WriteAllText(Path.Combine(folder, "сломанный.siq"), "not a package");
        File.WriteAllText(Path.Combine(folder, "заметки.txt"), "Вопрос 1-1-1");
        return folder;
    }

    private static async Task<(SearchFolderView view, FolderSearchModel model)> OpenAsync(AppHost host, string folder)
    {
        AppSettings.Default.SearchPath = folder;
        host.Main.SearchFolder.Execute(null);
        var view = await host.WaitForPageAsync<SearchFolderView>();
        return (view, (FolderSearchModel)view.Get<Grid>("root").DataContext!);
    }

    private static string[] Describe(FolderSearchModel model) => [.. model.Results.Select(item => $"{item.FileName}: {item.Begin}[{item.Match}]{item.End} | {item.Location}")];

    [AvaloniaTest]
    public async Task Text_IsFoundInSubfolders()
    {
        using var host = await AppHost.StartAsync();
        var (view, model) = await OpenAsync(host, CreateFolder());
        Assert.That(view.Get<TextBox>("query").IsFocused, Is.True, "The user can type at once");

        host.Window.KeyTextInput("ВОПРОС 1-1-1");
        Assert.That(model.IsSearching, Is.True);
        await host.WaitAsync(() => !model.IsSearching);

        Assert.That(Describe(model), Is.EqualTo(new[]
        {
            "а.siq: [Вопрос 1-1-1] | R1 › R1T1 › 100 · текст",
            "б.siq: [Вопрос 1-1-1] | R1 › R1T1 › 100 · текст",
            "в.SIQ: [Вопрос 1-1-1] | R1 › R1T1 › 100 · текст",
        }));

        Assert.That(model.Status, Is.EqualTo("Найдено: 3 совпадения (3 пакета из 4). Не удалось прочитать файлов: 1"));
        Assert.That(model.UnreadableFiles, Does.EndWith("сломанный.siq"));

        view.FindDescendant<CheckBox>()!.IsChecked = false;
        await host.WaitAsync(() => model.IsSearching);
        await host.WaitAsync(() => !model.IsSearching);
        Assert.That(model.Results.Select(item => item.FileName), Is.EqualTo(new[] { "а.siq", "б.siq" }));
        Assert.That(host.Messages, Is.Empty);
    }

    [AvaloniaTest]
    public async Task QuickTyping_ShowsOnlyLastResult()
    {
        using var host = await AppHost.StartAsync();
        var (view, model) = await OpenAsync(host, CreateFolder());

        foreach (var letter in "R2T1Q2")
        {
            host.Window.KeyTextInput(letter.ToString());
            await Task.Delay(20);
        }

        view.Get<TextBox>("folderBox").Text = AppSettings.Default.SearchPath + Path.DirectorySeparatorChar;
        await host.WaitAsync(() => !model.IsSearching);

        Assert.That(Describe(model), Is.EqualTo(new[]
        {
            "б.siq: [R2T1Q2] | R2 › R2T1 › 400 · правильный ответ",
            "в.SIQ: [R2T1Q2] | R2 › R2T1 › 400 · правильный ответ",
        }));

        Assert.That(host.Messages, Is.Empty, "Interrupted searches must not show errors");
    }

    [AvaloniaTest]
    public async Task Hints_ExplainWhatToDo()
    {
        using var host = await AppHost.StartAsync();
        var (view, model) = await OpenAsync(host, "");
        Assert.That(model.Status, Is.EqualTo("Выберите папку с пакетами"));

        model.FolderPath = Path.Combine(TestEnvironment.CreateFolder(), "missing");
        Assert.That(model.Status, Is.EqualTo("Папка не найдена"));

        model.FolderPath = TestEnvironment.CreateFolder();
        host.Type(view.Get<TextBox>("query"), "x");
        await host.WaitAsync(() => !model.IsSearching);
        Assert.That(model.Status, Is.EqualTo("В этой папке нет пакетов (*.siq)"));

        model.FolderPath = Path.GetDirectoryName(TestPackages.CreateSimple())!;
        await host.WaitAsync(() => !model.IsSearching);
        Assert.That(model.Status, Is.EqualTo("Ничего не найдено. Просмотрено: 1 пакет"));
    }

    [AvaloniaTest]
    public async Task Stop_KeepsFoundTexts()
    {
        using var host = await AppHost.StartAsync();
        var folder = TestEnvironment.CreateFolder();
        var package = TestPackages.CreateSimple();
        var bigPackage = TestPackages.CreateSimple(10, 30, 60); // The search must not finish before it is stopped

        for (var i = 0; i < 40; i++)
        {
            File.Copy(i < 10 ? package : bigPackage, Path.Combine(folder, $"{i:000}.siq"));
        }

        var (view, model) = await OpenAsync(host, folder);
        host.Window.KeyTextInput("R1T1Q3");
        await host.WaitAsync(() => model.Results.Count > 3);

        host.Press(Key.Escape);
        var count = model.Results.Count;
        Assert.That(model.IsSearching, Is.False);
        Assert.That(model.Status, Does.StartWith("Поиск остановлен"));

        await host.LayoutAsync(300);
        Assert.That(model.Results, Has.Count.EqualTo(count));
        Assert.That(model.Results.Select(result => result.Path).Distinct().Count(), Is.LessThan(40));
        Assert.That(view.Get<Button>("stopButton").IsVisible, Is.False);
    }

    [AvaloniaTest]
    public async Task Enter_OpensPackageAtFoundText()
    {
        using var host = await AppHost.StartAsync();
        var folder = CreateFolder();
        var (_, model) = await OpenAsync(host, folder);

        host.Window.KeyTextInput("Вопрос 2-2");
        await host.WaitAsync(() => !model.IsSearching);
        Assert.That(model.Results, Has.Count.EqualTo(3));

        // From the search field to the third result by the keyboard only
        host.Press(Key.Down);
        host.Press(Key.Down);
        host.Press(Key.Down);
        host.Press(Key.Enter);
        await host.WaitAsync(() => host.Main.ActiveDocument is { ActiveNode: QuestionViewModel });
        await host.WaitAsync(() => ((QuestionViewModel)host.Document.ActiveNode!).Model.Right[0] == "R2T2Q3");

        Assert.That(host.Document.Path, Is.EqualTo(Path.Combine(folder, "б.siq")));
        Assert.That(host.Document.SearchText, Is.EqualTo("Вопрос 2-2"));
        Assert.That(host.Document.SearchResults!.Index, Is.EqualTo(2), "The next match is searched from the opened one");
        Assert.That(host.Main.Settings.History.Files[0], Is.EqualTo(host.Document.Path));
    }
}
