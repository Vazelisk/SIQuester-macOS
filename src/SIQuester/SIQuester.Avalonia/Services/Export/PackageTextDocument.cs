using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.PlatformSpecific;
using System.ComponentModel;
using System.Net;
using System.Text;
using Utils;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Text of a package which can be saved in different formats.
/// </summary>
/// <param name="title">Document title.</param>
/// <param name="createText">Creates a usual or a detailed text.</param>
internal sealed class PackageTextDocument(string title, Func<bool, PackageText> createText) : IFlowDocumentWrapper, INotifyPropertyChanged
{
    private const string LineEnd = "\r\n";

    /// <summary>
    /// Longer names of printed files are cut: package names can be longer than a file name may be.
    /// </summary>
    private const int MaximumNameLength = 100;

    private enum Markup
    {
        None,
        Html,
        Rtf
    }

    private PackageText _text = createText(false);
    private bool _isDetailed;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Add everything that the text format does not contain, see <see cref="QuestionTextBuilder" />.
    /// </summary>
    public bool IsDetailed
    {
        get => _isDetailed;
        set
        {
            if (_isDetailed != value)
            {
                _isDetailed = value;
                _text = createText(value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
            }
        }
    }

    /// <summary>
    /// Text shown in the export dialog.
    /// </summary>
    public string Text => _text.ToString();

    /// <summary>
    /// Gets the object shown in the export dialog.
    /// </summary>
    public object GetDocument() => this;

    /// <summary>
    /// Saves the document to PDF: there is no XPS on macOS.
    /// </summary>
    public void ExportXps(string filename) => PdfTextWriter.Save(filename, title, _text.Lines);

    public void ExportDocx(string filename) => DocxWriter.Save(filename, title, _text.Lines);

    /// <summary>
    /// Writes the document through callbacks of the shared view model.
    /// </summary>
    /// <remarks>
    /// The view model writes texts to HTML and RTF as they are. Special characters are escaped here, otherwise a text like "a &lt; b" spoils the document.
    /// </remarks>
    public void WalkAndSave(
        string filename,
        Encoding encoding,
        Action<StreamWriter> onLineBreak,
        Action<StreamWriter, string> onText,
        Action<StreamWriter>? onHeader = null,
        Action<StreamWriter>? onFooter = null)
    {
        using var writer = new StreamWriter(filename, false, encoding) { NewLine = LineEnd };

        var header = onHeader != null ? Capture(onHeader) : "";
        var markup = header.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase) ? Markup.Html
            : header.StartsWith(@"{\rtf", StringComparison.Ordinal) ? Markup.Rtf
            : Markup.None;

        writer.Write(markup == Markup.Html ? FixHtmlHeader(header) : header);
        var isFirst = true;

        foreach (var line in _text.Lines)
        {
            if (!isFirst)
            {
                onLineBreak(writer);
            }

            isFirst = false;

            switch (markup)
            {
                case Markup.Html:
                    onText(writer, WebUtility.HtmlEncode(line));
                    break;

                case Markup.Rtf:
                    WriteRtfText(writer, line, onText);
                    break;

                default:
                    onText(writer, line);
                    break;
            }
        }

        onFooter?.Invoke(writer);
    }

    /// <summary>
    /// Creates a PDF and opens it in the default viewer, where it can be printed.
    /// </summary>
    /// <returns>False: the export dialog stays opened.</returns>
    public bool Print()
    {
        var folder = Path.Combine(Path.GetTempPath(), AppSettings.ProductName, "Print", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        // The viewer shows this name in its title
        var name = title[..Math.Min(title.Length, MaximumNameLength)].Trim();
        var fileName = Path.Combine(folder, MediaStorageViewModel.GetPortableName($"{name}.pdf"));

        ExportXps(fileName);
        Browser.Open(fileName);
        return false;
    }

    private static string Capture(Action<StreamWriter> write)
    {
        using var stream = new MemoryStream();

        using (var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true))
        {
            write(writer);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string FixHtmlHeader(string header)
    {
        const string titleStart = "<title>";
        const string titleEnd = "</title>";

        var start = header.IndexOf(titleStart, StringComparison.Ordinal) + titleStart.Length;
        var end = header.LastIndexOf(titleEnd, StringComparison.Ordinal);

        return start >= titleStart.Length && end >= start
            ? $"{header[..(start - titleStart.Length)]}<meta charset=\"utf-8\">{titleStart}{WebUtility.HtmlEncode(header[start..end])}{header[end..]}"
            : header;
    }

    /// <summary>
    /// Writes braces and characters which do not exist in the code page as RTF commands. Backslashes are escaped by the view model.
    /// </summary>
    private static void WriteRtfText(StreamWriter writer, string line, Action<StreamWriter, string> onText)
    {
        var start = 0;

        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];

            if (c is not ('{' or '}') && (c < 128 || writer.Encoding.GetString(writer.Encoding.GetBytes([c])) == c.ToString()))
            {
                continue;
            }

            if (i > start)
            {
                onText(writer, line[start..i]);
            }

            writer.Write(c is '{' or '}' ? $@"\{c}" : $@"\u{(short)c}?");
            start = i + 1;
        }

        if (start < line.Length)
        {
            onText(writer, line[start..]);
        }
    }
}
