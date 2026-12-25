using System.IO.Compression;
using System.Text;
using System.Xml;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Creates Microsoft Word documents which consist of simple paragraphs.
/// </summary>
internal static class DocxWriter
{
    private const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string FontName = "Times New Roman";

    /// <summary>
    /// Font size in half-points.
    /// </summary>
    private const string FontSize = "24";

    private const string ContentTypes =
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/><Override PartName="/docProps/core.xml" ContentType="application/vnd.openxmlformats-package.core-properties+xml"/></Types>
        """;

    private const string Relationships =
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties" Target="docProps/core.xml"/></Relationships>
        """;

    /// <summary>
    /// Saves lines as paragraphs.
    /// </summary>
    public static void Save(string fileName, string title, IEnumerable<string> lines)
    {
        using var stream = File.Create(fileName);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

        WriteText(archive, "[Content_Types].xml", ContentTypes);
        WriteText(archive, "_rels/.rels", Relationships);
        WriteXml(archive, "docProps/core.xml", writer => WriteProperties(writer, title));
        WriteXml(archive, "word/document.xml", writer => WriteDocument(writer, lines));
    }

    private static void WriteText(ZipArchive archive, string name, string text)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(text);
    }

    private static void WriteXml(ZipArchive archive, string name, Action<XmlWriter> write)
    {
        using var stream = archive.CreateEntry(name).Open();
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        writer.WriteStartDocument(true);
        write(writer);
        writer.WriteEndDocument();
    }

    private static void WriteProperties(XmlWriter writer, string title)
    {
        writer.WriteStartElement("cp", "coreProperties", "http://schemas.openxmlformats.org/package/2006/metadata/core-properties");
        writer.WriteElementString("dc", "title", "http://purl.org/dc/elements/1.1/", RemoveInvalidCharacters(title));
        writer.WriteEndElement();
    }

    private static void WriteDocument(XmlWriter writer, IEnumerable<string> lines)
    {
        writer.WriteStartElement("w", "document", WordNamespace);
        writer.WriteStartElement("body", WordNamespace);

        foreach (var line in lines)
        {
            writer.WriteStartElement("p", WordNamespace);

            if (line.Length > 0)
            {
                writer.WriteStartElement("r", WordNamespace);
                WriteFont(writer);

                writer.WriteStartElement("t", WordNamespace);
                writer.WriteAttributeString("xml", "space", null, "preserve");
                writer.WriteString(RemoveInvalidCharacters(line));
                writer.WriteEndElement();

                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        WritePageSettings(writer);
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void WriteFont(XmlWriter writer)
    {
        writer.WriteStartElement("rPr", WordNamespace);
        writer.WriteStartElement("rFonts", WordNamespace);

        foreach (var name in new[] { "ascii", "hAnsi", "cs" })
        {
            writer.WriteAttributeString("w", name, WordNamespace, FontName);
        }

        writer.WriteEndElement();
        WriteElement(writer, "sz", ("val", FontSize));
        WriteElement(writer, "szCs", ("val", FontSize));
        writer.WriteEndElement();
    }

    /// <summary>
    /// A4 page with margins of two centimeters. The unit is 1/20 of a point.
    /// </summary>
    private static void WritePageSettings(XmlWriter writer)
    {
        writer.WriteStartElement("sectPr", WordNamespace);
        WriteElement(writer, "pgSz", ("w", "11906"), ("h", "16838"));
        WriteElement(writer, "pgMar", ("top", "1134"), ("right", "1134"), ("bottom", "1134"), ("left", "1134"), ("header", "709"), ("footer", "709"), ("gutter", "0"));
        writer.WriteEndElement();
    }

    private static void WriteElement(XmlWriter writer, string name, params (string Name, string Value)[] attributes)
    {
        writer.WriteStartElement(name, WordNamespace);

        foreach (var (attributeName, value) in attributes)
        {
            writer.WriteAttributeString("w", attributeName, WordNamespace, value);
        }

        writer.WriteEndElement();
    }

    private static string RemoveInvalidCharacters(string text)
    {
        var result = new StringBuilder(text.Length);

        for (var i = 0; i < text.Length; i++)
        {
            if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i]))
            {
                result.Append(text[i]).Append(text[++i]);
            }
            else if (XmlConvert.IsXmlChar(text[i]))
            {
                result.Append(text[i]);
            }
        }

        return result.ToString();
    }
}
