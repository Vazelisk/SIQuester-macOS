using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using NUnit.Framework;
using SIPackages;
using SIQuester.Mac.Tests.Helpers;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Checks real packages from the folder set by the SIQ_SAMPLES environment variable. Only copies are changed.
/// </summary>
internal sealed class RealPackageTests
{
    private static IEnumerable<string> Packages => Environment.GetEnvironmentVariable("SIQ_SAMPLES") is { Length: > 0 } folder
        ? Directory.GetFiles(folder, "*.siq").Order()
        : [TestEnvironment.DemoPackage];

    /// <summary>
    /// Gets hashes of media files by their unescaped names.
    /// </summary>
    private static Dictionary<string, string> GetMedia(string path)
    {
        using var archive = ZipFile.OpenRead(path);

        return archive.Entries
            .Where(entry => entry.FullName.Contains('/') && entry.Name.Length > 0)
            .ToDictionary(entry => Uri.UnescapeDataString(entry.FullName), entry =>
            {
                using var stream = entry.Open();
                return Convert.ToHexString(SHA256.HashData(stream));
            });
    }

    private static XElement GetContent(string path)
    {
        using var document = SIDocument.Load(File.OpenRead(path));
        using var stream = new MemoryStream();
        document.SaveXml(stream);
        stream.Position = 0;

        return XElement.Load(stream);
    }

    /// <summary>
    /// Processes interface events until the task is finished and returns the longest time when the interface did not respond.
    /// </summary>
    private static async Task<TimeSpan> MeasureLongestPauseAsync(Task task)
    {
        var longest = TimeSpan.Zero;
        var watch = Stopwatch.StartNew();

        while (!task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(1);

            longest = watch.Elapsed > longest ? watch.Elapsed : longest;
            watch.Restart();
        }

        await task;
        return longest;
    }

    [AvaloniaTheory]
    public async Task EditedPackage_IsSaved_WithoutLosses([ValueSource(nameof(Packages))] string package)
    {
        var path = TestEnvironment.CopyPackage(package);
        var (originalContent, originalMedia) = (GetContent(path), GetMedia(path));

        using var host = await AppHost.StartAsync(path);
        var document = host.Document;

        document.Package.Rounds[0].Model.Name += " (изменён)";
        Assert.That(document.Changed, Is.True);

        var watch = Stopwatch.StartNew();
        var pause = await MeasureLongestPauseAsync(document.Save.ExecuteAsync(null));
        TestContext.Out.WriteLine($"Saving: {watch.ElapsedMilliseconds} ms, the longest pause of the interface: {pause.TotalMilliseconds:F0} ms");

        Assert.That(document.Changed, Is.False);

        // Everything except the changed name must be the same
        var content = GetContent(path);
        var name = content.Descendants().First(element => element.Name.LocalName == "round").Attribute("name")!;
        name.Value = name.Value.Replace(" (изменён)", "");

        content.Elements().Where(element => element.Name.LocalName == "files").Remove();
        originalContent.Elements().Where(element => element.Name.LocalName == "files").Remove();

        Assert.Multiple(() =>
        {
            Assert.That(content.ToString(), Is.EqualTo(originalContent.ToString()));
            Assert.That(GetMedia(path), Is.EquivalentTo(originalMedia));
        });

        TestEnvironment.Export(path, Path.GetFileName(package));
    }
}
