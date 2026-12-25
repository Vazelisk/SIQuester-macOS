using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Finds media files mentioned in a table and collects those which are absent.
/// </summary>
/// <param name="libraries">Places to look for files. The first ones are more important.</param>
/// <param name="areLinksAllowed">Can questions contain external links.</param>
internal sealed class TableMedia(IReadOnlyList<MediaLibrary> libraries, bool areLinksAllowed)
{
    private readonly Dictionary<string, int> _missing = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Found files.
    /// </summary>
    public DraftMedia Files { get; } = new(libraries.Count > 0 ? libraries[0].Files : []);

    /// <summary>
    /// Names of absent files and numbers of rows which mention them for the first time.
    /// </summary>
    public IReadOnlyDictionary<string, int> Missing => _missing;

    /// <summary>
    /// Reads content written in one cell.
    /// </summary>
    /// <param name="row">Row with the cell.</param>
    /// <param name="text">Cell text.</param>
    /// <param name="detectFiles">Consider a cell with file names only as files, not as a text.</param>
    public List<ContentItem> Read(TableRow row, string text, bool detectFiles)
    {
        var unknownOptions = new List<string>();
        var result = new List<ContentItem>();

        foreach (var item in ContentCell.Parse(text, detectFiles, unknownOptions))
        {
            if (item.Type == ContentTypes.Text || !item.IsRef)
            {
                result.Add(item);
                continue;
            }

            foreach (var file in Find(row, item.Value, item.Type))
            {
                (file.Duration, file.WaitForFinish, file.Placement) = (item.Duration, item.WaitForFinish, item.Placement);
                result.Add(file);
            }
        }

        foreach (var option in unknownOptions)
        {
            row.AddWarning(Loc.T($"неизвестный признак «{option}»", $"unknown option \"{option}\""));
        }

        return result;
    }

    /// <summary>
    /// Reads a cell which contains only files: names separated by semicolons or line breaks, or tags.
    /// </summary>
    /// <param name="row">Row with the cell.</param>
    /// <param name="text">Cell text.</param>
    /// <param name="contentType">Required content type or null for any type.</param>
    public IEnumerable<ContentItem> ReadFiles(TableRow row, string text, string? contentType) => CellMarkup.HasTags(text)
        ? Read(row, text, true)
        : ContentCell.SplitFiles(text).SelectMany(name => Find(row, name, contentType));

    /// <summary>
    /// Finds files by a name written in the table.
    /// </summary>
    public IEnumerable<ContentItem> Find(TableRow row, string name, string? contentType)
    {
        var item = ContentCell.CreateFile(name);
        item.Type = contentType ?? item.Type;

        if (!item.IsRef)
        {
            if (!areLinksAllowed)
            {
                row.AddError(SIQuester.ViewModel.Properties.Resources.ExternalLinksAreForbidden);
            }

            return [item];
        }

        foreach (var library in libraries)
        {
            var files = library.Find(name, item.Type);

            if (files.Count == 0)
            {
                files = library.Find(name, contentType); // The type cannot be detected by a name without extension
            }

            if (files.Count > 0)
            {
                return files.Select(file => QuestionFactory.CreateFile(Files.Add(file)));
            }
        }

        row.MissingFiles.Add(name);
        _missing.TryAdd(name, row.Number);

        // The reference is kept: the file can be added to the package later under this name
        item.Value = MediaStorageViewModel.GetPortableName(name);
        return [item];
    }
}
