using SIPackages;
using SIQuester.Mac.Tools.MediaOptimizer;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Describes a media file of the checked package.
/// </summary>
/// <param name="Category">Name of the package folder: Images, Audio, Video, Html.</param>
/// <param name="Name">File name.</param>
/// <param name="Length">File size.</param>
/// <param name="Open">Opens the file content. Can throw an exception if the file is damaged.</param>
/// <param name="Source">File of the opened document or null when a file on the disk is checked.</param>
internal sealed record SnapshotFile(string Category, string Name, long Length, Func<Stream?> Open, MediaFile? Source = null)
{
    public string ContentType => CollectionNames.TryGetContentType(Category) ?? Category;
}

/// <summary>
/// Copy of the package for a check in background. The document can be edited while the check is running.
/// </summary>
internal sealed class PackageSnapshot : IDisposable
{
    /// <summary>
    /// Elements of the copy and view models of the opened document.
    /// </summary>
    private readonly Dictionary<object, object> _sources = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Package file which has been opened only for the check.
    /// </summary>
    private readonly IDisposable? _file;

    /// <summary>
    /// Copy of the package.
    /// </summary>
    public Package Package { get; }

    public IReadOnlyList<SnapshotFile> Files { get; }

    /// <summary>
    /// Path to the saved package or null if it has never been saved.
    /// </summary>
    public string? Path { get; }

    /// <summary>
    /// Is it a copy of the opened document. Some problems of its file disappear when the document is saved.
    /// </summary>
    public bool IsOpened { get; }

    /// <summary>
    /// Will the size of the file be different after saving.
    /// </summary>
    public bool IsChanged { get; private init; }

    private PackageSnapshot(Package package, IReadOnlyList<SnapshotFile> files, string? path, bool isOpened, IDisposable? file = null)
    {
        Package = package;
        Files = files;
        Path = path;
        IsOpened = isOpened;
        _file = file;
    }

    /// <summary>
    /// Creates a copy of the document. Must be called in the UI thread. Media files are not read here.
    /// </summary>
    public static PackageSnapshot Create(QDocument document)
    {
        var package = document.Document.Package.Clone();
        var files = MediaFile.GetAll(document).Select(file => new SnapshotFile(file.Category, file.Name, file.Length, file.Open, file));
        var snapshot = new PackageSnapshot(package, [.. files], document.Path.Length > 0 ? document.Path : null, true) { IsChanged = document.Changed || document.Path.Length == 0 };

        snapshot._sources[package] = document.Package;
        AddSources(snapshot._sources, document.Package, package);
        return snapshot;
    }

    /// <summary>
    /// Loads a package from a file. The file is not opened in the editor.
    /// </summary>
    public static PackageSnapshot Load(string path)
    {
        var document = SIDocument.Load(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));

        var files = new[] { document.Images, document.Audio, document.Video, document.Html }
            .SelectMany(collection => collection.Select(name => new SnapshotFile(
                collection.Name,
                name,
                collection.GetFileLength(name),
                () => collection.GetFile(name)?.Stream)));

        return new PackageSnapshot(document.Package, [.. files], path, false, document);
    }

    /// <summary>
    /// Creates a snapshot from parts.
    /// </summary>
    internal static PackageSnapshot Create(Package package, params SnapshotFile[] files) => new(package, files, null, false);

    /// <summary>
    /// Gets a view model of the element: a package item, a content item or a media file. Returns null if the document is not opened.
    /// </summary>
    public object? GetSource(object? element) => element switch
    {
        null => null,
        SnapshotFile file => file.Source,
        _ => _sources.GetValueOrDefault(element)
    };

    private static void AddSources(Dictionary<object, object> sources, PackageViewModel package, Package copy)
    {
        foreach (var (round, roundCopy) in package.Rounds.Zip(copy.Rounds))
        {
            sources[roundCopy] = round;

            foreach (var (theme, themeCopy) in round.Themes.Zip(roundCopy.Themes))
            {
                sources[themeCopy] = theme;

                foreach (var (question, questionCopy) in theme.Questions.Zip(themeCopy.Questions))
                {
                    sources[questionCopy] = question;
                    AddSources(sources, question.Parameters, questionCopy.Parameters);
                }
            }
        }
    }

    private static void AddSources(Dictionary<object, object> sources, StepParametersViewModel parameters, StepParameters copy)
    {
        foreach (var (key, parameter) in parameters)
        {
            if (!copy.TryGetValue(key, out var parameterCopy))
            {
                continue;
            }

            if (parameter.GroupValue != null && parameterCopy.GroupValue != null)
            {
                AddSources(sources, parameter.GroupValue, parameterCopy.GroupValue);
            }

            foreach (var (item, itemCopy) in parameter.ContentValue?.Zip(parameterCopy.ContentValue ?? []) ?? [])
            {
                sources[itemCopy] = item;
            }
        }
    }

    public void Dispose() => _file?.Dispose();
}
