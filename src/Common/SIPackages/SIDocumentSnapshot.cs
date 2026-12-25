namespace SIPackages;

/// <summary>
/// Contains document data (everything except media files) captured at some moment.
/// </summary>
/// <remarks>
/// Allows to write a package in background while the document is being edited.
/// </remarks>
public sealed class SIDocumentSnapshot
{
    /// <summary>
    /// Package description without file hashes: they are calculated when media files are written.
    /// </summary>
    internal byte[] Content { get; }

    /// <summary>
    /// Authors collection of old packages.
    /// </summary>
    internal byte[]? Authors { get; }

    /// <summary>
    /// Sources collection of old packages.
    /// </summary>
    internal byte[]? Sources { get; }

    internal bool HasQualityControl { get; }

    /// <summary>
    /// Numbers of rounds, themes and questions. They are used to check the written package.
    /// </summary>
    public string Structure { get; }

    internal SIDocumentSnapshot(byte[] content, byte[]? authors, byte[]? sources, bool hasQualityControl, string structure)
    {
        Content = content;
        Authors = authors;
        Sources = sources;
        HasQualityControl = hasQualityControl;
        Structure = structure;
    }

    /// <summary>
    /// Describes numbers of questions in all themes, e.g. "5,5,5; 1,1".
    /// </summary>
    public static string GetStructure(Package package) =>
        string.Join("; ", package.Rounds.Select(round => string.Join(',', round.Themes.Select(theme => theme.Questions.Count))));
}
