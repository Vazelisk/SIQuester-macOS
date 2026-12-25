using SIPackages;
using SIQuester.Model;
using SIQuester.ViewModel.PlatformSpecific;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Converts a package to a text in one of the formats of the original editor.
/// </summary>
internal static class QuestionTextBuilder
{
    /// <summary>
    /// Creates a document which can be saved, printed and shown in the export dialog.
    /// </summary>
    public static IFlowDocumentWrapper Build(SIDocument document, ExportFormats format) =>
        new PackageTextDocument(document.Package.Name, isDetailed => BuildText(document, format, isDetailed));

    /// <summary>
    /// Creates the text of a package.
    /// </summary>
    /// <param name="document">Package.</param>
    /// <param name="format">Text format.</param>
    /// <param name="isDetailed">
    /// Add everything that formats of the original do not contain: question types, answer options, names of files etc.
    /// Without it questions which consist of pictures only look empty.
    /// </param>
    internal static PackageText BuildText(SIDocument document, ExportFormats format, bool isDetailed = false) =>
        format == ExportFormats.Db ? new DatabaseTextWriter(document, isDetailed).Write() : new DinabankTextWriter(document, isDetailed).Write();
}
