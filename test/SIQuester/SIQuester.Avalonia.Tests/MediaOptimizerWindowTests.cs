using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.Model;
using SkiaSharp;
using System.Diagnostics;

namespace SIQuester.Mac.Tests;

/// <summary>
/// The window of the media optimizer.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class MediaOptimizerWindowTests
{
    private static async Task<(MediaOptimizerWindow Window, MediaOptimizerViewModel ViewModel)> OpenAsync(AppHost host)
    {
        var window = (MediaOptimizerWindow)await ToolWindows.OpenAsync(host, ToolKind.MediaOptimizer);
        return (window, (MediaOptimizerViewModel)window.DataContext!);
    }

    /// <summary>
    /// Gets files created by the optimizer.
    /// </summary>
    private static string[] GetTemporaryFiles()
    {
        var folder = new DirectoryInfo(Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName));
        return folder.Exists ? [.. folder.EnumerateDirectories("optimized-*").SelectMany(item => item.EnumerateFiles()).Select(file => file.FullName)] : [];
    }

    /// <summary>
    /// Totals are calculated for all images. When it was done after every image, the window with thousands of images did not respond for a long time.
    /// </summary>
    [AvaloniaTest]
    public async Task Totals_AreNotRecalculated_ForEveryImage()
    {
        const int count = 400;
        var picture = TestImages.Create(64, 48, SKEncodedImageFormat.Jpeg);
        using var host = await AppHost.StartAsync(await TestImages.CreatePackageAsync([.. Enumerable.Range(1, count).Select(index => ($"{index}.jpg", picture))]));

        PackageTools.OpenMediaOptimizer(host.Document);
        var window = host.Window.OwnedWindows.OfType<MediaOptimizerWindow>().Single();
        var viewModel = (MediaOptimizerViewModel)window.DataContext!;
        var updateCount = 0;
        viewModel.PropertyChanged += (_, e) => updateCount += e.PropertyName == nameof(MediaOptimizerViewModel.ContinueText) ? 1 : 0;

        await ToolWindows.WaitAsync(host, window);
        Assert.That(viewModel.ProcessedCount, Is.EqualTo(count));
        Assert.That(updateCount, Is.LessThan(count / 4));
    }

    [AvaloniaTest]
    public async Task Images_AreCompressed_WithSelectedOptions()
    {
        var before = GetTemporaryFiles();

        using var host = await AppHost.StartAsync(await TestImages.CreatePackageAsync(
            ("a.jpg", TestImages.Create(1000, 600, SKEncodedImageFormat.Jpeg)),
            ("b.jpg", TestImages.Create(800, 500, SKEncodedImageFormat.Jpeg, seed: 2))));

        var document = host.Document;
        var (window, viewModel) = await OpenAsync(host);
        Assert.That(viewModel.Images.Select(row => (row.Name, row.IsReduced, row.NewDimensionsText)), Is.EqualTo(new[] { ("a.jpg", true, ""), ("b.jpg", true, "") }));

        window.maxSize.Focus();
        window.maxSize.SelectAll();
        window.KeyTextInput("400");
        ToolInput.Press(window, Key.Enter);
        Assert.That((viewModel.IsBusy, viewModel.CanApply), Is.EqualTo((true, false)), "Old results do not correspond to the new option");
        await ToolWindows.WaitAsync(host, window);
        Assert.That(viewModel.Images.Select(row => row.NewDimensionsText), Is.EqualTo(new[] { "400 × 240", "400 × 250" }));

        // The second image is left as is
        ToolInput.Click(window, window.images.ContainerFromIndex(1)!.FindDescendant<CheckBox>()!);
        Assert.That(viewModel.Images[1].IsChecked, Is.False);
        ToolInput.Press(window, Key.Enter);

        using (var codec = SKCodec.Create(document.Images.Wrap("a.jpg").Uri))
        {
            Assert.That(codec.Info.Size, Is.EqualTo(new SKSizeI(400, 240)));
        }

        Assert.That(viewModel.ResultText, Does.StartWith("Готово: −").And.EndWith("Сохраните пакет, чтобы уменьшить файл"));
        await ToolWindows.WaitAsync(host, window);
        Assert.That(viewModel.Images.Select(row => row.Result), Is.All.Null, "Ready images are not compressed again");
        Assert.That((window.continueButton.IsVisible, window.continueButton.Content), Is.EqualTo((true, "Сжать ещё раз")));

        ToolInput.Click(window, window.result.undoButton);
        Assert.That(document.Images.GetLength("a.jpg"), Is.GreaterThan(100_000));
        ToolInput.Press(window, Key.Escape);
        Assert.That(GetTemporaryFiles().Except(before).Count(), Is.EqualTo(1), "Only the file which belongs to the undo history is kept");
    }

    [AvaloniaTest]
    public async Task Processing_CanBeStopped_AndContinued()
    {
        var before = GetTemporaryFiles();
        var files = Enumerable.Range(1, 10).Select(i => ($"{i:00}.jpg", TestImages.Create(600, 400, SKEncodedImageFormat.Jpeg, seed: i))).ToArray();
        using var host = await AppHost.StartAsync(await TestImages.CreatePackageAsync(files));

        PackageTools.OpenMediaOptimizer(host.Document);
        var window = host.Window.OwnedWindows.OfType<MediaOptimizerWindow>().Single();
        var viewModel = (MediaOptimizerViewModel)window.DataContext!;

        // The button is pressed as soon as three images are ready: user input is processed before the next result
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MediaOptimizerViewModel.ProcessedCount) && viewModel is { ProcessedCount: 3, TotalCount: 10 })
            {
                Dispatcher.UIThread.Post(() => window.stopButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), DispatcherPriority.Input);
            }
        };

        await host.WaitAsync(() => viewModel.ProgressText.StartsWith("Остановлено", StringComparison.Ordinal));
        await host.LayoutAsync();
        Assert.That(viewModel.ProgressText, Is.EqualTo("Остановлено: сжато 3 из 10"));
        Assert.That((viewModel.IsBusy, viewModel.CanApply, viewModel.CanContinue), Is.EqualTo((false, true, true)));
        Assert.That(viewModel.Images.Count(row => row.Result != null), Is.EqualTo(3), "Ready results can be applied");

        ToolInput.Click(window, window.continueButton);
        await ToolWindows.WaitAsync(host, window);
        Assert.That(viewModel.Images.Count(row => row.IsReduced), Is.EqualTo(10));

        // The window is closed while images are being processed
        viewModel.Quality = 50;
        await host.WaitAsync(() => viewModel.ProcessedCount > 0);
        window.Close();
        await host.WaitAsync(() => !GetTemporaryFiles().Except(before).Any());
    }

    [AvaloniaTest]
    public async Task ExtraFiles_AreShown_AndRemoved()
    {
        var photo = TestImages.Create(2400, 1600, SKEncodedImageFormat.Jpeg);

        using var host = await AppHost.StartAsync(await TestImages.CreatePackageAsync(
            ("a.jpg", photo),
            ("b.jpg", photo),
            ("c.png", TestImages.Create(800, 600, SKEncodedImageFormat.Png, seed: 3)),
            ("unused.png", TestImages.Create(400, 300, SKEncodedImageFormat.Png, seed: 4))));

        var document = host.Document;
        var (window, viewModel) = await OpenAsync(host);
        await host.ScreenshotAsync("media-images", window);

        window.tabs.SelectedIndex = 1;
        await host.ScreenshotAsync("media-duplicates", window);
        Assert.That(viewModel.Duplicates.Select(row => (row.Name, row.DetailsText, row.IsChecked)), Is.EqualTo(new[] { ("b.jpg", "вместо него — a.jpg", true) }));

        window.tabs.SelectedIndex = 2;
        await host.ScreenshotAsync("media-unused", window);
        Assert.That(viewModel.Unused.Select(row => (row.Name, row.IsChecked)), Is.EqualTo(new[] { ("unused.png", false) }), "The file could be prepared for a new question");

        // Only extra files are removed, images are left as is
        viewModel.CheckAll(viewModel.Images, false);
        ToolInput.Click(window, window.allUnusedButton);
        ToolInput.Click(window, window.applyButton);
        Assert.That(document.Images.Files.Select(file => file.Name), Is.EqualTo(new[] { "a.jpg", "c.png" }));
        await ToolWindows.WaitAsync(host, window);
        Assert.That((viewModel.DuplicatesTitle, viewModel.UnusedTitle), Is.EqualTo(("Одинаковые файлы (0)", "Неиспользуемые файлы (0)")));
        window.Close();
        await PackageAssert.IsSavedAsync(host);
    }
}

