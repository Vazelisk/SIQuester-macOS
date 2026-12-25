using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIPackages;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.Wizards.Views;
using System.Diagnostics;
using System.Security.Cryptography;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Creates real packages again from their pictures and answers. Without these packages the tests are skipped.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class UserPackageWizardTests
{
    private const int FilmCount = 88;

    /// <summary>
    /// Copies a real package. The original file is never opened by the application.
    /// </summary>
    private static string CopySample(string name)
    {
        var sample = Path.Combine(TestEnvironment.SampleFolder, name);

        if (!File.Exists(sample))
        {
            Assert.Ignore("The package is not available. Set the SIQ_SAMPLES environment variable to the folder with it");
        }

        return TestEnvironment.CopyPackage(sample);
    }

    private static string GetAnswers(SIDocument document) => string.Join(
        '\n',
        document.Package.Rounds.SelectMany(round => round.Themes).SelectMany(theme => theme.Questions).Select(question => string.Join(" / ", question.Right)));

    [AvaloniaTest]
    public async Task FullPackage_IsCreatedAgain()
    {
        var sample = CopySample("full.siq");
        using var original = SIDocument.Load(File.OpenRead(sample));
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var path = await WizardScenarioTests.CreateFromFolderAsync(host, dialogs, await WizardActions.ExtractImagesAsync(sample), 6, GetAnswers(original));

        // The scenario gives one picture a wrong name and corrects its place
        static string Rename(string text) => text.Replace("film05_6.jpg", "film06_0.jpg");

        using var saved = SIDocument.Load(File.OpenRead(path));
        Assert.That(PackageComparer.Describe(saved.Package), Is.EqualTo(Rename(PackageComparer.Describe(original.Package))));
        Assert.That(saved.Images.Count(), Is.EqualTo(original.Images.Count()));

        foreach (var name in original.Images)
        {
            Assert.That(await HashAsync(saved, Rename(name)), Is.EqualTo(await HashAsync(original, name)), name);
        }

        static async Task<byte[]> HashAsync(SIDocument package, string name)
        {
            await using var stream = package.Images.GetFile(name)!.Stream;
            return await SHA256.HashDataAsync(stream);
        }
    }

    /// <summary>
    /// All answers are known, but pictures are ready only for a part of films.
    /// </summary>
    [AvaloniaTest]
    public async Task UnfinishedPackage_IsCreatedAgain()
    {
        var sample = CopySample("draft.siq");
        using var original = SIDocument.Load(File.OpenRead(sample));
        using var dialogs = new FakeWizardDialogs { ClipboardText = GetAnswers(original) };
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenMediaWizardAsync();

        await host.DropFilesAsync(view, await WizardActions.ExtractImagesAsync(sample));
        await host.WaitAsync(() => viewModel.HasFiles && !viewModel.IsBusy);
        host.PressCommand(Key.V);
        await host.WaitAsync(() => viewModel.Draft.Questions.Count() == FilmCount);
        Assert.That(viewModel.Answers.Info, Is.EqualTo("88 ответов, а файлы есть для 34. Сопоставлено по номерам"));

        host.Click(view.Get<Button>("create"));
        await host.WaitAsync(() => host.Main.ActiveDocument != null);
        Assert.That(PackageComparer.Describe(host.Document.Package.Model), Is.EqualTo(PackageComparer.Describe(original.Package)));
    }

    /// <summary>
    /// The interface must respond while 528 pictures are being shown and copied.
    /// </summary>
    [AvaloniaTest]
    public async Task ManyPictures_DoNotStopInterface()
    {
        using var dialogs = new FakeWizardDialogs();
        using var host = await AppHost.StartAsync();
        var (viewModel, view) = await host.OpenMediaWizardAsync();
        await viewModel.LoadAsync([await WizardActions.ExtractImagesAsync(CopySample("full.siq"))]);
        viewModel.Answers.SetList(WizardActions.GetAnswers(FilmCount));

        var watch = Stopwatch.StartNew();
        viewModel.UpdateNow();
        TestContext.Out.WriteLine($"Update of the preview: {watch.ElapsedMilliseconds} ms");
        Assert.That(watch.ElapsedMilliseconds, Is.LessThan(1000));

        await host.LayoutAsync();
        var picture = view.GetVisualDescendants().OfType<FrameView>().First(frame => ((FrameItem)frame.DataContext!).Name == "film01_1.jpg");
        await host.WaitAsync(() => picture.GetVisualDescendants().OfType<Image>().Any(image => image.Source != null));
        await host.ScreenshotAsync("media-real");

        viewModel.Create.Execute(null);
        var (longest, total) = (TimeSpan.Zero, Stopwatch.StartNew());
        watch.Restart();

        while (host.Main.ActiveDocument == null && total.Elapsed < TimeSpan.FromSeconds(30))
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(1);
            longest = watch.Elapsed > longest ? watch.Elapsed : longest;
            watch.Restart();
        }

        TestContext.Out.WriteLine($"Creation: {total.ElapsedMilliseconds} ms, the longest pause of the interface: {longest.TotalMilliseconds:F0} ms");
        Assert.That(host.Document.Images.Files, Has.Count.EqualTo(FilmCount * 6));
        Assert.That(longest, Is.LessThan(TimeSpan.FromSeconds(3)));
    }
}
