using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SIPackages;
using SIPackages.Core;
using SIPackages.Helpers;
using SIQuester.Model;
using SIQuester.ViewModel.Configuration;
using SIQuester.ViewModel.Contracts;
using SIQuester.ViewModel.Contracts.Host;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.Tests.Mocks;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace SIQuester.ViewModel.Tests.Helpers;

/// <summary>
/// Creates packages on disk and opens them in documents. Every picture is described by its name and the only byte of its content.
/// </summary>
internal sealed class PackageLab : IDisposable
{
    private readonly IServiceProvider _services;
    private readonly IDocumentViewModelFactory _factory;
    private readonly string _folder;

    public IDocumentViewModelFactory Factory => _factory;

    public UserPlatformManager User { get; }

    /// <summary>
    /// Errors of opened documents.
    /// </summary>
    public List<Exception> Errors { get; } = [];

    /// <summary>
    /// Everything that has been reported to the user.
    /// </summary>
    public IEnumerable<string> Reports => User.Messages.Concat(Errors.Select(error => error.Message));

    public static string TempFolder => Path.Combine(Path.GetTempPath(), AppSettings.ProductName);

    public PackageLab()
    {
        IsolatedTempFolder.EnsureIsolated();

        _services = TestHelper.CreateServiceProvider();
        _factory = _services.GetRequiredService<IDocumentViewModelFactory>();
        User = new UserPlatformManager(); // It becomes the current platform manager

        _folder = Path.Combine(Path.GetTempPath(), "SIQuester.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);

        AppSettings.Default.AskToSetTagsOnSave = false;
        AppSettings.Default.SetRightAnswerFromFileName = false;
        AppSettings.Default.RemoveLinks = true;
        AppSettings.Default.AutoSave = true;

        AutoSaveStorage.GetFolders().ToList().ForEach(folder => folder.Delete(true));
    }

    public void Dispose()
    {
        (_services as IDisposable)?.Dispose();
        _ = new PlatformManagerMock();
    }

    #region Files

    public string PathOf(string name) => Path.Combine(_folder, name);

    public string CreateFile(string name, params byte[] content)
    {
        var path = Path.Combine(Directory.CreateDirectory(PathOf(Guid.NewGuid().ToString("N"))).FullName, name);
        File.WriteAllBytes(path, content);
        return path;
    }

    /// <summary>
    /// Creates a package where each question refers to its own picture.
    /// </summary>
    public string CreatePackage(string name, params (string Name, byte Content)[] pictures)
    {
        var path = PathOf(name);

        using var document = SIDocument.Create("Package", "Author", File.Create(path));
        var theme = document.Package.CreateRound(RoundTypes.Standart, "Round").CreateTheme("Theme");

        for (var i = 0; i < Math.Max(2, pictures.Length); i++)
        {
            theme.Questions.Add(CreateQuestion(100 * (i + 1), i < pictures.Length ? pictures[i].Name : null));
        }

        foreach (var (file, content) in pictures)
        {
            document.Images.AddFileAsync(file, new MemoryStream([content])).Wait();
        }

        document.Save();
        return path;
    }

    private static Question CreateQuestion(int price, string? picture)
    {
        var content = new List<ContentItem> { new() { Type = ContentTypes.Text, Value = $"Text {price}" } };

        if (picture != null)
        {
            content.Add(new ContentItem { Type = ContentTypes.Image, IsRef = true, Value = picture });
        }

        var question = new Question { Price = price };
        question.Parameters[QuestionParameterNames.Question] = new StepParameter { Type = StepParameterTypes.Content, ContentValue = content };
        question.Right.Add("Answer");
        return question;
    }

    /// <summary>
    /// Renames a file of the package together with references to it as other programs do.
    /// </summary>
    public static void RenameEntry(string path, string oldName, string newName, string? oldReference = null, string? newReference = null)
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Update);

        Copy(oldName, newName, data => data);

