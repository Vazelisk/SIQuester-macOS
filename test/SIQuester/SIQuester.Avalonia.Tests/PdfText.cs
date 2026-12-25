using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Extracts the text from PDF files created by the editor. Does not support other files.
/// </summary>
internal static partial class PdfText
{
    /// <summary>
    /// Font of the file.
    /// </summary>
    /// <param name="Characters">Texts of glyphs by their codes.</param>
    /// <param name="CodeLength">Number of hexadecimal digits in a code. Fonts with other outlines than TrueType are embedded with short codes: on a Mac they are used for Japanese.</param>
    private sealed record Font(Dictionary<int, string> Characters, int CodeLength);

    [GeneratedRegex(@"(\d+) 0 obj\n(.*?)\nendobj", RegexOptions.Singleline)]
    private static partial Regex ObjectRegex();

    [GeneratedRegex(@"stream\r?\n(.*?)\r?\nendstream", RegexOptions.Singleline)]
    private static partial Regex StreamRegex();

    [GeneratedRegex(@"^<</Type /Page\s")]
    private static partial Regex PageRegex();

    [GeneratedRegex(@"/(F\d+) (\d+) 0 R")]
    private static partial Regex FontRegex();

    [GeneratedRegex(@"/(F\d+) [\d.]+ Tf|<([0-9A-F]+)>|\bET\b")]
    private static partial Regex TextRegex();

    [GeneratedRegex(@"<([0-9A-F]{2,4})> <([0-9A-F]{2,4})> <([0-9A-F]{4})>|<([0-9A-F]{2,4})> <([0-9A-F]+)>")]
    private static partial Regex MapRegex();

    /// <summary>
    /// Gets texts of pages. Every drawn text is a line.
    /// </summary>
    public static string[] GetPages(string file)
    {
        var data = Encoding.Latin1.GetString(File.ReadAllBytes(file));
        var objects = ObjectRegex().Matches(data).ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value);

        return
        [
            .. objects.Values
                .Where(item => PageRegex().IsMatch(item))
                .Select(page =>
                {
                    var fonts = FontRegex().Matches(page).ToDictionary(match => match.Groups[1].Value, match => GetFont(objects, objects[match.Groups[2].Value]));
                    return GetText(GetStream(objects, page, "Contents"), fonts);
                })
        ];
    }

    private static string GetStream(Dictionary<string, string> objects, string owner, string property)
    {
        var id = Regex.Match(owner, $@"/{property} (\d+) 0 R").Groups[1].Value;
        var data = Encoding.Latin1.GetBytes(StreamRegex().Match(objects[id]).Groups[1].Value);
        using var stream = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
        using var reader = new StreamReader(stream, Encoding.Latin1);
        return reader.ReadToEnd();
    }

    private static Font GetFont(Dictionary<string, string> objects, string font)
    {
        var result = new Dictionary<int, string>();
        var map = GetStream(objects, font, "ToUnicode")[60..];

        foreach (Match match in MapRegex().Matches(map.Replace("<0000> <FFFF>", "").Replace("<00> <FF>", "")))
        {
            if (match.Groups[1].Success)
            {
                var start = ParseHex(match.Groups[1].Value);

                for (var i = start; i <= ParseHex(match.Groups[2].Value); i++)
                {
                    result[i] = ((char)(ParseHex(match.Groups[3].Value) + i - start)).ToString();
                }
            }
            else
            {
                result[ParseHex(match.Groups[4].Value)] = Encoding.BigEndianUnicode.GetString(Convert.FromHexString(match.Groups[5].Value));
            }
        }

        return new Font(result, font.Contains("/Type3", StringComparison.Ordinal) ? 2 : 4);
    }

    private static string GetText(string content, Dictionary<string, Font> fonts)
    {
        var text = new StringBuilder();
        Font? font = null;

        foreach (Match match in TextRegex().Matches(content))
        {
            if (match.Groups[1].Success)
            {
                font = fonts[match.Groups[1].Value];
            }
            else if (match.Groups[2].Success && font != null)
            {
                for (var i = 0; i < match.Groups[2].Length; i += font.CodeLength)
                {
                    text.Append(font.Characters.GetValueOrDefault(ParseHex(match.Groups[2].Value.Substring(i, font.CodeLength)), "?"));
                }
            }
            else
            {
                text.Append('\n');
            }
        }

        return text.ToString();
    }

    private static int ParseHex(string text) => int.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
}
