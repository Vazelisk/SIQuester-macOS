namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Cells of one table row.
/// </summary>
/// <param name="cells">Cells.</param>
/// <param name="kinds">Meaning of columns.</param>
/// <param name="number">Number of the row starting from 1, as in a spreadsheet.</param>
internal sealed class TableRow(IReadOnlyList<string> cells, IReadOnlyList<TableColumnKind> kinds, int number)
{
    public int Number { get; } = number;

    /// <summary>
    /// Meaning of columns.
    /// </summary>
    public IReadOnlyList<TableColumnKind> Kinds { get; } = kinds;

    /// <summary>
    /// Problems of this row.
    /// </summary>
    public List<WizardProblem> Problems { get; } = [];

    /// <summary>
    /// Files that have not been found. They are reported together for the whole table.
    /// </summary>
    public List<string> MissingFiles { get; } = [];

    /// <summary>
    /// Gets filled cells of all columns of this kind.
    /// </summary>
    public IEnumerable<string> GetAll(TableColumnKind kind) =>
        Enumerable.Range(0, Math.Min(cells.Count, Kinds.Count))
            .Where(index => Kinds[index] == kind && !string.IsNullOrWhiteSpace(cells[index]))
            .Select(index => cells[index]);

    /// <summary>
    /// Gets the first filled cell of this kind or an empty text.
    /// </summary>
    public string Get(TableColumnKind kind) => GetAll(kind).FirstOrDefault("").Trim();

    public bool Has(TableColumnKind kind) => GetAll(kind).Any();

    /// <summary>
    /// Gets the text of the column with the index.
    /// </summary>
    public string GetCell(int index) => index < cells.Count ? cells[index].Trim() : "";

    public void AddError(string message) => Problems.Add(new WizardProblem(ProblemSeverity.Error, message));

    public void AddWarning(string message) => Problems.Add(new WizardProblem(ProblemSeverity.Warning, message));
}
