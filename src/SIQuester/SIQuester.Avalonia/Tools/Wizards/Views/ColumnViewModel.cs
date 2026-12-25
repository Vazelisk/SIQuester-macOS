using SIQuester.Mac.Tools.Wizards.Table;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Creates lists of options for <see cref="Controls.OptionPicker" />.
/// </summary>
internal static class EnumOptions
{
    public static IReadOnlyDictionary<string, string> Create<T>(params IEnumerable<(T Value, string Title)> options) where T : struct, Enum =>
        options.ToDictionary(option => option.Value.ToString(), option => option.Title);

    /// <summary>
    /// Creates a list of column kinds.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Create(IEnumerable<TableColumnKind> kinds) =>
        Create(kinds.Prepend(TableColumnKind.Ignore).Select(kind => (kind, TableColumn.GetTitle(kind))));
}

/// <summary>
/// Table column whose meaning can be changed by the user.
/// </summary>
internal sealed class ColumnViewModel(string header, string sample, TableColumnKind kind, IReadOnlyDictionary<string, string> kinds) : WizardOptions
{
    private TableColumnKind _kind = kind;

    public string Header { get; } = header;

    /// <summary>
    /// First value of the column.
    /// </summary>
    public string Sample { get; } = sample;

    /// <summary>
    /// Header or the first value.
    /// </summary>
    public string Title => Header.Length > 0 ? Header : Sample;

    /// <summary>
    /// There is nothing in the column. Spreadsheets often save such columns to the right of the table.
    /// </summary>
    public bool IsEmpty => Title.Length == 0;

    /// <summary>
    /// Available kinds.
    /// </summary>
    public IReadOnlyDictionary<string, string> Kinds { get; } = kinds;

    public TableColumnKind KindValue => _kind;

    /// <summary>
    /// Name of the <see cref="TableColumnKind" /> value.
    /// </summary>
    public string Kind
    {
        get => _kind.ToString();
        set
        {
            if (Enum.TryParse<TableColumnKind>(value, out var kind))
            {
                SetOption(ref _kind, kind);
            }
        }
    }
}
