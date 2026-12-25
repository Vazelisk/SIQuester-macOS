using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Dialogs;

/// <summary>
/// Helps views of document dialogs: their shared view models do not provide the document.
/// </summary>
internal static class DocumentDialog
{
    /// <summary>
    /// Finds the document which shows the dialog.
    /// </summary>
    public static QDocument? FindDocument(object? dialog) =>
        dialog != null ? App.Current?.MainViewModel.DocList.OfType<QDocument>().FirstOrDefault(document => document.Dialog == dialog) : null;
}
