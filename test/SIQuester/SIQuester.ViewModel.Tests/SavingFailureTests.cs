using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Properties;
using SIQuester.ViewModel.Tests.Helpers;
using System.IO.Compression;

namespace SIQuester.ViewModel.Tests;

/// <summary>
/// Checks saving when something happens with the target file at the last moment.
/// </summary>
[TestFixture]
internal sealed class SavingFailureTests
{
    private const string NewName = "An hour of work";

    private PackageLab _lab = null!;

    [SetUp]
    public void Setup() => _lab = new PackageLab();

    [TearDown]
    public void TearDown() => _lab.Dispose();

    /// <summary>
    /// Creates a package with a picture whose data has been changed after compression.
    /// </summary>
    /// <param name="damage">Bytes which replace the beginning of the compressed data.</param>
    private string CreateDamagedPackage(params byte[] damage)
    {
        var path = _lab.CreatePackage("damaged.siq");

        using (var archive = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            using var picture = archive.CreateEntry("Images/a.png", CompressionLevel.Optimal).Open();
            picture.Write([.. Enumerable.Range(0, 20000).Select(i => (byte)(i * 7 % 251))]);
        }

        var data = File.ReadAllBytes(path);
        var name = "Images/a.png"u8;
        damage.CopyTo(data.AsSpan(data.AsSpan().IndexOf(name) + name.Length));
        File.WriteAllBytes(path, data);
        return path;
    }

    private static readonly byte[] WrongData = [.. Enumerable.Repeat((byte)0xFF, 20)];

    /// <summary>
    /// End of compressed data: only an empty beginning of the file can be read.
    /// </summary>
    private static readonly byte[] EarlyEnd = [3, 0];

    /// <summary>
    /// Data of the picture cannot be read, so it cannot get another name. The user must know which picture it is.
    /// </summary>
    [Test]
    public async Task DamagedPicture_IsNamed_WhenItCannotBeRenamed()
    {
        var document = _lab.Open(CreateDamagedPackage(WrongData));
        var item = PackageLab.Picture(document, "a.png");
        item.Model.Name = "b.png";
        await document.Save.ExecuteAsync(null);
        Assert.That(document.Changed, Is.True);
        Assert.That(string.Join(' ', _lab.Errors.Select(error => error.GetDescription()).Concat(_lab.Reports)), Does.Contain("b.png"));

        document.Images.DeleteItem.Execute(item);
        await document.Save.ExecuteAsync(null);
        Assert.That(document.Changed, Is.False, "The package can be saved without this picture");
        document.Dispose();
    }

    /// <summary>
    /// Preview, export and copying are ready for problems with files, but not for errors of archives in English.
    /// </summary>
    [Test]
    public void DamagedPicture_IsNamed_WhenItIsRead()
    {
        var document = _lab.Open(CreateDamagedPackage(WrongData));
        var error = Assert.Throws<IOException>(() => document.Images.Wrap("a.png"));
        Assert.That(error!.GetDescription(), Is.EqualTo(string.Format(Resources.DamagedMediaFile, "a.png")));
        document.Dispose();
    }

    /// <summary>
    /// A deleted file returns after saving, although it is shorter than the package told. Then the package could not be saved any more.
    /// </summary>
    [Test]
    public async Task PartlyReadPicture_ReturnsAfterSaving_AndIsSaved()
    {
        var path = CreateDamagedPackage(EarlyEnd);
        var document = _lab.Open(path);
        document.Images.DeleteItem.Execute(PackageLab.Picture(document, "a.png"));
        await document.Save.ExecuteAsync(null);
        document.OperationsManager.Undo.Execute(null);

        for (var i = 0; i < 2; i++)
        {
            document.Package.Model.Name = $"{NewName} {i}";
            document.Changed = true;
            await document.Save.ExecuteAsync(null);
            Assert.That(_lab.Reports, Is.Empty);
            Assert.That(PackageLab.ReadName(path), Is.EqualTo($"{NewName} {i}"));
        }

        document.Dispose();
    }

    /// <summary>
    /// The longest file name has 255 characters. A temporary file must not have a longer one.
    /// </summary>
    [Test]
    public async Task PackageWithLongestName_IsSaved()
    {
        var path = _lab.CreatePackage(new string('я', 251) + ".siq", ("a.png", 1));
        var document = _lab.Open(path);
        document.Package.Model.Name = NewName;
        await document.Save.ExecuteAsync(null);

        Assert.That(_lab.Reports, Is.Empty);
        Assert.That(PackageLab.ReadName(path), Is.EqualTo(NewName));
        document.Dispose();
    }

    [Test]
    [Platform("Win")] // A locked file imitates a lost disk
    public async Task DiskLostWhenFileIsReplaced_DoesNotPreventNextSaving()
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1), ("b.png", 2));
        var document = _lab.OpenUnlocked(path);
        document.Package.Model.Name = NewName;
        PackageLab.Picture(document, "a.png").Model.Name = "c.png";

        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await document.Save.ExecuteAsync(null);
        }

        Assert.That(_lab.Errors, Has.Count.EqualTo(1));
        Assert.That(document.Changed, Is.True);

        await document.Save.ExecuteAsync(null); // The disk is available again
        Assert.That(_lab.Errors, Has.Count.EqualTo(1));
        Assert.That(PackageLab.ReadName(path), Is.EqualTo(NewName));
        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["b.png"] = 2, ["c.png"] = 1 }));
        document.Dispose();
    }

    [Test]
    public void FileReplacedDuringSaving_IsNotOverwrittenSilently() => UiLoop.Run(async () =>
    {
        var path = _lab.CreatePackage("p.siq", ("a.png", 1));
        var stream = new GateStream(new MemoryStream(File.ReadAllBytes(path)));
        var document = _lab.Open(path, stream);
        document.Package.Model.Name = NewName;

        stream.Pause();
        var saving = document.Save.ExecuteAsync(null);
        await stream.Reading;
        File.Copy(_lab.CreatePackage("other.siq", ("1.png", 2), ("2.png", 3), ("3.png", 4)), path, true); // A cloud drive does it
        stream.Resume();
        await saving;

        Assert.That(_lab.Errors.Single().Message, Is.EqualTo(string.Format(Resources.FileChangedOutside, path)));
        Assert.That(PackageLab.ReadPictures(path), Has.Count.EqualTo(3));
        Assert.That(document.Changed, Is.True);

        _lab.User.Option = Resources.Overwrite;
        await document.Save.ExecuteAsync(null);
        Assert.That(PackageLab.ReadName(path), Is.EqualTo(NewName));
        Assert.That(PackageLab.ReadPictures(path), Is.EqualTo(new Dictionary<string, int> { ["a.png"] = 1 }));
        Assert.That(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp"), Is.Empty);
        document.Dispose();
    });
}
