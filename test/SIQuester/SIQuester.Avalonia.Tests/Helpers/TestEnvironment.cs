using NUnit.Framework;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Provides isolated folders for tests.
/// </summary>
internal static class TestEnvironment
{
    private static readonly Lazy<string> Root = new(() =>
    {
        var folder = Path.Combine(Path.GetTempPath(), "siquester-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        };

        return folder;
    });

    /// <summary>
    /// Application data folder.
    /// </summary>
    public static string DataFolder { get; } = Path.Combine(Root.Value, "data");

    /// <summary>
    /// Folder for files created by tests.
    /// </summary>
    public static string CreateFolder()
    {
        var folder = Path.Combine(Root.Value, "work", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>
    /// Demo package of the original project: contains questions of all types.
    /// </summary>
    public static string DemoPackage => Path.Combine(AppContext.BaseDirectory, "Templates", "SIGameTestNew.siq");

    /// <summary>
    /// Folder with large real packages. It is set by the SIQ_SAMPLES environment variable, without it such tests are skipped.
    /// </summary>
    public static string SampleFolder => Environment.GetEnvironmentVariable("SIQ_SAMPLES") ?? "";

    /// <summary>
    /// Copies a package to a work folder, so tests never touch the source file.
    /// </summary>
    public static string CopyPackage(string source, string? name = null)
    {
        var target = Path.Combine(CreateFolder(), name ?? Path.GetFileName(source));
        File.Copy(source, target);
        return target;
    }

    /// <summary>
    /// Copies a package to the folder set by the SIQ_OUT environment variable: results of tests can be checked with the original applications.
    /// </summary>
    public static void Export(string package, string? name = null)
    {
        if (Environment.GetEnvironmentVariable("SIQ_OUT") is not { Length: > 0 } folder)
        {
            return;
        }

        Directory.CreateDirectory(folder);
        using var source = new FileStream(package, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var target = File.Create(Path.Combine(folder, name ?? Path.GetFileName(package)));
        source.CopyTo(target);
    }

    /// <summary>
    /// Saves a package left opened by a test to the same folder. In this way every package which appears in tests can be played by the original engine.
    /// </summary>
    public static void Export(QDocument document)
    {
        const int maxFileCount = 300; // Large packages are exported by their own tests

        if (Environment.GetEnvironmentVariable("SIQ_OUT") is not { Length: > 0 } folder || document.Images.Files.Count > maxFileCount)
        {
            return;
        }

        var test = TestContext.CurrentContext.Test;
        var name = string.Concat($"{test.ClassName?.Split('.').Last()} {test.Name}".Select(letter => char.IsLetterOrDigit(letter) || letter is ' ' or '-' or '_' ? letter : '_'));
        var path = Path.Combine(folder, $"{name[..Math.Min(name.Length, 90)]} {Guid.NewGuid().ToString("N")[..6]}.siq");
        Directory.CreateDirectory(folder);

        try
        {
            SyncRunner.Run(async () => await document.SaveAsInternalAsync(path));
        }
        catch (Exception exc)
        {
            File.WriteAllText(path + ".error.txt", exc.ToString());
        }
    }

    /// <summary>
    /// Milliseconds added to every drawing of the interface. The SIQ_SLOW variable imitates a slow computer: it helps to find tests which depend on the speed.
    /// </summary>
    public static int SlowPause { get; } = int.TryParse(Environment.GetEnvironmentVariable("SIQ_SLOW"), out var pause) ? pause : 0;

    /// <summary>
    /// Limits of time are multiplied by this number: computers of GitHub are several times slower than usual ones.
    /// </summary>
    public static int TimeFactor { get; } = Environment.GetEnvironmentVariable("CI") is { Length: > 0 } || SlowPause > 0 ? 4 : 1;

    /// <summary>
    /// Folder for screenshots or null when they are not required. Set by the SIQ_SHOTS environment variable.
    /// </summary>
    public static string? ScreenshotFolder => Environment.GetEnvironmentVariable("SIQ_SHOTS");
}
