using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tests.Helpers;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.ViewModel;
using SkiaSharp;
using System.IO.Compression;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Optimization of single files.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class ImageOptimizerTests
{
    private static ImageResult Optimize(string name, byte[] data, ImageOptimizerOptions? options = null) =>
        ImageOptimizer.Optimize(TestImages.Save(name, data), options ?? new ImageOptimizerOptions(), TestEnvironment.CreateFolder());

    private static (SKSizeI Size, SKColor Corner, SKEncodedImageFormat Format) Read(string path)
    {
        using var codec = SKCodec.Create(path);
        using var bitmap = SKBitmap.Decode(codec);
        return (bitmap.Info.Size, bitmap.GetPixel(bitmap.Width / 8, bitmap.Height / 8), codec.EncodedFormat);
    }

    [Test]
    public void LargePhoto_IsReduced_WithTheSameProportions()
    {
        var data = TestImages.Create(3000, 1500, SKEncodedImageFormat.Jpeg);
        var result = Optimize("photo.JPG", data);

        Assert.That(result.Status, Is.EqualTo(ImageResultStatus.Reduced));
        Assert.That((result.Size, result.NewSize), Is.EqualTo((new SKSizeI(3000, 1500), new SKSizeI(1920, 960))));
        Assert.That(result.NewLength, Is.LessThan(data.Length).And.EqualTo(new FileInfo(result.NewPath!).Length));
        Assert.That(result.IsConverted, Is.False);

        var (size, corner, format) = Read(result.NewPath!);
        Assert.That((size, format), Is.EqualTo((new SKSizeI(1920, 960), SKEncodedImageFormat.Jpeg)));
        Assert.That(corner.Red, Is.GreaterThan(200));
    }

    [Test]
    public void SmallPhoto_IsNotEnlarged()
    {
        var result = Optimize("photo.jpg", TestImages.Create(400, 300, SKEncodedImageFormat.Jpeg, 60));

        Assert.That(result.Status, Is.EqualTo(ImageResultStatus.NotSmaller));
        Assert.That(result.NewSize, Is.EqualTo(new SKSizeI(400, 300)));
        Assert.That(result.NewPath, Is.Null, "A file which would grow must be left as is");
    }

    [Test]
    public void Orientation_IsApplied()
    {
        // The photo is stored rotated: the top of the picture is on the left side of the file
        var data = TestImages.SetOrientation(TestImages.Create(2400, 1600, SKEncodedImageFormat.Jpeg), 6);
        var result = Optimize("phone.jpg", data, new ImageOptimizerOptions(1200));

        Assert.That((result.Size, result.NewSize), Is.EqualTo((new SKSizeI(1600, 2400), new SKSizeI(800, 1200))));

        using var codec = SKCodec.Create(result.NewPath);
        using var bitmap = SKBitmap.Decode(codec);
        Assert.That(codec.EncodedOrigin, Is.EqualTo(SKEncodedOrigin.TopLeft));
        Assert.That(bitmap.GetPixel(700, 100).Red, Is.GreaterThan(200), "After the turn the red corner is on the right");
        Assert.That(bitmap.GetPixel(100, 100).Red, Is.LessThan(120));
    }

    [Test]
    [TestCase(SKEncodedImageFormat.Png, "picture.png")]
    [TestCase(SKEncodedImageFormat.Webp, "picture.webp")]
    public void OpaquePicture_IsConvertedToJpeg(SKEncodedImageFormat format, string name)
    {
        var data = TestImages.Create(1000, 800, format);

        var result = Optimize(name, data);
        Assert.That((result.Status, result.IsConverted), Is.EqualTo((ImageResultStatus.Reduced, true)));
        Assert.That(Read(result.NewPath!).Format, Is.EqualTo(SKEncodedImageFormat.Jpeg));
        Assert.That(Path.GetExtension(result.NewPath), Is.EqualTo(".jpg"));

        var kept = Optimize(name, data, new ImageOptimizerOptions(500, 85, false));
        Assert.That((kept.Status, kept.IsConverted), Is.EqualTo((ImageResultStatus.Reduced, false)));
        Assert.That(Read(kept.NewPath!).Format, Is.EqualTo(format));
    }

    [Test]
    public void TransparentPicture_KeepsTransparency()
    {
        var result = Optimize("logo.png", TestImages.Create(1000, 800, SKEncodedImageFormat.Png, isTransparent: true), new ImageOptimizerOptions(500));

        Assert.That((result.Status, result.IsConverted), Is.EqualTo((ImageResultStatus.Reduced, false)));

        using var bitmap = SKBitmap.Decode(result.NewPath);
        Assert.That(bitmap.GetPixel(10, 390).Alpha, Is.Zero);
        Assert.That(bitmap.GetPixel(10, 10).Alpha, Is.EqualTo(255));
    }

    [Test]
    public void UnsupportedFiles_AreSkipped()
    {
        // The smallest GIF: a single transparent pixel
        var gif = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");

        Assert.That(Optimize("1.gif", gif).Status, Is.EqualTo(ImageResultStatus.Animation));
        Assert.That(Optimize("1.avif", [0, 0, 0, 32, 1, 2, 3]).Status, Is.EqualTo(ImageResultStatus.NotSupported));
        Assert.That(Optimize("1.jpg", []).Status, Is.EqualTo(ImageResultStatus.NotSupported));
    }
}

