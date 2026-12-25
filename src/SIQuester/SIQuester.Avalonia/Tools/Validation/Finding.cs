using SIQuester.Mac.Tools.Bulk;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Defines importance of a finding.
/// </summary>
internal enum Severity
{
    /// <summary>
    /// The game fails, skips or misplays the element, or data is lost.
    /// </summary>
    Error,

    /// <summary>
    /// The package can be played, but most likely the author did not mean it.
    /// </summary>
    Warning,

    /// <summary>
    /// Useful information. The package is ready with it.
    /// </summary>
    Info
}

/// <summary>
/// Defines parts of the package for grouping of findings.
/// </summary>
internal enum FindingArea
{
    /// <summary>
    /// The saved file.
    /// </summary>
    File,

    /// <summary>
    /// The package, its rounds, themes and questions.
    /// </summary>
    Content,

    /// <summary>
    /// Media files.
    /// </summary>
    Media,

    /// <summary>
    /// Words of all texts.
    /// </summary>
    Spelling
}

/// <summary>
/// Describes a problem found in the package.
/// </summary>
/// <param name="RuleId">Stable rule identifier.</param>
/// <param name="Severity">Importance.</param>
/// <param name="Message">Description for the user.</param>
internal sealed record Finding(string RuleId, Severity Severity, string Message)
{
    /// <summary>
    /// Explains why it matters or what to do.
    /// </summary>
    public string? Details { get; init; }

    public FindingArea Area { get; init; } = FindingArea.Content;

    /// <summary>
    /// Position of the round, the theme or the question. Null means the whole package.
    /// </summary>
    public ItemPath? Path { get; init; }

    /// <summary>
    /// Title of the round and the theme.
    /// </summary>
    public string Group { get; init; } = "";

    /// <summary>
    /// Title of the element inside the group: a question price or a file name.
    /// </summary>
    public string Element { get; init; } = "";

    /// <summary>
    /// Element of the snapshot which must be shown to the user: a package item, a content item or a media file.
    /// </summary>
    public object? Target { get; init; }

    /// <summary>
    /// Safe automatic correction or null.
    /// </summary>
    public FindingFix? Fix { get; init; }

    /// <summary>
    /// Unknown word or null for other findings. Only the user can select its correction.
    /// </summary>
    public UnknownWord? UnknownWord { get; init; }

    /// <summary>
    /// Does the problem of the file disappear when the package is saved.
    /// </summary>
    public bool IsFixedBySaving { get; init; }

    /// <summary>
    /// Full title of the place: "1-й раунд › Тема 1 › 100".
    /// </summary>
    public string Place => string.Join(" › ", new[] { Group, Element }.Where(part => part.Length > 0));
}

/// <summary>
/// Defines automatic corrections. They are performed in this order: references are corrected and extra files are removed before other files are renamed.
/// </summary>
internal enum FixKind
{
    /// <summary>
    /// Write the name of the media file to the reference.
    /// </summary>
    CorrectReference,

    /// <summary>
    /// Remove an unused media file.
    /// </summary>
    RemoveFile,

    /// <summary>
    /// Use another file with the same content.
    /// </summary>
    MergeFile,

    /// <summary>
    /// Rename a media file and update references to it.
    /// </summary>
    RenameFile,

    /// <summary>
    /// Set the only placement which is supported by the game for this type of content.
    /// </summary>
    SetPlacement,

    /// <summary>
    /// Put answer options into the order of their labels.
    /// </summary>
    SortOptions,

    /// <summary>
    /// Remove empty answers placed among other right ones.
    /// </summary>
    RemoveEmptyAnswers,

    /// <summary>
    /// Remove an empty complex answer which hides the usual one.
    /// </summary>
    RemoveComplexAnswer,

    /// <summary>
    /// Create a package identifier.
    /// </summary>
    CreateId
}

/// <summary>
/// Describes a safe automatic correction.
/// </summary>
/// <param name="Kind">What has to be done.</param>
/// <param name="Target">Element of the snapshot: a media file, a content item, a question or the package.</param>
/// <param name="Argument">New value: a file name or a file to use instead.</param>
internal sealed record FindingFix(FixKind Kind, object Target, object? Argument = null);
