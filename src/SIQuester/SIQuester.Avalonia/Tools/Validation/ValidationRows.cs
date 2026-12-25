using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Bulk;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Line of the list: a title of a group or a finding.
/// </summary>
public abstract class ValidationRow : IToolRow
{
    object? IToolRow.Key => Key;

    /// <summary>
    /// Identifies the same row after the package has been checked again. Titles cannot be selected and have no keys.
    /// </summary>
    private protected virtual object? Key => null;
}

/// <summary>
/// Title of a group of findings.
/// </summary>
public sealed class ValidationGroupRow(string title, int count) : ValidationRow
{
    public string Title { get; } = title;

    public int Count { get; } = count;

    public override string ToString() => $"{Title}, {Count}";
}

/// <summary>
/// Finding.
/// </summary>
public sealed class ValidationFindingRow : ValidationRow
{
    internal Finding Finding { get; }

    /// <summary>
    /// Document element which can be shown to the user.
    /// </summary>
    internal object? Source { get; }

    private protected override object? Key => (Finding.RuleId, Source ?? Finding.Place, Finding.Message);

    /// <summary>
    /// Creates a row.
    /// </summary>
    /// <param name="finding">Finding.</param>
    /// <param name="source">Document element which can be shown to the user.</param>
    /// <param name="place">Place of the element which is not visible in the title of the group.</param>
    /// <param name="canFix">Can the problem be corrected right from the list.</param>
    internal ValidationFindingRow(Finding finding, object? source, string place, bool canFix)
    {
        Finding = finding;
        Source = source;
        CanFix = canFix;

        // Names of files are usually a part of the message
        Message = place.Length == 0 || finding.Message.Contains(place, StringComparison.Ordinal) ? finding.Message : $"{place}: {finding.Message}";
    }

    public string Message { get; }

    public string? Details => Finding.Details;

    /// <summary>
    /// Severity and the identifier of the rule: the latter helps to discuss the finding with other people.
    /// </summary>
    public string Hint => $"{ReportText.GetTitle(Finding.Severity)}, {Finding.RuleId}";

    public bool IsError => Finding.Severity == Severity.Error;

    public bool IsWarning => Finding.Severity == Severity.Warning;

    public bool IsInfo => Finding.Severity == Severity.Info;

    public bool CanNavigate => Source != null;

    public bool CanFix { get; }

    /// <summary>
    /// Explains what the correction does.
    /// </summary>
    public string? FixHint => Finding switch
    {
        { Fix: { } fix } => ReportText.GetFixHint(fix),
        { UnknownWord: not null } => Loc.T("Выбрать правильное слово или добавить это в словарь", "Select the right word or add this one to the dictionary"),
        _ => null
    };

    public override string ToString() => RowText.Join(ReportText.GetTitle(Finding.Severity), Message, Details);
}