/// <summary>
/// Optimization of a real package with hundreds of photos.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class MediaOptimizerSampleTests
{
    [AvaloniaTest]
    public async Task UserPackage_IsProcessed()
    {
        using var host = await AppHost.StartAsync(ToolInput.GetSample("full.siq"));
        PackageTools.OpenMediaOptimizer(host.Document);
        var window = host.Window.OwnedWindows.OfType<MediaOptimizerWindow>().Single();
        var viewModel = (MediaOptimizerViewModel)window.DataContext!;
        await host.WaitAsync(() => viewModel.ProcessedCount > 40);
        await host.ScreenshotAsync("media-progress", window);

        var watch = Stopwatch.StartNew();
        await viewModel.WaitAsync();
        TestContext.Out.WriteLine($"{watch.ElapsedMilliseconds} ms: {viewModel.SizeText} {viewModel.GainText}");
        await host.ScreenshotAsync("media-ready", window);

        watch.Restart();
        viewModel.Apply();
        TestContext.Out.WriteLine($"Applied in {watch.ElapsedMilliseconds} ms");
        Assert.That(watch.ElapsedMilliseconds, Is.LessThan(3000));
        await viewModel.WaitAsync();
        await host.ScreenshotAsync("media-applied", window);

        window.Close();
        await PackageAssert.IsSavedAsync(host);
    }
}
