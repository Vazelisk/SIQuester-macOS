using SIPackages;
using SIQuester.Mac.Tools.Wizards.Table;
using SIQuester.Model;
using SIQuester.ViewModel.Properties;
using System.Text;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Description of a new package. Fields are filled by the source until the user changes them.
/// </summary>
internal sealed class PackageInfoViewModel : WizardOptions
{
    /// <summary>
    /// Values offered to the user.
    /// </summary>
    private sealed record Suggestion(string Name, string Author, string Tags, string Comment, bool HasQualityControl);

    private string _name;
    private string _author;
    private string _tags;
    private string _comment;
    private bool _hasQualityControl;
    private string _changes = "";
    private bool _areChangesAccepted = true;

    /// <summary>
    /// The last offered values. The user has not changed fields which are equal to them.
    /// </summary>
    private Suggestion _suggested = CreateSuggestion("");

    public string Name
    {
        get => _name;
        set => Set(ref _name, value ?? "");
    }

    /// <summary>
    /// Authors separated by semicolons.
    /// </summary>
    public string Author
    {
        get => _author;
        set => Set(ref _author, value ?? "");
    }

    /// <summary>
    /// Tags separated by commas.
    /// </summary>
    public string Tags
    {
        get => _tags;
        set => Set(ref _tags, value ?? "");
    }

    public string Comment
    {
        get => _comment;
        set => Set(ref _comment, value ?? "");
    }

    /// <summary>
    /// Will the new package have quality control.
    /// </summary>
    public bool HasQualityControl
    {
        get => _hasQualityControl;
        set => SetOption(ref _hasQualityControl, value);
    }

    /// <summary>
    /// Tells what will be changed in the description of the opened package. Empty if there is nothing to change.
    /// </summary>
    public string Changes
    {
        get => _changes;
        set => Set(ref _changes, value);
    }

    /// <summary>
    /// Has the user agreed to change the description of the opened package.
    /// </summary>
    public bool AreChangesAccepted
    {
        get => _areChangesAccepted;
        set => SetOption(ref _areChangesAccepted, value);
    }

    public PackageInfoViewModel() => (_name, _author, _tags, _comment, _hasQualityControl) = _suggested;

    /// <summary>
    /// Fills fields that have not been changed by the user.
    /// </summary>
    /// <param name="name">Name of the source: a folder or a file.</param>
    /// <param name="source">Description of the package written in the source.</param>
    public void Suggest(string name, Package? source = null)
    {
        var (previous, next) = (_suggested, CreateSuggestion(name, source));
        _suggested = next;

        Name = Name == previous.Name ? next.Name : Name;
        Author = Author == previous.Author ? next.Author : Author;
        Tags = Tags == previous.Tags ? next.Tags : Tags;
        Comment = Comment == previous.Comment ? next.Comment : Comment;
        HasQualityControl = HasQualityControl == previous.HasQualityControl ? next.HasQualityControl : HasQualityControl;
    }

    private static Suggestion CreateSuggestion(string name, Package? source = null)
    {
        var sourceName = CellFormats.NormalizeName(name.Normalize(NormalizationForm.FormC));
        var package = source is { Name.Length: > 0 } ? source : null; // Without the name the description has been written by hand and is not complete

        return new Suggestion(
            package?.Name ?? (sourceName.Length > 0 ? sourceName : Resources.SIGameQuestions),
            source is { Info.Authors.Count: > 0 } ? CellFormats.FormatList(source.Info.Authors) : Environment.UserName,
            FormatTags(source?.Tags ?? []),
            source?.Info.Comments.Text ?? "",
            package?.HasQualityControl ?? AppSettings.Default.UseQualityControl);
    }

    /// <summary>
    /// Separates tags by commas or by semicolons if tags contain commas.
    /// </summary>
    private static string FormatTags(List<string> tags) => !tags.Exists(tag => tag.Contains(','))
        ? string.Join(", ", tags)
        : string.Concat(tags.Select(tag => $"{tag}; ")).TrimEnd();

    private static List<string> ParseTags(string text) => CellFormats.NormalizeList(text.Split(text.Contains(';') ? ';' : ','));

    /// <summary>
    /// Creates a description of the package.
    /// </summary>
    /// <param name="source">Description of the package written in the source.</param>
    public PackageInfo CreateInfo(Package? source) => new()
    {
        Name = string.IsNullOrWhiteSpace(Name) ? Resources.SIGameQuestions : CellFormats.NormalizeName(Name),
        Authors = CellFormats.ParseList(Author),
        Sources = source?.Info.Sources.ToArray() ?? [],
        Comment = CellFormats.NormalizeText(Comment),
        Tags = ParseTags(Tags),
        Language = source is { Language.Length: > 0 } ? source.Language : AppSettings.Default.Language ?? "",
        HasQualityControl = HasQualityControl,
        Source = source,
    };
}
