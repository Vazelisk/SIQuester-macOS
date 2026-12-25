using System.Text;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Detects encoding of text files: spreadsheets save CSV files in different ones.
/// </summary>
internal static class TextDecoder
{
    private const int Windows1251 = 1251;
    private const int MacCyrillic = 10007;
    private const int Dos866 = 866;
    private const int Koi8 = 20866;

    private const string UsualSymbols = "«»—–„“”‘’…№§©®°±·•€\u00A0";

    /// <summary>
    /// Encodings that can be selected by the user: key and encoding.
    /// </summary>
    public static IReadOnlyDictionary<string, Encoding> Encodings { get; } = CreateEncodings();

    private static Dictionary<string, Encoding> CreateEncodings()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        return new Dictionary<string, Encoding>
        {
            ["utf-8"] = new UTF8Encoding(false),
            ["utf-16"] = Encoding.Unicode,
            ["utf-16BE"] = Encoding.BigEndianUnicode,
            ["windows-1251"] = Encoding.GetEncoding(Windows1251),
            ["x-mac-cyrillic"] = Encoding.GetEncoding(MacCyrillic),
            ["cp866"] = Encoding.GetEncoding(Dos866),
            ["koi8-r"] = Encoding.GetEncoding(Koi8),
        };
    }

    /// <summary>
    /// Detects encoding and returns its key in <see cref="Encodings" />.
    /// </summary>
    public static string Detect(byte[] data)
    {
        if (data.AsSpan().StartsWith(Encoding.UTF8.Preamble))
        {
            return "utf-8";
        }

        if (data.AsSpan().StartsWith(Encoding.Unicode.Preamble))
        {
            return "utf-16";
        }

        if (data.AsSpan().StartsWith(Encoding.BigEndianUnicode.Preamble))
        {
            return "utf-16BE";
        }

        if (DetectUtf16(data) is { } utf16)
        {
            return utf16;
        }

        if (IsUtf8(data))
        {
            return "utf-8";
        }

        return new[] { "windows-1251", "x-mac-cyrillic", "cp866", "koi8-r" }.MaxBy(key => GetRussianTextScore(Encodings[key].GetString(data)))!;
    }

    /// <summary>
    /// Converts bytes to text. The byte order mark is removed.
    /// </summary>
    public static string Decode(byte[] data, string encodingKey) => Encodings[encodingKey].GetString(data).TrimStart('\uFEFF');

    /// <summary>
    /// UTF-16 without a byte order mark: every second byte is the number of a Unicode block (0 for Latin, 4 for Cyrillic).
    /// </summary>
    private static string? DetectUtf16(byte[] data)
    {
        var pairCount = Math.Min(data.Length, 4096) / 2;

        if (pairCount < 2 || data.Length % 2 != 0)
        {
            return null;
        }

        var (even, odd) = (0, 0);

        for (var i = 0; i < pairCount; i++)
        {
            even += data[2 * i] is 0 or 4 ? 1 : 0;
            odd += data[2 * i + 1] is 0 or 4 ? 1 : 0;
        }

        return odd > pairCount * 0.8 && even < pairCount * 0.2 ? "utf-16" : even > pairCount * 0.8 && odd < pairCount * 0.2 ? "utf-16BE" : null;
    }

    private static bool IsUtf8(byte[] data)
    {
        try
        {
            new UTF8Encoding(false, true).GetCharCount(data);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    /// <summary>
    /// Estimates how much the text looks like a Russian one: letters are mostly in lower case, capitals stand at the beginning of words.
    /// </summary>
    private static int GetRussianTextScore(string text)
    {
        var score = 0;
        var previous = ' ';

        foreach (var c in text)
        {
            score += c switch
            {
                <= '\u007F' => 0,
                >= 'а' and <= 'я' or 'ё' => 2,
                >= 'А' and <= 'Я' or 'Ё' => char.IsLower(previous) ? -4 : 1,
                _ when UsualSymbols.Contains(c) => 0,
                _ => -3
            };

            previous = c;
        }

        return score;
    }
}
