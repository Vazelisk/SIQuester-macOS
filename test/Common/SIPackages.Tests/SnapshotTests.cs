using SIPackages.Containers;
using SIPackages.Core;
using SIPackages.Helpers;
using System.IO.Compression;
using System.Text;

namespace SIPackages.Tests;

/// <summary>
/// Checks writing of packages in background.
/// </summary>
internal sealed class SnapshotTests
{
    private const string AllTypesPackage = "SIGameTestNew.siq";

    private static SIDocument Open(string file) => SIDocument.Load(new MemoryStream(File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, file))));

    private static async Task<byte[]> WriteCopyAsync(SIDocument document, SIDocumentSnapshot? snapshot = null, Func<SIDocument, Task>? updateMedia = null)
    {
        var stream = new MemoryStream();
        await document.WriteCopyAsync(stream, snapshot ?? document.CreateSnapshot(), updateMedia);
        return stream.ToArray();
    }

    private static Dictionary<string, byte[]> ReadEntries(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package));

        return archive.Entries.ToDictionary(entry => entry.FullName, entry =>
        {
            using var stream = entry.Open();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        });
    }

    [TestCase("SIGameTest.siq")]
    [TestCase(AllTypesPackage)]
    public async Task WriteCopy_CreatesSamePackage_AsOrdinarySaving(string file)
    {
        using var document = Open(file);
        using var expected = new MemoryStream();
        using (document.SaveAs(expected, false)) { }

        var actualEntries = ReadEntries(await WriteCopyAsync(document));
        var expectedEntries = ReadEntries(expected.ToArray());

        Assert.That(actualEntries.Keys, Is.EquivalentTo(expectedEntries.Keys));

        foreach (var (name, data) in expectedEntries)
        {
            Assert.That(Encoding.UTF8.GetString(actualEntries[name]), Is.EqualTo(Encoding.UTF8.GetString(data)), name);
        }
    }

    [Test]
    public async Task WriteCopy_DoesNotCompressUnchangedMedia()
    {
        using var source = SIDocument.Create("Package", "Author", new MemoryStream());
        await source.Images.AddFileAsync("a.jpg", new MemoryStream(new byte[1000]));
        source.Package.CreateRound(RoundTypes.Standart, "Round");

        using var document = SIDocument.Load(new MemoryStream(await WriteCopyAsync(source)));
        using var archive = new ZipArchive(new MemoryStream(await WriteCopyAsync(document)));

        var entry = archive.GetEntry("Images/a.jpg")!;
        Assert.That(entry.CompressedLength, Is.EqualTo(entry.Length));
    }

    [Test]
    public async Task Snapshot_DoesNotDependOnLaterChanges()
    {
        using var document = Open(AllTypesPackage);
        var snapshot = document.CreateSnapshot();
        var structure = SIDocumentSnapshot.GetStructure(document.Package);

        document.Package.Name = "Changed later";
        document.Package.Rounds.Clear();

        using var copy = SIDocument.Load(new MemoryStream(await WriteCopyAsync(document, snapshot)));

        Assert.Multiple(() =>
        {
            Assert.That(copy.Package.Name, Is.Not.EqualTo("Changed later"));
            Assert.That(copy.Package.Rounds, Is.Not.Empty);
            Assert.That(snapshot.Structure, Is.EqualTo(structure).And.Not.Empty);
        });
    }

    [Test]
    public async Task MediaChanges_AreWritten_WithActualHashes()
    {
        using var source = SIDocument.Create("Package", "Author", new MemoryStream());
        await source.Images.AddFileAsync("a.png", new MemoryStream([1]));
        await source.Images.AddFileAsync("b.png", new MemoryStream([2]));

        using var document = SIDocument.Load(new MemoryStream(await WriteCopyAsync(source)));

        var package = await WriteCopyAsync(document, updateMedia: async copy =>
        {
            copy.Images.RemoveFile("a.png");
            await copy.Images.RenameFileAsync("b.png", "a.png");
            await copy.Audio.AddFileAsync("звук 1.mp3", new MemoryStream([3]));
        });

        using var result = SIDocument.Load(new MemoryStream(package));

        Assert.Multiple(() =>
        {
            Assert.That(result.Images, Is.EqualTo(new[] { "a.png" }));
            Assert.That(result.Images.GetFile("a.png")!.Stream.ReadByte(), Is.EqualTo(2));
            Assert.That(result.TryGetFileHash("Images", "a.png", out var imageHash), Is.True);
            Assert.That(imageHash, Is.EqualTo(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData([2]))));
            Assert.That(result.TryGetFileHash("Audio", "звук 1.mp3", out _), Is.True);
            Assert.That(result.FileHashes, Has.Count.EqualTo(2));
        });
    }

    /// <summary>
    /// Creates a package with the specified entries. Their content is a single byte.
    /// </summary>
    private static MemoryStream CreateArchive(string link, params (string Name, byte Content)[] entries)
    {
        var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            using (var writer = new StreamWriter(archive.CreateEntry("content.xml").Open()))
            {
                writer.Write($"""
                    <package name="P" version="5" xmlns="https://github.com/VladimirKhil/SI/blob/master/assets/siq_5.xsd"><rounds><round name="R"><themes>
                    <theme name="T"><questions><question price="100"><params><param name="question" type="content"><item type="image" isRef="True">{link}</item></param></params>
                    <right><answer>A</answer></right></question></questions></theme></themes></round></rounds></package>
                    """);
            }

            foreach (var (name, content) in entries)
            {
                using var entry = archive.CreateEntry(name, CompressionLevel.NoCompression).Open();
                entry.WriteByte(content);
            }
        }

        stream.Position = 0;
        return stream;
    }

    [Test]
    public async Task DuplicatedEntries_AreDeletedTogether()
    {
        using var document = SIDocument.Load(CreateArchive("a.png", ("Images/a.png", 1), ("Images/a.png", 2)));

        var package = await WriteCopyAsync(document, updateMedia: async copy =>
        {
            copy.Images.RemoveFile("a.png");
            await copy.Images.AddFileAsync("a.png", new MemoryStream([9]));
        });

        Assert.That(ReadEntries(package)["Images/a.png"], Is.EqualTo(new byte[] { 9 }), "There must be the only entry");
    }

    [TestCase("b.png", "Images/sub/b.png", "Images/b.png")]
    [TestCase("a&b.png", "Images/a%26b.png", "Images/a&b.png")]
    [TestCase("кадр 1.png", "Images/кадр 1.png", "Images/кадр 1.png")]
    [TestCase("кадр.png", "Images/%D0%BA%D0%B0%D0%B4%D1%80.png", "Images/%D0%BA%D0%B0%D0%B4%D1%80.png")]
    public async Task Files_AreWritten_WhereTheGameLooksForThem(string link, string entry, string expectedEntry)
    {
        using var document = SIDocument.Load(CreateArchive(link.Replace("&", "&amp;"), (entry, 5)));
        Assert.That(document.Images, Is.EqualTo(new[] { link }));

        var entries = ReadEntries(await WriteCopyAsync(document));

        Assert.That(entries.Keys.Where(name => name.StartsWith("Images/")), Is.EqualTo(new[] { expectedEntry }));
        Assert.That(entries[expectedEntry], Is.EqualTo(new byte[] { 5 }));
    }

    [Test]
    public async Task FileInNestedFolder_CanBeRenamedAndDeleted()
    {
        using var document = SIDocument.Load(CreateArchive("b.png", ("Images/sub/", 0), ("Images/sub/b.png", 5), ("Images/sub/c.png", 6)));
        Assert.That(document.Images, Is.EqualTo(new[] { "b.png", "c.png" }));

        var entries = ReadEntries(await WriteCopyAsync(document, updateMedia: async copy =>
        {
            await copy.Images.RenameFileAsync("b.png", "d.png");
            copy.Images.RemoveFile("c.png");
        }));

        Assert.That(entries.Keys.Where(name => name.EndsWith(".png")), Is.EqualTo(new[] { "Images/d.png" }));
    }

    [Test]
    public async Task PackageWithDamagedFile_IsSaved()
    {
        var archive = CreateArchive("a.png", ("Images/a.png", 1), ("Images/b.png", 2)).ToArray();
        var position = Encoding.Latin1.GetString(archive).IndexOf("Images/a.png", StringComparison.Ordinal) + "Images/a.png".Length;
        archive[position] ^= 0xFF; // The content does not correspond to its checksum

        using var document = SIDocument.Load(new MemoryStream(archive));
        document.Package.Name = "Changed";

        using var copy = SIDocument.Load(new MemoryStream(await WriteCopyAsync(document)));

        Assert.That(copy.Package.Name, Is.EqualTo("Changed"));
        Assert.That(copy.Images, Is.EquivalentTo(new[] { "a.png", "b.png" }));
        Assert.That(copy.TryGetFileHash("Images", "b.png", out _), Is.True);
    }

    [Test]
    public async Task QualityMarker_IsWrittenAndRemoved()
    {
        using var source = SIDocument.Create("Package", "Author", new MemoryStream());
        source.Package.HasQualityControl = true;

        using var document = SIDocument.Load(new MemoryStream(await WriteCopyAsync(source)));
        Assert.That(document.Package.HasQualityControl, Is.True);

        document.Package.HasQualityControl = false;
        using var result = SIDocument.Load(new MemoryStream(await WriteCopyAsync(document)));
        Assert.That(result.Package.HasQualityControl, Is.False);
    }

    [TestCase("a\u000Bb", "a\nb")]
    [TestCase("a\u000Cb", "a\nb")]
    [TestCase("\u0001a\u0002\u0003b\uFFFF", "ab")]
    [TestCase("смайл \uD83D\uDE00!", "смайл \uD83D\uDE00!")]
    [TestCase("tab\tline\nend", "tab\tline\nend")]
    public void InvalidCharacters_AreRemoved(string text, string expected) =>
        Assert.That(SafeXmlWriter.RemoveInvalidCharacters(text), Is.EqualTo(expected));

    [Test] // Such strings cannot be passed through an attribute
    public void UnpairedSurrogates_AreRemoved() => Assert.Multiple(() =>
    {
        Assert.That(SafeXmlWriter.RemoveInvalidCharacters("a\uD800b"), Is.EqualTo("ab"));
        Assert.That(SafeXmlWriter.RemoveInvalidCharacters("\uDC00\uD800"), Is.Empty);
    });

    [Test]
    public async Task PackageWithInvalidCharacters_IsSaved()
    {
        using var document = SIDocument.Create("На\u0002звание", "Ав\u000Bтор", new MemoryStream());
        var question = document.Package.CreateRound(RoundTypes.Standart, "Раунд\u0001").CreateTheme("Тема\uD800").CreateQuestion(100);
        question.Right[0] = "Ответ\u000Bдва";
        question.Info.Comments.Text = "Коммен\u0000тарий";
        question.Parameters[QuestionParameterNames.Question] = new StepParameter
        {
            Type = StepParameterTypes.Content,
            ContentValue = [new ContentItem { Type = ContentTypes.Text, Value = "Те\u0007кст" }]
        };

        using var ordinary = new MemoryStream();
        using (document.SaveAs(ordinary, false)) { }

        foreach (var data in new[] { ordinary.ToArray(), await WriteCopyAsync(document) })
        {
            using var copy = SIDocument.Load(new MemoryStream(data));
            var savedQuestion = copy.Package.Rounds[0].Themes[0].Questions[0];

            Assert.Multiple(() =>
            {
                Assert.That(copy.Package.Name, Is.EqualTo("Название"));
                Assert.That(copy.Package.Rounds[0].Name, Is.EqualTo("Раунд"));
                Assert.That(copy.Package.Rounds[0].Themes[0].Name, Is.EqualTo("Тема"));
                Assert.That(savedQuestion.Right[0], Is.EqualTo("Ответ\nдва"));
                Assert.That(savedQuestion.Info.Comments.Text, Is.EqualTo("Комментарий"));
                Assert.That(savedQuestion.GetContent().Single().Value, Is.EqualTo("Текст"));
            });
        }
    }

    [Test]
    public void PackageClone_IsComplete()
    {
        using var document = Open(AllTypesPackage);
        var package = document.Package;
        package.Language = "ru-RU";
        package.ContactUri = "https://example.org";
        package.HasQualityControl = true;
        package.Global.Authors.Add(new AuthorInfo { Id = "a1", Name = "Name", Surname = "Surname" });
        package.Global.Sources.Add(new SourceInfo { Id = "s1", Title = "Title", Year = 2000 });

        var clone = package.Clone();

        Assert.Multiple(() =>
        {
            Assert.That(ToXml(clone), Is.EqualTo(ToXml(package)));
            Assert.That(clone.HasQualityControl, Is.True);
            Assert.That(clone.Global.Authors.Single().Surname, Is.EqualTo("Surname"));
            Assert.That(clone.Global.Authors[0], Is.Not.SameAs(package.Global.Authors[0]));
            Assert.That(clone.Global.Sources.Single().Year, Is.EqualTo(2000));
        });
    }

    private static string ToXml(Package package)
    {
        var result = new StringBuilder();

        using (var writer = SafeXmlWriter.Create(result, null))
        {
            package.WriteXml(writer);
        }

        return result.ToString();
    }

    [Test]
    public async Task UnsavedMedia_IsCopied()
    {
        using var document = SIDocument.Create("Package", "Author", new MemoryStream());
        await document.Images.AddFileAsync("a.png", new MemoryStream([1]));

        var stream = new MemoryStream();
        using (document.SaveAs(stream, false)) { }

        using var copy = SIDocument.Load(new MemoryStream(stream.ToArray()));
        Assert.That(copy.Images.GetFile("a.png")!.Stream.ReadByte(), Is.EqualTo(1));
    }

    [Test]
    public void EmptyContainer_HasNoFiles()
    {
        ISIPackageContainer container = EmptySIPackageContainer.Instance;

        Assert.Multiple(() =>
        {
            Assert.That(container.GetStreamLength("Images", "a.png"), Is.EqualTo(-1));
            Assert.That(container.GetStreamLength("content.xml"), Is.EqualTo(-1));
            Assert.That(container.TryGetMedia("Images", "a.png"), Is.Null);
        });
    }
}