/// <summary>
/// Optimization of the document media without the window.
/// </summary>
[SetUICulture("ru-RU")]
internal sealed class MediaOptimizerTests
{
    private static readonly byte[] Photo = TestImages.Create(1200, 800, SKEncodedImageFormat.Jpeg);
    private static readonly byte[] Picture = TestImages.Create(600, 400, SKEncodedImageFormat.Png);

    private static async Task<AppHost> StartAsync(params (string Name, byte[] Data)[] files)
    {
        var package = await TestImages.CreatePackageAsync(files);
        return await AppHost.StartAsync(package);
    }

    private static string[] GetNames(QDocument document) => [.. document.Images.Files.Select(file => file.Name).Order(StringComparer.Ordinal)];

    private static string[] GetReferences(QDocument document) =>
        [.. document.Package.Rounds[0].Themes[0].Questions.Select(question => question.Model.GetContent().First().Value)];

    private static async Task<List<(MediaFile File, ImageResult Result)>> AnalyzeAsync(QDocument document, ImageOptimizerOptions options)
    {
        var files = await MediaFile.LoadAsync(document);
        var results = new List<(MediaFile File, ImageResult Result)>();

        await ImageOptimizer.OptimizeAsync(
            files.Where(file => file.Category == CollectionNames.ImagesStorageName),
            options,
            TestEnvironment.CreateFolder(),
            (file, result) =>
            {
                lock (results)
                {
                    results.Add((file, result));
                }
            },
            default);

        return [.. results.Where(item => item.Result.Status == ImageResultStatus.Reduced).OrderBy(item => item.File.Name, StringComparer.Ordinal)];
    }

    [AvaloniaTest]
    public async Task Images_AreReplaced_TogetherWithReferences()
    {
        using var host = await StartAsync(("photo.jpg", Photo), ("picture.png", Picture), ("picture.jpg", TestPackages.Picture));
        var document = host.Document;
        document.Package.Model.Logo = "@picture.png";
        var before = PackageAssert.GetXml(document);

        var results = await AnalyzeAsync(document, new ImageOptimizerOptions(300, 80));
        Assert.That(results.Select(item => item.File.Name), Is.EqualTo(new[] { "photo.jpg", "picture.png" }));

        MediaEditor.Optimize(document, results, [], []);

        // "picture.jpg" already exists, so the converted file gets a unique name
        Assert.That(GetNames(document), Is.EqualTo(new[] { "photo.jpg", "picture.jpg", "picture_0.jpg" }));
        Assert.That(GetReferences(document), Is.EqualTo(new[] { "photo.jpg", "picture_0.jpg", "picture.jpg" }));
        Assert.That(document.Package.Model.Logo, Is.EqualTo("@picture_0.jpg"));

        document.OperationsManager.Undo.Execute(null);
        Assert.That(PackageAssert.GetXml(document), Is.EqualTo(before));
        Assert.That(GetNames(document), Is.EqualTo(new[] { "photo.jpg", "picture.jpg", "picture.png" }));

        document.OperationsManager.Redo.Execute(null);
        await PackageAssert.IsSavedAsync(host);

        using var archive = ZipFile.OpenRead(document.Path);
        Assert.That(
            archive.Entries.Select(entry => entry.FullName).Where(name => name != "content.xml").Order(StringComparer.Ordinal),
            Is.EqualTo(new[] { "Images/photo.jpg", "Images/picture.jpg", "Images/picture_0.jpg" }));

        Assert.That(archive.GetEntry("Images/photo.jpg")!.Length, Is.EqualTo(results[0].Result.NewLength));
    }

