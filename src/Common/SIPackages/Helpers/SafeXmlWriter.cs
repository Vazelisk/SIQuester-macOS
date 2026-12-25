using System.Text;
using System.Xml;

namespace SIPackages.Helpers;

/// <summary>
/// Removes characters that are not allowed in XML from the written text.
/// </summary>
/// <remarks>
/// Such characters are invisible and come with a text pasted from other applications (e.g. U+000B is a line break in office documents).
/// Without this filter a single character made it impossible to save a package.
/// </remarks>
public sealed class SafeXmlWriter : XmlWriter
{
    private readonly XmlWriter _writer;

    private SafeXmlWriter(XmlWriter writer) => _writer = writer;

    /// <summary>
    /// Creates a writer over the stream.
    /// </summary>
    /// <param name="stream">Target stream.</param>
    public static new XmlWriter Create(Stream stream) => new SafeXmlWriter(XmlWriter.Create(stream));

    /// <summary>
    /// Creates a writer over the string builder.
    /// </summary>
    /// <param name="stringBuilder">Target string builder.</param>
    /// <param name="settings">Writer settings.</param>
    public static new XmlWriter Create(StringBuilder stringBuilder, XmlWriterSettings? settings) =>
        new SafeXmlWriter(XmlWriter.Create(stringBuilder, settings));

    /// <summary>
    /// Removes characters that are not allowed in XML. Vertical tabs and form feeds are replaced with line breaks.
    /// </summary>
    /// <param name="text">Text to process.</param>
    public static string? RemoveInvalidCharacters(string? text)
    {
        if (text == null)
        {
            return null;
        }

        var validLength = GetValidLength(text, 0);

        if (validLength == text.Length)
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        var position = 0;

        while (true)
        {
            result.Append(text, position, validLength);
            position += validLength;

            if (position >= text.Length)
            {
                return result.ToString();
            }

            if (text[position] is '\v' or '\f')
            {
                result.Append('\n');
            }

            position++;
            validLength = GetValidLength(text, position);
        }
    }

    private static int GetValidLength(string text, int start)
    {
        var position = start;

        while (position < text.Length)
        {
            if (XmlConvert.IsXmlChar(text[position]))
            {
                position++;
            }
            else if (position + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[position + 1], text[position]))
            {
                position += 2;
            }
            else
            {
                break;
            }
        }

        return position - start;
    }

    /// <inheritdoc />
    public override XmlWriterSettings? Settings => _writer.Settings;

    /// <inheritdoc />
    public override WriteState WriteState => _writer.WriteState;

    /// <inheritdoc />
    public override XmlSpace XmlSpace => _writer.XmlSpace;

    /// <inheritdoc />
    public override string? XmlLang => _writer.XmlLang;

    /// <inheritdoc />
    public override void Flush() => _writer.Flush();

    /// <inheritdoc />
    public override string? LookupPrefix(string ns) => _writer.LookupPrefix(ns);

    /// <inheritdoc />
    public override void WriteBase64(byte[] buffer, int index, int count) => _writer.WriteBase64(buffer, index, count);

    /// <inheritdoc />
    public override void WriteCData(string? text) => _writer.WriteCData(RemoveInvalidCharacters(text));

    /// <inheritdoc />
    public override void WriteCharEntity(char ch) => _writer.WriteCharEntity(ch);

    /// <inheritdoc />
    public override void WriteChars(char[] buffer, int index, int count) => WriteString(new string(buffer, index, count));

    /// <inheritdoc />
    public override void WriteComment(string? text) => _writer.WriteComment(RemoveInvalidCharacters(text));

    /// <inheritdoc />
    public override void WriteDocType(string name, string? pubid, string? sysid, string? subset) => _writer.WriteDocType(name, pubid, sysid, subset);

    /// <inheritdoc />
    public override void WriteEndAttribute() => _writer.WriteEndAttribute();

    /// <inheritdoc />
    public override void WriteEndDocument() => _writer.WriteEndDocument();

    /// <inheritdoc />
    public override void WriteEndElement() => _writer.WriteEndElement();

    /// <inheritdoc />
    public override void WriteEntityRef(string name) => _writer.WriteEntityRef(name);

    /// <inheritdoc />
    public override void WriteFullEndElement() => _writer.WriteFullEndElement();

    /// <inheritdoc />
    public override void WriteProcessingInstruction(string name, string? text) => _writer.WriteProcessingInstruction(name, RemoveInvalidCharacters(text));

    /// <inheritdoc />
    public override void WriteRaw(char[] buffer, int index, int count) => _writer.WriteRaw(buffer, index, count);

    /// <inheritdoc />
    public override void WriteRaw(string data) => _writer.WriteRaw(data);

    /// <inheritdoc />
    public override void WriteStartAttribute(string? prefix, string localName, string? ns) => _writer.WriteStartAttribute(prefix, localName, ns);

    /// <inheritdoc />
    public override void WriteStartDocument() => _writer.WriteStartDocument();

    /// <inheritdoc />
    public override void WriteStartDocument(bool standalone) => _writer.WriteStartDocument(standalone);

    /// <inheritdoc />
    public override void WriteStartElement(string? prefix, string localName, string? ns) => _writer.WriteStartElement(prefix, localName, ns);

    /// <inheritdoc />
    public override void WriteString(string? text) => _writer.WriteString(RemoveInvalidCharacters(text));

    /// <inheritdoc />
    public override void WriteSurrogateCharEntity(char lowChar, char highChar) => _writer.WriteSurrogateCharEntity(lowChar, highChar);

    /// <inheritdoc />
    public override void WriteWhitespace(string? ws) => _writer.WriteWhitespace(ws);

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _writer.Dispose();
        }

        base.Dispose(disposing);
    }
}
