using SIQuester.ViewModel.PlatformSpecific;
using SIQuester.ViewModel.Services;

namespace SIQuester.ViewModel.Tests;

/// <summary>
/// Checks the list of templates created by the user.
/// </summary>
[TestFixture]
internal sealed class PackageTemplatesTests
{
    private string _dataFolder = null!;

    [SetUp]
    public void Setup()
    {
        _dataFolder = AppFolders.UserDataFolder;
        AppFolders.UserDataFolder = Path.Combine(Path.GetTempPath(), "SIQuester.Tests", Guid.NewGuid().ToString("N"));
    }

    [TearDown]
    public void TearDown() => AppFolders.UserDataFolder = _dataFolder;

    private static IEnumerable<string> GetSavedNames() => new PackageTemplatesRepository().Templates.Select(template => template.Name);

    [Test]
    public void TemplatesOfOtherRunningCopy_AreKept()
    {
        var (first, second) = (new PackageTemplatesRepository(), new PackageTemplatesRepository());
        Assert.That(first.Templates.Concat(second.Templates), Is.Empty);

        first.AddTemplate(new() { Name = "First", FileName = "1.siq" });
        second.AddTemplate(new() { Name = "Second", FileName = "2.siq" });
        Assert.That(GetSavedNames(), Is.EquivalentTo(new[] { "First", "Second" }));

        second.RemoveTemplate(second.Templates.First(template => template.Name == "First"));
        Assert.That(GetSavedNames(), Is.EqualTo(new[] { "Second" }));
    }

    [Test]
    public void ListOfTemplates_IsNotDamaged_WhenItCannotBeWritten()
    {
        var repository = new PackageTemplatesRepository();
        repository.AddTemplate(new() { Name = "First", FileName = "1.siq" });
        Directory.CreateDirectory(Path.Combine(AppFolders.UserDataFolder, "Templates", "index.json.new")); // The new list cannot be written

        Assert.That(() => repository.AddTemplate(new() { Name = "Second", FileName = "2.siq" }), Throws.Exception);
        Assert.That(GetSavedNames(), Is.EqualTo(new[] { "First" }));
    }
}
