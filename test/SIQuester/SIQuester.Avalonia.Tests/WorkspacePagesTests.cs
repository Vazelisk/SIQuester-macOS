using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Look of the pages opened in tabs.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class WorkspacePagesTests
{
    private const int NarrowWidth = 760;

    [AvaloniaTest]
    [TestCase(ThemeOption.Light, 1400)]
    [TestCase(ThemeOption.Dark, 1400)]
    [TestCase(ThemeOption.DarkGray, NarrowWidth)]
    [TestCase(ThemeOption.Light, NarrowWidth)]
    public async Task NewPage(ThemeOption theme, int width)
    {
        using var host = await StartAsync(theme, width);
        host.Main.New.Execute(null);
        await CheckPageAsync<NewView>(host, "new", theme, width);
    }

    [AvaloniaTest]
    [TestCase(ThemeOption.Light, 1400)]
    [TestCase(ThemeOption.Dark, 1400)]
    [TestCase(ThemeOption.DarkGray, NarrowWidth)]
    [TestCase(ThemeOption.Light, NarrowWidth)]
    public async Task SettingsPage(ThemeOption theme, int width)
    {
        using var host = await StartAsync(theme, width);
        AppSettings.Default.UseGPT = true;
        host.Main.SetSettings.Execute(null);
        var view = await CheckPageAsync<SettingsView>(host, "settings", theme, width);
        await ScrollToEndAsync(host, view, $"page-settings-end-{theme}-{width}");
    }

    [AvaloniaTest]
    [TestCase(ThemeOption.Light, 1400)]
    [TestCase(ThemeOption.Dark, 1400)]
    [TestCase(ThemeOption.DarkGray, NarrowWidth)]
    [TestCase(ThemeOption.Light, NarrowWidth)]
    public async Task AboutPage(ThemeOption theme, int width)
    {
        using var host = await StartAsync(theme, width);
        host.Main.About.Execute(null);
        var view = await CheckPageAsync<AboutView>(host, "about", theme, width);
        view.FindDescendant<Expander>()!.IsExpanded = true;
        await host.ScreenshotAsync($"page-about-licence-{theme}-{width}");
        PageLayout.AssertNothingIsCut(view);
    }

    [AvaloniaTest]
    [TestCase(ThemeOption.Light, 1400)]
    [TestCase(ThemeOption.Dark, NarrowWidth)]
    public async Task LoaderPage(ThemeOption theme, int width)
    {
        using var host = await StartAsync(theme, width);

        // The package is never loaded, so the progress stays visible
        var folder = Path.Combine(TestEnvironment.CreateFolder(), "Очень длинное имя папки с пакетами вопросов для разных игр и турниров", "Вложенная папка с фильмами");
        var loader = new DocumentLoaderViewModel(Path.Combine(folder, "Угадай место по кадрам. Выпуск 1.siq"));
        host.Main.DocList.Add(loader);
        _ = loader.LoadAsync(token => Task.Delay(Timeout.Infinite, token).ContinueWith<QDocument>(_ => throw new OperationCanceledException(), TaskScheduler.Default));
        await CheckPageAsync<DocumentLoaderView>(host, "loader", theme, width);

        host.Main.Open.Execute(loader.Title);
        await host.WaitAsync(() => host.Messages.Count > 0);
        await host.LayoutAsync();
        await host.ScreenshotAsync($"page-loader-error-{theme}-{width}");
    }

    [AvaloniaTest]
    [TestCase(ThemeOption.Light, 1400)]
    [TestCase(ThemeOption.Dark, 1400)]
    [TestCase(ThemeOption.DarkGray, NarrowWidth)]
    [TestCase(ThemeOption.Light, NarrowWidth)]
    public async Task SearchPage(ThemeOption theme, int width)
    {
        using var host = await StartAsync(theme, width);
        AppSettings.Default.SearchPath = Path.GetDirectoryName(TestEnvironment.CopyPackage(TestEnvironment.DemoPackage, "Угадай место по кадрам. Выпуск 1.siq"))!;
        host.Main.SearchFolder.Execute(null);
        await host.WaitForPageAsync<SearchFolderView>();
        host.Window.KeyTextInput("вопрос");
        var list = host.Window.FindDescendant<SearchFolderView>()!.Get<ListBox>("results");
        await host.WaitAsync(() => list.ItemCount > 0);
        list.SelectedIndex = 1;
        await CheckPageAsync<SearchFolderView>(host, "search", theme, width);
    }

    private static async Task ScrollToEndAsync(AppHost host, Control view, string screenshot)
    {
        view.FindDescendant<ScrollViewer>()!.ScrollToEnd();
        await host.ScreenshotAsync(screenshot);
    }

    private static async Task<AppHost> StartAsync(ThemeOption theme, int width)
    {
        var host = await AppHost.StartAsync(width: width);
        AppSettings.Default.Theme = theme;
        return host;
    }

    /// <summary>
    /// Waits for the page, saves its screenshot and checks that nothing is cut off horizontally.
    /// </summary>
    private static async Task<TView> CheckPageAsync<TView>(AppHost host, string name, ThemeOption theme, int width) where TView : Control
    {
        await host.WaitAsync(() => host.Window.FindDescendant<TView>() != null);
        await host.ScreenshotAsync($"page-{name}-{theme}-{width}");

        var view = host.Window.FindDescendant<TView>()!;
        PageLayout.AssertNothingIsCut(view);
        return view;
    }
}
