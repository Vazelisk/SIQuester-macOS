using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using NUnit.Framework;
using SIQuester.Mac.Services.Export;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Views.Dialogs;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.Text;
using Utils;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Page with the text of a package: formats, search, saving and printing.
/// </summary>
internal sealed class ExportPageTests
{
    [AvaloniaTest]
    public async Task Text_IsShown_InBothFormats()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var view = await host.OpenAsync<ExportView>(host.Document.ExportDinabank);

        Assert.That(view.formatBox.SelectedItem, Is.EqualTo("Динабанк"));
        Assert.That(view.documentText.Text, Does.StartWith("Тестовый пакет SIGame\nАвтор: Vladimir Khil."));
        await host.ScreenshotAsync("export-light");

        view.formatBox.SelectedIndex = 1;
        Assert.That(((ExportViewModel)host.Document.Dialog!).Format, Is.EqualTo(ExportFormats.Db));
        Assert.That(view.documentText.Text, Does.StartWith("Чемпионат:\nТестовый пакет SIGame."));

        AppSettings.Default.Theme = ThemeOption.Dark;
        await host.ScreenshotAsync("export-dark");
        AppSettings.Default.Theme = ThemeOption.Light;

        await host.User.PressAsync(Key.Escape);
        Assert.That(host.Document.Dialog, Is.Null);
    }

    [AvaloniaTest]
    public async Task Details_AreAdded_InBothFormats()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var view = await host.OpenAsync<ExportView>(host.Document.ExportDinabank);
        Assert.That(view.documentText.Text, Does.Not.Contain("[Изображение: "));
        Assert.That(view.filesText.Text, Does.StartWith("Картинки, аудио и видео (11 файлов, 2,"));

        await host.User.ClickAsync(view.detailsBox);
        Assert.That(view.documentText.Text, Does.Contain("[Изображение: "));
        view.formatBox.SelectedIndex = 1;
        Assert.That(view.documentText.Text, Does.StartWith("Чемпионат:").And.Contain("[Изображение: "));

        // The choice is remembered
        await host.User.PressAsync(Key.Escape);
        view = await host.OpenAsync<ExportView>(host.Document.ExportDinabank);
        Assert.That(view.detailsBox.IsChecked, Is.True);
        Assert.That(view.documentText.Text, Does.StartWith("Тестовый пакет SIGame").And.Contain("[Изображение: "));

        await host.User.ClickAsync(view.detailsBox);
        Assert.That(view.documentText.Text, Does.Not.Contain("[Изображение: "));
    }

    [AvaloniaTest]
    public async Task Saving_ShowsProgress_AndClosesTheDialog()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var view = await host.OpenAsync<ExportView>(host.Document.ExportDinabank);
        var folder = TestEnvironment.CreateFolder();

        // The format is selected in a modal dialog: the click returns when it is closed. The user has changed his mind
        var isClosed = false;

        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Normal, (sender, _) =>
        {
            if (host.User.Window is ExportOptionsDialog dialog)
            {
                ((DispatcherTimer)sender!).Stop();
                isClosed = true;
                dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            }
        });

        timer.Start();
        await host.User.ClickAsync(view.saveButton);
        Assert.That(isClosed, Is.True);
        Assert.That(view.IsEffectivelyEnabled, Is.True);

        // An error is reported and the export can be repeated
        PackageExporter.TargetSelector = _ => new ExportTarget(Path.Combine(folder, "нет такой папки", "Экспорт.txt"), 1, Encoding.UTF8, false);
        await host.User.ClickAsync(view.saveButton);
        await host.App.WaitAsync(() => host.App.Messages.Count == 1);
        Assert.That(host.Document.Dialog, Is.Not.Null);
        Assert.That(view.IsEffectivelyEnabled, Is.True);

        PackageExporter.TargetSelector = document => new ExportTarget(Path.Combine(folder, $"{document.FileName}.docx"), 3, Encoding.UTF8, true);

        // A small package can be saved before the click returns, so the state is recorded
        var states = new List<(bool isViewEnabled, bool isDocumentBusy)>();

        view.progressPanel.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.IsVisibleProperty && view.progressPanel.IsVisible)
            {
                states.Add((view.IsEffectivelyEnabled, host.Document.IsProgress));
            }
        };

        await host.User.ClickAsync(view.saveButton);
        await host.App.WaitAsync(() => host.Document.Dialog == null);
        Assert.That(states, Is.EqualTo(new[] { (false, true) }));
        Assert.That(host.Document.IsProgress, Is.False);
        Assert.That(host.OpenedAddress, Is.EqualTo(Path.Combine(folder, "SIGameTestNew.docx")));
        Assert.That(File.Exists(host.OpenedAddress), Is.True);
        Assert.That(Directory.GetFiles(Path.Combine(folder, "SIGameTestNew_Media")), Has.Length.EqualTo(11));
    }

    [AvaloniaTest]
    public async Task Text_IsFound()
    {
        using var host = await DialogHost.StartWithDemoAsync();
        var view = await host.OpenAsync<ExportView>(host.Document.ExportDinabank);

        host.App.Window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.None, null);
        Assert.That(view.searchBox.IsFocused, Is.True);

        await host.User.TypeAsync("вопрос финала");
        Assert.That(view.matchText.Text, Is.EqualTo("1 из 3"));
        Assert.That(view.documentText.SelectedText, Is.EqualTo("Вопрос финала"));
        Assert.That(view.scroll.Offset.Y, Is.GreaterThan(1000), "The match must be visible");

        await host.User.PressAsync(Key.Enter);
        await host.User.PressAsync(Key.Enter);
        await host.User.PressAsync(Key.Enter);
        Assert.That(view.matchText.Text, Is.EqualTo("1 из 3"));
        await host.User.PressAsync(Key.Enter, shift: true);
        Assert.That(view.matchText.Text, Is.EqualTo("3 из 3"));

        view.searchBox.Text = "такого текста нет";
        await host.App.LayoutAsync();
        Assert.That(view.matchText.Text, Is.EqualTo("не найдено"));
        Assert.That(view.nextMatchButton.IsEnabled, Is.False);

        await host.User.PressAsync(Key.Escape);
        Assert.That(view.searchBox.Text, Is.Empty, "The first Esc clears the search");
        Assert.That(host.Document.Dialog, Is.Not.Null);

        var size = view.documentText.FontSize;
        await host.User.ClickAsync(view.largerButton);
        Assert.That(view.documentText.FontSize, Is.GreaterThan(size));
    }

    [AvaloniaTest]
    public async Task Printing_OpensPdf_AndKeepsTheDialog()
    {
        using var host = await DialogHost.StartAsync(TestPackages.CreateSimple());
        host.Document.Package.Model.Name = "Кино: 1/2";
        var view = await host.OpenAsync<ExportView>(host.Document.ExportDinabank);

        await host.User.ClickAsync(view.printButton);

        Assert.That(Path.GetFileName(host.OpenedAddress), Is.EqualTo("Кино_ 1_2.pdf"));
        Assert.That(PdfText.GetPages(host.OpenedAddress!).Single(), Does.Contain("Вопрос 1-1-1"));
        Assert.That(host.Document.Dialog, Is.Not.Null);

        // Problems are reported
        Browser.Opener = _ => throw new InvalidOperationException("Нет программы");
        await host.User.ClickAsync(view.printButton);
        Assert.That(host.App.Messages.Single(), Does.Contain("Нет программы"));
    }
}
