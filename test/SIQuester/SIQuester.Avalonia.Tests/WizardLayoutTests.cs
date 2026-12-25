using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Tools.Wizards.Views;
using SIQuester.Model;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Pages of wizards in windows of different sizes: nothing may be cut off or overlap.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class WizardLayoutTests
{
    private const string Table =
        "Раунд\tТема\tЦена\tТип\tВопрос\tВариант A\tВариант B\tВариант C\tОтвет\tКартинка\tДлительность\tКомментарий\n" +
        "1-й раунд\tСтолицы и города Европы\t100\tС секретом и стоимостью, объявляемой до передачи\tСтолица Франции\tЛондон\tПариж\tРим\tПариж\t\t\tПодойдёт и ответ «Лютеция»: так город назывался в древности\n" +
        "\t\t200\tСо ставкой\tЭтот город был столицей России с 1712 года, а после переезда правительства в Москву уступил ей это звание\t\t\t\tСанкт-Петербург; Петербург; Ленинград\t\t\tНе Москва\n" +
        "\tКино\t100\t\tНазовите фильм\t\t\t\tТитаник\tfilm01_1.jpg; film01_2.jpg\t5\t\n" +
        "\t\tсто\t\tНазовите фильм\t\t\t\t\tfilm99.jpg\t\t\n" +
        "Финал\tЛитература\t\t\tАвтор «Войны и мира»\t\t\t\tЛев Толстой\t\t\t\n";

    private static readonly object[] Windows =
    [
        new object[] { 1400, 860, ThemeOption.Light },
        new object[] { 1100, 700, ThemeOption.Dark },
        new object[] { 760, 600, ThemeOption.DarkGray },
        new object[] { 760, 600, ThemeOption.Light },
    ];

    /// <summary>
    /// Checks the whole page: options are scrolled from the beginning to the end.
    /// </summary>
    private static async Task CheckAsync(AppHost host, Control page, string name)
    {
        var options = page.Get<ScrollViewer>("options");

        for (var part = 1; ; part++)
        {
            await host.ScreenshotAsync($"{name}-{part}");
            PageLayout.AssertNothingIsCut(page);

            if (options.Offset.Y + options.Viewport.Height >= options.Extent.Height - 1)
            {
                return;
            }

            options.Offset = new Vector(0, options.Offset.Y + options.Viewport.Height - 40);
        }
    }

    [AvaloniaTest]
    [TestCaseSource(nameof(Windows))]
    public async Task MediaPage_FitsWindow(int width, int height, ThemeOption theme)
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(2), width, height);
        AppSettings.Default.Theme = theme;
        PackageWizards.OpenMediaFolderWizard();
        await host.WaitAsync(() => host.Window.FindDescendant<MediaFolderWizardView>(view => view.IsEffectivelyVisible) != null);
        var page = host.Window.FindDescendant<MediaFolderWizardView>()!;
        var viewModel = (MediaFolderWizardViewModel)page.DataContext!;
        await host.ScreenshotAsync($"page-media-{width}-{theme}-empty");
        PageLayout.AssertNothingIsCut(page);

        var names = Enumerable.Range(1, 9).SelectMany(film => Enumerable.Range(1, 6).Select(frame => $"film{film:00}_{frame}.jpg")).Except(["film03_4.jpg"]);
        await viewModel.LoadAsync([TestPictures.CreateFolder(names)]);
        viewModel.Answers.SetList("РИО / RIO\nФонтан / The Fountain\nЧеловек из стали (2013) / Человек из стали / Man of Steel\nГарри Поттер и узник Азкабана / Harry Potter and the Prisoner of Azkaban\nРататуй\nОлдбой / Oldboy\nВверх / Up");
        (viewModel.Display.QuestionText, viewModel.Display.AnswerPicture) = ("Назовите фильм", nameof(AnswerPicture.LastFrame));
        viewModel.Pictures.IsEnabled = true;
        viewModel.UpdateNow();
        viewModel.Preview.SelectNextFrame(1);
        viewModel.MoveForward.Execute(null);
        viewModel.ExcludeFile.Execute(null);
        viewModel.Preview.SelectNextFrame(1);

        await CheckAsync(host, page, $"page-media-{width}-{theme}");
    }

    [AvaloniaTest]
    [TestCaseSource(nameof(Windows))]
    public async Task TablePage_FitsWindow(int width, int height, ThemeOption theme)
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync(TestPackages.CreateSimple(2), width, height);
        AppSettings.Default.Theme = theme;
        PackageWizards.OpenTableImport();
        await host.WaitAsync(() => host.Window.FindDescendant<TableImportView>(view => view.IsEffectivelyVisible) != null);
        var page = host.Window.FindDescendant<TableImportView>()!;
        var viewModel = (TableImportViewModel)page.DataContext!;
        await host.ScreenshotAsync($"page-table-{width}-{theme}-empty");
        PageLayout.AssertNothingIsCut(page);

        viewModel.LoadText(Table);
        await viewModel.LoadMediaAsync(TestPictures.CreateFolder(["film01_1.jpg", "film01_2.jpg"]), false);
        viewModel.Target.Selected = viewModel.Target.Options[^1];
        await CheckAsync(host, page, $"page-table-{width}-{theme}");
    }
}
