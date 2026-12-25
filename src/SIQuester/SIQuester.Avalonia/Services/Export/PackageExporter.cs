using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.PlatformSpecific;
using System.Text;
using Utils;
using Resources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Describes where and how the document must be saved.
/// </summary>
/// <param name="FileName">Path to the file.</param>
/// <param name="FormatIndex">Format number, starts from 1: TXT, HTML, DOCX, RTF, PDF. See <see cref="ExportViewModel.ExportAsync" />.</param>
/// <param name="Encoding">Encoding of a text file.</param>
/// <param name="IsOpened">Open the file after saving.</param>
internal sealed record ExportTarget(string FileName, int FormatIndex, Encoding Encoding, bool IsOpened);

/// <summary>
/// Saves the text of a package and files used by its questions.
/// </summary>
/// <remarks>
/// The save command of the shared view model closes the dialog before the export, so nothing can be repeated after an error.
/// </remarks>
internal static class PackageExporter
{
    /// <summary>
    /// Name of the PDF file type.
    /// </summary>
    internal static string PdfFilesTitle => Loc.T("Документы PDF", "PDF documents");

    /// <summary>
    /// Asks for the format and the file name. Returns null if the user has cancelled the export. Replaced in tests.
    /// </summary>
    internal static Func<QDocument, ExportTarget?> TargetSelector { get; set; } = SelectTarget;

    private static ExportTarget? SelectTarget(QDocument document)
    {
        // The order of formats is defined by the view model
        var formats = new Dictionary<string, string>
        {
            [Resources.TextFiles] = "txt",
            [Resources.HtmlFiles] = "html",
            [Resources.DocxFiles] = "docx",
            [Resources.RtfFiles] = "rtf",
            [PdfFilesTitle] = "pdf"
        };

        string? fileName = document.FileName.Replace('.', '-');
        var formatIndex = 0;

        return PlatformManager.Instance.ShowExportUI(Resources.Export, formats, ref fileName, ref formatIndex, out var encoding, out var open)
            ? new ExportTarget(fileName, formatIndex, encoding, open)
            : null;
    }

    /// <summary>
    /// Exports the document. Files of questions are copied in background.
    /// </summary>
    public static async Task SaveAsync(ExportViewModel viewModel, ExportTarget target)
    {
        await viewModel.ExportAsync(target.FileName, target.FormatIndex, target.Encoding);

        if (target.IsOpened)
        {
            Browser.Open(target.FileName);
        }
    }
}