    [AvaloniaTest]
    public async Task UnsavedFile_IsOptimizedTwice()
    {
        using var host = await StartAsync();
        var document = host.Document;
        document.Images.AddFile(TestImages.Save("photo.jpg", Photo));

        MediaEditor.Optimize(document, await AnalyzeAsync(document, new ImageOptimizerOptions(600)), [], []);
        var results = await AnalyzeAsync(document, new ImageOptimizerOptions(200));
        MediaEditor.Optimize(document, results, [], []);

        await PackageAssert.IsSavedAsync(host);
        using var archive = ZipFile.OpenRead(document.Path);
        Assert.That(archive.Entries.Count(entry => entry.FullName == "Images/photo.jpg"), Is.EqualTo(1));
        Assert.That(archive.GetEntry("Images/photo.jpg")!.Length, Is.EqualTo(results[0].Result.NewLength));
    }

    /// <summary>
    /// Saves the document and checks sizes of all files in the package.
    /// </summary>
    private static async Task CheckSavedAsync(AppHost host, params (string Name, long Length)[] files)
    {
        await PackageAssert.IsSavedAsync(host);
        using var archive = ZipFile.OpenRead(host.Document.Path);

        Assert.That(
            archive.Entries.Where(entry => entry.FullName != "content.xml").Select(entry => (Uri.UnescapeDataString(entry.FullName), entry.Length)),
            Is.EquivalentTo(files.Select(file => ($"Images/{file.Name}", file.Length))));

        Assert.That(GetReferences(host.Document), Is.SubsetOf(files.Select(file => file.Name)), "References must point to existing files");
    }

    [AvaloniaTest]
    public async Task RenamedAndNewFiles_AreOptimized_BeforeSaving()
    {
        using var host = await StartAsync(("photo.jpg", Photo), ("picture.png", Picture));
        var document = host.Document;
        var storage = document.Images;
        storage.Files.First(file => file.Name == "photo.jpg").Model.Name = "кадр 1.jpg";
        storage.Files.First(file => file.Name == "picture.png").Model.Name = "photo.png";
        storage.AddFile(TestImages.Save("new.jpg", Photo));
        document.Package.Model.Logo = "@new.jpg";
        Assert.That(GetReferences(document), Is.EqualTo(new[] { "кадр 1.jpg", "photo.png" }));
        var before = PackageAssert.GetXml(document);

        var results = await AnalyzeAsync(document, new ImageOptimizerOptions(300, 80));
        Assert.That(results.Select(item => item.File.Name), Is.EqualTo(new[] { "new.jpg", "photo.png", "кадр 1.jpg" }));
        var (newLength, pictureLength, photoLength) = (results[0].Result.NewLength, results[1].Result.NewLength, results[2].Result.NewLength);
        MediaEditor.Optimize(document, results, [], []);

        Assert.That(GetNames(document), Is.EqualTo(new[] { "new.jpg", "photo.jpg", "кадр 1.jpg" }));
        Assert.That(GetReferences(document), Is.EqualTo(new[] { "кадр 1.jpg", "photo.jpg" }));
        PackageAssert.IsSingleStep(document, before);

        // A compressed file can be renamed too
        storage.Files.First(file => file.Name == "кадр 1.jpg").Model.Name = "кадр 2.jpg";
        await CheckSavedAsync(host, ("new.jpg", newLength), ("photo.jpg", pictureLength), ("кадр 2.jpg", photoLength));

        // Everything can be reverted after saving
        while (document.OperationsManager.Undo.CanExecute(null))
        {
            document.OperationsManager.Undo.Execute(null);
        }

        await CheckSavedAsync(host, ("photo.jpg", Photo.Length), ("picture.png", Picture.Length));

        while (document.OperationsManager.Redo.CanExecute(null))
        {
            document.OperationsManager.Redo.Execute(null);
        }

        await CheckSavedAsync(host, ("new.jpg", newLength), ("photo.jpg", pictureLength), ("кадр 2.jpg", photoLength));
    }

