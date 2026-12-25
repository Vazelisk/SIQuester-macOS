using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Workspaces.TextImport;
using SIQuester.ViewModel.PlatformSpecific;
using System.Text;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Writes tables to files.
/// </summary>
internal static class TableFile
{
    public const string Extension = "csv";

    /// <summary>
    /// Delimiter of cells: spreadsheets with Russian settings expect a semicolon, others recognize it.
    /// </summary>
    public const char Delimiter = ';';

    /// <summary>
    /// Documents of office applications. Their text can be only copied.
    /// </summary>
    private static readonly string[] DocumentExtensions = [".xlsx", ".xls", ".numbers", ".ods", ".docx", ".doc", ".pages", ".odt", ".rtf", ".pdf"];

    /// <summary>
    /// Is it a document which cannot be read as a text or a table.
    /// </summary>
    public static bool IsDocument(string path) => DocumentExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Reads a text file. Pictures, archives and documents with a wrong extension are refused with a message.
    /// </summary>
    /// <returns>Content of the file or null if it is not a text.</returns>
    public static async Task<byte[]?> TryReadTextAsync(string path)
    {
        var data = await File.ReadAllBytesAsync(path);

        if (SourceTextModel.IsText(TextDecoder.Decode(data, TextDecoder.Detect(data))))
        {
            return data;
        }

        PlatformManager.Instance.Inform(string.Format(
            Loc.T("«{0}» — не текст и не таблица. Выберите файл TXT, CSV или TSV", "\"{0}\" is neither a text nor a table. Select a TXT, CSV or TSV file"),
            Path.GetFileName(path)), true);

        return null;
    }

    /// <summary>
    /// Writes a table so that it is opened correctly by Numbers and Excel: the byte order mark tells them that the encoding is UTF-8.
    /// </summary>
    public static void Save(string path, IEnumerable<IReadOnlyList<string>> rows) => File.WriteAllText(path, DelimitedText.Write(rows, Delimiter), new UTF8Encoding(true));
}
