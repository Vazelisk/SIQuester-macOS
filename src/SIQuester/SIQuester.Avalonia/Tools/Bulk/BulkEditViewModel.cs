using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Workspaces;
using SIQuester.ViewModel;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Bulk edit: selection of questions, operations and their preview.
/// </summary>
public sealed class BulkEditViewModel : PackageToolViewModel
{
    private static readonly TimeSpan PreviewDelay = TimeSpan.FromMilliseconds(250);

    private readonly IServiceProvider _services;
    private readonly DelayedOperation _preview;

    private string _changedItemsText = "";

    /// <summary>
    /// Questions which can be changed.
    /// </summary>
    public BulkTable Table { get; }

    /// <summary>
    /// Operations and their parameters.
    /// </summary>
    public BulkEditOptions Options { get; } = new();

    public BulkEditViewModel(QDocument document, IServiceProvider services) : base(document)
    {
        _services = services;
        _preview = new DelayedOperation(PreviewDelay, UpdatePreviewAsync, exc => MainViewModel.ShowError(exc));
        Table = new BulkTable(document);
        Table.SelectionChanged += OnParametersChanged;
        Options.PropertyChanged += (_, _) => OnParametersChanged();
        OnParametersChanged();
    }

    /// <inheritdoc />
    protected override void OnPackageChanged() => Table.Reload();

    #region Preview

    /// <summary>
    /// List of changes in the order of the document.
    /// </summary>
    public IReadOnlyList<PreviewRow> Changes { get; private set => Set(ref field, value); } = [];

    /// <summary>
    /// Number of changed items.
    /// </summary>
    public string PreviewText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Notes about skipped items.
    /// </summary>
    public string NotesText { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Explains why nothing can be applied.
    /// </summary>
    public string? ErrorText { get; private set => Set(ref field, value); }

    /// <summary>
    /// Text shown instead of an empty list of changes.
    /// </summary>
    public string? EmptyText { get; private set => Set(ref field, value); }

    /// <summary>
    /// Can selected operations be applied.
    /// </summary>
    public bool CanApply { get; private set => Set(ref field, value); }

    /// <summary>
    /// Waits until the preview corresponds to the current selection and operations.
    /// </summary>
    internal async Task WaitPreviewAsync()
    {
        while (_preview.IsActive)
        {
            _preview.Run();
            await _preview.Current;
        }
    }

    private void OnParametersChanged()
    {
        var operations = BulkOperationFactory.Create(Options, out var error);
        ErrorText = error;
        CanApply = operations.Count > 0 && error == null && Table.SelectedRows.Any();
        _preview.Request();
    }

    private async Task UpdatePreviewAsync(CancellationToken cancellationToken)
    {
        var operations = BulkOperationFactory.Create(Options, out _);
        var paths = Table.SelectedRows.Select(row => row.Path).ToArray();
        var preview = BulkPreview.Empty;

        if (CanApply)
        {
            // The copy is made here: the document must not be used by other threads
            var package = Document.Document.Package.Clone();
            preview = await Task.Run(() => BulkPreview.Create(package, paths, operations, _services), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
        }

        ShowPreview(preview, operations.Count > 0);
    }

    private void ShowPreview(BulkPreview preview, bool hasOperations)
    {
        Changes = PreviewRow.Create(preview.Changes);
        NotesText = string.Join(". ", preview.Notes);

        _changedItemsText = GetCounts(preview);
        PreviewText = _changedItemsText.Length > 0 ? $"{Loc.T("Изменится", "Will be changed")}: {_changedItemsText}" : Loc.T("Что изменится", "What will be changed");

        EmptyText = preview.Changes.Count > 0
            ? null
            : !hasOperations
                ? Loc.T(
                    "Отметьте вопросы в таблице и включите нужные операции справа. Здесь появится список изменений: пока вы не нажмёте «Применить», пакет не меняется.",
                    "Select questions in the table and turn on the required operations on the right. The list of changes will appear here: the package is not changed until you press Apply.")
                : ErrorText ?? (Table.SelectedRows.Any()
                    ? Loc.T("Выбранные операции ничего не меняют: всё уже так, как нужно", "Selected operations change nothing: everything is already as required")
                    : Loc.T("Не отмечено ни одного вопроса", "No questions are selected"));

        Table.ShowPrices(preview.Changes.Where(change => change.Property == Resources.Price).ToDictionary(change => change.Path, change => change.NewValue));
    }

    /// <summary>
    /// Gets numbers of changed items: "24 вопроса, 6 тем".
    /// </summary>
    private static string GetCounts(BulkPreview preview)
    {
        var counts = new List<string>();

        if (preview.QuestionCount > 0)
        {
            counts.Add(CountText.Questions(preview.QuestionCount));
        }

        if (preview.ThemeCount > 0)
        {
            counts.Add(CountText.Themes(preview.ThemeCount));
        }

        if (preview.RoundCount > 0)
        {
            counts.Add(CountText.Rounds(preview.RoundCount));
        }

        return string.Join(", ", counts);
    }

    #endregion

    /// <summary>
    /// Applies selected operations. The document gets a single undo step.
    /// </summary>
    public async Task ApplyAsync()
    {
        await WaitPreviewAsync();

        if (!CanApply || Changes.Count == 0)
        {
            return;
        }

        var selection = new BulkSelection(Document, Table.SelectedRows.Select(row => row.Item));
        var operations = BulkOperationFactory.Create(Options, out _);
        var changedItems = _changedItemsText;

        Change(() =>
        {
            BulkEditor.Apply(selection, operations);
            return $"{Loc.T("Готово. Изменено", "Done. Changed")}: {changedItems}";
        });

        // Operations are turned off: a repeated click must not multiply prices once more
        Options.Reset();
    }

    protected override void Dispose(bool disposing)
    {
        _preview.Dispose();
        base.Dispose(disposing);
    }
}