    [AvaloniaTest]
    public async Task ConvertedFile_DoesNotTakeNameInOtherLetterCase()
    {
        using var host = await StartAsync(("picture.png", Picture), ("PICTURE.jpg", TestPackages.Picture));
        var document = host.Document;

        MediaEditor.Optimize(document, await AnalyzeAsync(document, new ImageOptimizerOptions()), [], []);

        // Both files would have the same name after unpacking on macOS and Windows
        Assert.That(GetNames(document), Is.EqualTo(new[] { "PICTURE.jpg", "picture_0.jpg" }));
        Assert.That(GetReferences(document), Is.EqualTo(new[] { "picture_0.jpg", "PICTURE.jpg" }));
    }

    [AvaloniaTest]
    public async Task IdenticalAndUnusedFiles_AreFound_MergedAndRemoved()
    {
        using var host = await StartAsync(("a.jpg", Photo), ("b.jpg", Photo), ("c.png", Picture), ("unused.png", TestPackages.Picture));
        var document = host.Document;
        document.Package.Model.Logo = "@b.jpg";

        var files = await MediaFile.LoadAsync(document);
        Assert.That(files.Sum(file => file.Length), Is.EqualTo(2 * Photo.Length + Picture.Length + TestPackages.Picture.Length));

        var duplicates = FileComparer.FindEqual(files, file => (file.Category, file.Length), file => file.Open());
        Assert.That(duplicates.Single().Select(file => file.Name), Is.EqualTo(new[] { "a.jpg", "b.jpg" }));

        var usage = new MediaUsage(document.Document.Package);
        var unused = files.Where(file => !usage.IsUsed(file.ContentType, file.Name)).ToArray();
        Assert.That(unused.Select(file => file.Name), Is.EqualTo(new[] { "unused.png" }));

        var before = PackageAssert.GetXml(document);
        MediaEditor.Optimize(document, [], [(duplicates[0][1], duplicates[0][0])], unused);

        Assert.That(GetNames(document), Is.EqualTo(new[] { "a.jpg", "c.png" }));
        Assert.That(GetReferences(document), Is.EqualTo(new[] { "a.jpg", "a.jpg", "c.png" }));
        Assert.That(document.Package.Model.Logo, Is.EqualTo("@a.jpg"));

        PackageAssert.IsSingleStep(document, before);
        await PackageAssert.IsSavedAsync(host);

        document.OperationsManager.Undo.Execute(null);
        Assert.That(GetNames(document), Is.EqualTo(new[] { "a.jpg", "b.jpg", "c.png", "unused.png" }), "Files return even after saving");
        await PackageAssert.IsSavedAsync(host);
    }

    [AvaloniaTest]
    public async Task FilesOfScripts_AreUsed()
    {
        using var host = await StartAsync(("unused.png", Picture));
        var package = host.Document.Document.Package;
        var usage = new MediaUsage(package);
        Assert.That(usage.IsUsed(ContentTypes.Image, "unused.png"), Is.False);

        var step = new Step();
        step.Parameters["content"] = new StepParameter
        {
            Type = StepParameterTypes.Content,
            ContentValue = [new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = "unused.png" }]
        };

        var question = new Question { Price = 100, Script = new Script() };
        question.Script.Steps.Add(step);
        package.Rounds[0].Themes[0].Questions.Add(question);

        usage = new MediaUsage(package);
        Assert.That((usage.IsUsed(ContentTypes.Image, "unused.png"), usage.IsPinned(ContentTypes.Image, "unused.png")), Is.EqualTo((true, true)));
    }

    [AvaloniaTest]
    public async Task QualityControl_LimitsFileSize()
    {
        using var host = await StartAsync(("a.jpg", Photo));
        const long size = 2 * 1024 * 1024;

        Assert.That(MediaEditor.IsAllowed(host.Document, CollectionNames.ImagesStorageName, size), Is.True);
        host.Document.Package.HasQualityControl = true;
        Assert.That(MediaEditor.IsAllowed(host.Document, CollectionNames.ImagesStorageName, size), Is.False);
        Assert.That(MediaEditor.IsAllowed(host.Document, CollectionNames.AudioStorageName, size), Is.True);
    }
}