        if (oldReference != null)
        {
            Copy("content.xml", "content.xml", data => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(data).Replace($">{oldReference}<", $">{newReference}<")));
        }

        void Copy(string source, string target, Func<byte[], byte[]> convert)
        {
            var entry = archive.GetEntry(source)!;
            using var data = new MemoryStream();

            using (var stream = entry.Open())
            {
                stream.CopyTo(data);
            }

            entry.Delete();

            using var newStream = archive.CreateEntry(target).Open();
            newStream.Write(convert(data.ToArray()));
        }
    }

    /// <summary>
    /// Adds one more file with an existing name. The original editor creates such archives.
    /// </summary>
    public static void AddEntry(string path, string name, byte content)
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Update);
        using var stream = archive.CreateEntry(name).Open();
        stream.WriteByte(content);
    }

    /// <summary>
    /// Reads pictures of the saved package.
    /// </summary>
    public static Dictionary<string, int> ReadPictures(string path)
    {
        using var saved = LoadShared(path);

        return saved.Images.ToDictionary(name => name, name =>
        {
            using var stream = saved.Images.GetFile(name)?.Stream;
            return stream?.ReadByte() ?? -2;
        });
    }

    public static string ReadName(string path)
    {
        using var saved = LoadShared(path);
        return saved.Package.Name;
    }

    private static SIDocument LoadShared(string path) =>
        SIDocument.Load(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));

    #endregion

    #region Documents

    /// <summary>
    /// Opens the package.
    /// </summary>
    /// <param name="path">Path of the package.</param>
    /// <param name="stream">
    /// Replaces the file stream. A copy in memory allows to change the opened file: Windows locks it, and macOS does not.
    /// </param>
    public QDocument Open(string path, Stream? stream = null)
    {
        var document = _factory.CreateViewModelFor(SIDocument.Load(stream ?? File.OpenRead(path)), Path.GetFileNameWithoutExtension(path));
        document.Path = path;

        document.Error += (error, _) =>
        {
            lock (Errors)
            {
                Errors.Add(error);
            }
        };

        return document;
    }

    /// <summary>
    /// Opens the package without locking of its file.
    /// </summary>
    public QDocument OpenUnlocked(string path) => Open(path, new MemoryStream(File.ReadAllBytes(path)));

    /// <summary>
    /// Simulates a crash: the document disappears, its auto-save stays.
    /// </summary>
    public static async Task CrashAsync(QDocument document)
    {
        await document.SaveToTempAsync();
        document.Document.Dispose(); // Only the file is closed: a crashed application does not clean its temporary files
    }

    /// <summary>
    /// Starts the application again after a crash. The new process does not know who used temporary files of the previous one.
    /// </summary>
    public async Task<(MainViewModel Main, QDocument[] Documents)> RestartAsync()
    {
        ((Dictionary<string, int>)typeof(TempFileUsage).GetField("UsageCounts", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!).Clear();

        var main = CreateMain();
        await main.InitializeAsync();
        return (main, [.. main.DocList.OfType<QDocument>()]);
    }

    /// <summary>
    /// Describes pictures of an opened document: "a.png=1, b.png=2".
    /// </summary>
    public static string DescribePictures(QDocument document) =>
        string.Join(", ", document.Images.Files.OrderBy(file => file.Model.Name, StringComparer.Ordinal).Select(file => $"{file.Model.Name}={Read(document.Images, file.Model.Name)?[0]}"));

    public MainViewModel CreateMain() => new(
        [],
        new AppOptions(),
        _services.GetRequiredService<IClipboardService>(),
        _services,
        Substitute.For<IPlatformService>(),
        _factory,
        NullLoggerFactory.Instance);

    public static QuestionViewModel Question(QDocument document, int index = 0) => document.Package.Rounds[0].Themes[0].Questions[index];

    public static ContentItemsViewModel Body(QDocument document, int index = 0) =>
        Question(document, index).Parameters.First(parameter => parameter.Key == QuestionParameterNames.Question).Value.ContentValue!;

    /// <summary>
    /// Gets names of pictures in the question.
    /// </summary>
    public static string[] References(QDocument document, int index = 0) =>
        [.. Body(document, index).Where(item => item.Model.IsRef).Select(item => item.Model.Value)];

    public static MediaItemViewModel Picture(QDocument document, string name) => document.Images.Files.Single(file => file.Model.Name == name);

    /// <summary>
    /// Reads content of an opened document.
    /// </summary>
    public static byte[]? Read(MediaStorageViewModel storage, string name)
    {
        using var stream = storage.TryGetStreamInfo(name)?.Stream;

        if (stream == null)
        {
            return null;
        }

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    #endregion
}
