using SIPackages.Core;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace SIPackages.Tests;

/// <summary>
/// Checks archives created by other programs: doubled and damaged files, unusual names, wrong structure.
/// </summary>
internal sealed class ArchiveTests
{
    private const string Namespace = "https://github.com/VladimirKhil/SI/blob/master/assets/siq_5.xsd";

    /// <summary>
    /// Creates content of a package with one question which refers to a picture.
    /// </summary>
    private static byte[] CreateContent(string link, string name = "Package") => Encoding.UTF8.GetBytes(
        $"""
        <package name="{name}" version="5" xmlns="{Namespace}"><rounds><round name="Round"><themes><theme name="Theme"><questions><question price="100"><params><param name="question" type="content"><item type="image" isRef="True">{link}</item></param></params><right><answer>Answer</answer></right></question></questions></theme></themes></round></rounds></package>
        """);

    private static byte[] CreateArchive(params (string Name, byte[] Data)[] entries)
    {
        using var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            foreach (var (name, data) in entries)
            {
                using var entry = archive.CreateEntry(name, name.Contains('/') ? CompressionLevel.NoCompression : CompressionLevel.Optimal).Open();
                entry.Write(data);
            }
        }

        return stream.ToArray();
    }

    private static SIDocument Load(byte[] archive) => SIDocument.Load(new MemoryStream(archive));

    private static async Task<byte[]> WriteCopyAsync(SIDocument document, Func<SIDocument, Task>? updateMedia = null)
    {
        var stream = new MemoryStream();
        await document.WriteCopyAsync(stream, document.CreateSnapshot(), updateMedia);
        return stream.ToArray();
    }

    private static (string Name, byte[] Data)[] ReadEntries(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package));

        return [.. archive.Entries.Select(entry =>
        {
            using var stream = entry.Open();
            return (entry.FullName, ReadAll(stream));
        })];
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static byte[] Read(DataCollection collection, string name)
    {
        using var stream = collection.GetFile(name)!.Stream;
        return ReadAll(stream);
    }

    #region Doubled files

    [Test]
    public async Task OnlyLastContent_IsUsedAndLeft()
    {
        using var document = Load(CreateArchive(("content.xml", CreateContent("a.png", "First")), ("Images/a.png", [1]), ("content.xml", CreateContent("a.png", "Second"))));
        Assert.That(document.Package.Name, Is.EqualTo("Second"), "The game unpacks all files, so the last one is used");
        document.Package.Name = "Edited";

        var content = ReadEntries(await WriteCopyAsync(document)).Single(entry => entry.Name == "content.xml");
        Assert.That(Encoding.UTF8.GetString(content.Data), Does.Contain("name=\"Edited\""));
    }

    [Test]
    public async Task PlainAndEscapedNames_AreDifferentFiles()
    {
        using var document = Load(CreateArchive(("content.xml", CreateContent("a b.png")), ("Images/a%20b.png", [1]), ("Images/a b.png", [2])));
        Assert.That(document.Images, Is.EquivalentTo(new[] { "a b.png", "a b (2).png" }));
        Assert.That(Read(document.Images, "a b.png"), Is.EqualTo(new byte[] { 2 }), "The game prefers the plain name");

        var package = await WriteCopyAsync(document, async copy =>
        {
            copy.Images.RemoveFile("a b.png");
            await copy.Images.AddFileAsync("a b.png", new MemoryStream([9]));
        });

        using var result = Load(package);
        Assert.That(result.Images.ToDictionary(name => name, name => (int)Read(result.Images, name)[0]), Is.EqualTo(new Dictionary<string, int> { ["a b.png"] = 9, ["a b (2).png"] = 1 }));
    }

    [Test]
    public async Task FileWithExistingName_ReplacesOldOne()
    {
        using var document = SIDocument.Create("Package", "Author", new MemoryStream());
        await document.Images.AddFileAsync("a.png", new MemoryStream([1]));
        await document.Images.AddFileAsync("a.png", new MemoryStream([2]));

        var picture = ReadEntries(await WriteCopyAsync(document)).Single(entry => entry.Name.StartsWith("Images/", StringComparison.Ordinal));
        Assert.That(picture.Data, Is.EqualTo(new byte[] { 2 }));
    }

    [Test]
    public async Task FilesWithUnreadableNames_AreNotMixedUp()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var stream = new MemoryStream();

        // Windows Explorer does not mark the encoding, so different names are read as the same "???.png"
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true, Encoding.GetEncoding(866)))
        {
            foreach (var (name, data) in new[] { ("content.xml", CreateContent("a.png")), ("Images/кот.png", [1]), ("Images/дом.png", [2]) })
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(data);
            }
        }

        using var document = Load(stream.ToArray());
        Assert.That(document.Images, Has.Count.EqualTo(2));

        var package = await WriteCopyAsync(document, copy =>
        {
            copy.Images.RemoveFile(copy.Images.First());
            return Task.CompletedTask;
        });

        Assert.That(ReadEntries(package).Count(entry => entry.Name.StartsWith("Images/", StringComparison.Ordinal)), Is.EqualTo(1));
    }

    #endregion

    #region Names

    [TestCase("a/b.png", "a%2Fb.png", TestName = "Escaped slash")]
    [TestCase("photo%20%281%29.png", "photo%20%281%29.png", TestName = "Link in the escaped form")]
    [TestCase("a:b.png", "a:b.png", TestName = "Colon in the name")]
    public async Task FileWhichTheGameFinds_IsNotMoved(string link, string entryName)
    {
        using var document = Load(CreateArchive(("content.xml", CreateContent(link)), ($"Images/{entryName}", [1])));
        Assert.That(ReadEntries(await WriteCopyAsync(document)).Select(entry => entry.Name), Does.Contain($"Images/{entryName}"));
    }

    [Test]
    public async Task InvalidCharacterInName_DoesNotPreventSaving()
    {
        using var document = Load(CreateArchive(("content.xml", CreateContent("a.png")), ("Images/a%0Bb.png", [1])));
        Assert.That(ReadEntries(await WriteCopyAsync(document)).Select(entry => entry.Name), Does.Contain("Images/a%0Bb.png"));
    }

    [Test]
    public async Task RenamingToTheSameName_KeepsFile()
    {
        using var document = SIDocument.Create("Package", "Author", new MemoryStream());
        await document.Images.AddFileAsync("a.png", new MemoryStream([1]));
        await document.Images.RenameFileAsync("a.png", "a.png");
        Assert.That(Read(document.Images, "a.png"), Is.EqualTo(new byte[] { 1 }));
    }

    #endregion

    #region Damaged files

    [Test]
    public async Task DamagedFileInWrongPlace_DoesNotPreventSaving()
    {
        using var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            foreach (var (name, data) in new[] { ("content.xml", CreateContent("b.png")), ("Images/sub/b.png", Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, 5000)))) })
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(data);
            }
        }

        var package = stream.ToArray();
        Damage(package, "Images/sub/b.png", 116, 100, 0xFF);
        await AssertCanBeSavedAsync(package);
    }

    [Test]
    public async Task DamagedHeader_DoesNotPreventSaving()
    {
        var package = CreateArchive(("content.xml", CreateContent("a.png")), ("Images/a.png", new byte[5000]), ("Images/b.png", new byte[5000]));
        Damage(package, "Images/a.png", -30, 530, 0); // A lost disk block

        using var copy = await AssertCanBeSavedAsync(package);
        Assert.That(copy.Images, Is.EqualTo(new[] { "b.png" }), "All undamaged files are kept");
    }

    /// <summary>
    /// Damages bytes near the name of the file in its local header.
    /// </summary>
    private static void Damage(byte[] package, string entryName, int offset, int count, byte value)
    {
        var position = package.AsSpan().IndexOf(Encoding.ASCII.GetBytes(entryName));
        package.AsSpan(position + offset, count).Fill(value);
    }

    private static async Task<SIDocument> AssertCanBeSavedAsync(byte[] package)
    {
        using var document = Load(package);
        document.Package.Name = "Edited";

        var copy = Load(await WriteCopyAsync(document));
        Assert.That(copy.Package.Name, Is.EqualTo("Edited"));
        return copy;
    }

    #endregion

    #region Structure

    [TestCase("Мой пакет/", "content.xml")]
    [TestCase("", "Content.XML")]
    public async Task PackageInFolder_IsCorrected(string folder, string contentName)
    {
        var archive = CreateArchive(
            ($"{folder}{contentName}", CreateContent("a b.png", "Compressed by Finder")),
            ($"__MACOSX/{folder}._content.xml", [0]),
            ($"{folder}Images/a%20b.png", [1]));

        using var document = Load(archive);
        Assert.That(document.IsStructureCorrected, Is.True);
        Assert.That(document.Package.Name, Is.EqualTo("Compressed by Finder"));
        Assert.That(Read(document.Images, "a b.png"), Is.EqualTo(new byte[] { 1 }));

        var package = await WriteCopyAsync(document);
        Assert.That(ReadEntries(package).Select(entry => entry.Name), Is.EquivalentTo(new[] { "content.xml", "Images/a%20b.png" }));

        using var copy = Load(package);
        Assert.That(copy.IsStructureCorrected, Is.False);
        Assert.That(copy.Images, Is.EqualTo(new[] { "a b.png" }));
    }

    [Test]
    public async Task ServiceFilesOfSystem_AreDeleted()
    {
        using var document = Load(CreateArchive(
            ("content.xml", CreateContent("a.png")), ("__MACOSX/._content.xml", [0]), (".DS_Store", [0]), ("Images/.DS_Store", [0]), ("Images/Thumbs.db", [0]), ("Images/a.png", [1])));

        Assert.That(document.Images, Is.EqualTo(new[] { "a.png" }), "The editor would expect to find other files in the saved package");
        Assert.That(ReadEntries(await WriteCopyAsync(document)).Select(entry => entry.Name), Is.EquivalentTo(new[] { "content.xml", "Images/a.png" }));
    }

    [Test]
    public void ArchiveWithoutContent_IsNotOpenedAsEmptyPackage() =>
        Assert.That(() => Load(CreateArchive(("Documents/letter.txt", [1]))), Throws.InstanceOf<InvalidDataException>());

    #endregion

    [Test]
    public async Task OutdatedHash_IsUpdated()
    {
        using var source = SIDocument.Create("Package", "Author", new MemoryStream());
        await source.Images.AddFileAsync("a.png", new MemoryStream([1]));
        using var stream = new MemoryStream();
        stream.Write(await WriteCopyAsync(source));

        // Another program replaces the picture and does not know about hashes
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, true))
        {
            archive.GetEntry("Images/a.png")!.Delete();
            using var entry = archive.CreateEntry("Images/a.png").Open();
            entry.WriteByte(2);
        }

        using var document = Load(stream.ToArray());
        using var result = Load(await WriteCopyAsync(document));
        Assert.That(result.TryGetFileHash("Images", "a.png", out var hash), Is.True);
        Assert.That(hash, Is.EqualTo(Convert.ToHexString(SHA256.HashData([2]))));
    }

    [Test]
    public async Task FilesFromWindows_GetUnixPermissions()
    {
        // The original editor does not write permissions. On macOS such files would be marked as inaccessible
        using var document = SIDocument.Load(File.OpenRead(Path.Combine(TestContext.CurrentContext.TestDirectory, "SIGameTestNew.siq")));
        using var archive = new ZipArchive(new MemoryStream(await WriteCopyAsync(document)));

        const int OwnerCanRead = 0x100;
        Assert.That(archive.Entries.Where(entry => (entry.ExternalAttributes >> 16 & OwnerCanRead) == 0).Select(entry => entry.FullName), Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PackageOpenedForUpdate_CanBeCopied(bool saveAs)
    {
        using var source = SIDocument.Create("Package", "Author", new MemoryStream());
        source.Package.HasQualityControl = true;
        var stream = new MemoryStream();
        stream.Write(await WriteCopyAsync(source));

        using var document = SIDocument.Load(stream, false);

        if (saveAs)
        {
            using var copy = document.SaveAs(new MemoryStream(), false);
            Assert.That(copy.Package.HasQualityControl, Is.True);
        }
        else
        {
            using var copy = Load(await WriteCopyAsync(document));
            Assert.That(copy.Package.HasQualityControl, Is.True);
        }
    }

    [Test]
    public void NewDocument_CanBeSwitchedToAnotherStream()
    {
        using var document = SIDocument.Create("Package", "Author");
        Assert.That(() => document.SaveAs(new MemoryStream(), true), Throws.Nothing);
    }
}
