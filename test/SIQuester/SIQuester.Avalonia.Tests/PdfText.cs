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

    [GeneratedRegex(@"<([0-9A-F]{4})> <([0-9A-F]{4})> <([0-9A-F]{4})>|<([0-9A-F]{4})> <([0-9A-F]+)>")]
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
                    var fonts = FontRegex().Matches(page).ToDictionary(match => match.Groups[1].Value, match => GetCharacters(objects, objects[match.Groups[2].Value]));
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

    private static Dictionary<int, string> GetCharacters(Dictionary<string, string> objects, string font)
    {
        var result = new Dictionary<int, string>();

        foreach (Match match in MapRegex().Matches(GetStream(objects, font, "ToUnicode")[60..].Replace("<0000> <FFFF>", "")))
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

        return result;
    }

    private static string GetText(string content, Dictionary<string, Dictionary<int, string>> fonts)
    {
        var text = new StringBuilder();
        Dictionary<int, string>? font = null;

        foreach (Match match in TextRegex().Matches(content))
        {
            if (match.Groups[1].Success)
            {
                font = fonts[match.Groups[1].Value];
            }
            else if (match.Groups[2].Success)
            {
                for (var i = 0; i < match.Groups[2].Length; i += 4)
                {
                    text.Append(font!.GetValueOrDefault(ParseHex(match.Groups[2].Value.Substring(i, 4)), "?"));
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
