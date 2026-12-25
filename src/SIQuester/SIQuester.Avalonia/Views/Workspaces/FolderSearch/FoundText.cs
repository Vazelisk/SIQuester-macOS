using SIQuester.Mac.Converters;
using System.Globalization;

namespace SIQuester.Mac.Views.Workspaces.FolderSearch;

/// <summary>
/// Describes a text found in a package.
/// </summary>
public sealed record FoundText
{
    /// <summary>
    /// Path to the package.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// Place inside the package: round, theme, price and the kind of the text.
    /// </summary>
    public required string Location { get; init; }

    /// <summary>
    /// Text before the match.
    /// </summary>
    public required string Begin { get; init; }

    public required string Match { get; init; }

    /// <summary>
    /// Text after the match.
    /// </summary>
    public required string End { get; init; }

    /// <summary>
    /// Index of the round or null when the text belongs to the package.
    /// </summary>
    internal int? Round { get; init; }

    internal int? Theme { get; init; }

    internal int? Question { get; init; }

    public string FileName => System.IO.Path.GetFileName(Path);

    public string Folder => PathConverters.Directory.Convert(Path, typeof(string), null, CultureInfo.CurrentUICulture) as string ?? "";
}
