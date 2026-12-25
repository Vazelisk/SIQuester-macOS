using System.Globalization;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// File name divided into the name of a question and the number of a frame: "film01_2" is the second frame of "film01".
/// </summary>
/// <param name="Key">Name of the question. Empty when the file name consists of a number only.</param>
/// <param name="Frame">Number of the frame or null if there is no number in the name.</param>
internal readonly partial record struct FrameName(string Key, int? Frame)
{
    /// <summary>
    /// Bigger numbers are not frames: "Человек из стали (2013)" contains a year.
    /// </summary>
    private const int MaxFrame = 99;

    private const string FrameWord = "(?:кадр|кад|к|frame|fr|f|img|image|фото|картинка|photo|pic|scene|сцена|shot|part|часть|ч|v)";

    private static readonly char[] Separators = [' ', '_', '-', '–', '—', '.', ',', '#', '№', '\t'];

    /// <summary>
    /// "Титаник (2)", "01 [3]".
    /// </summary>
    [GeneratedRegex(@"^(?<key>.+?)\s*[\(\[](?<frame>\d{1,4})[\)\]]$", RegexOptions.CultureInvariant)]
    private static partial Regex BracketsPattern { get; }

    /// <summary>
    /// "film01_2", "1-2", "Титаник 3", "вопрос 3 кадр 2".
    /// </summary>
    [GeneratedRegex(@"^(?<key>.+?)[\s_\-–—.,#№]+(?:" + FrameWord + @"[\s_\-–—.#№]*)?(?<frame>\d{1,4})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SeparatorPattern { get; }

    /// <summary>
    /// "q3f2", "12кадр4".
    /// </summary>
    [GeneratedRegex(@"^(?<key>.*\d)" + FrameWord + @"(?<frame>\d{1,4})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WordPattern { get; }

    /// <summary>
    /// "01a", "film3-б".
    /// </summary>
    [GeneratedRegex(@"^(?<key>.*\d)[\s_\-–—.]*(?<letter>[a-zа-я])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LetterPattern { get; }

    /// <summary>
    /// "Титаник2".
    /// </summary>
    [GeneratedRegex(@"^(?<key>.*[^\d\s_\-–—.])(?<frame>\d{1,4})$", RegexOptions.CultureInvariant)]
    private static partial Regex AttachedPattern { get; }

    /// <summary>
    /// Divides a file name without extension.
    /// </summary>
    public static FrameName Parse(string title)
    {
        title = title.Trim();

        if (int.TryParse(title, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return number <= MaxFrame ? new FrameName("", number) : new FrameName(title, null);
        }

        foreach (var pattern in new[] { BracketsPattern, SeparatorPattern, WordPattern, AttachedPattern })
        {
            var match = pattern.Match(title);

            if (match.Success && int.Parse(match.Groups["frame"].Value, CultureInfo.InvariantCulture) is var frame && frame <= MaxFrame)
            {
                return new FrameName(match.Groups["key"].Value.TrimEnd(Separators), frame);
            }
        }

        var letterMatch = LetterPattern.Match(title);

        return letterMatch.Success
            ? new FrameName(letterMatch.Groups["key"].Value.TrimEnd(Separators), GetLetterIndex(letterMatch.Groups["letter"].Value[0]))
            : new FrameName(title, null);
    }

    private static int GetLetterIndex(char letter)
    {
        var lower = char.ToLowerInvariant(letter);
        return lower - (lower is >= 'a' and <= 'z' ? 'a' : 'а') + 1;
    }

    /// <summary>
    /// Do numbers of files with the same key look like numbers of frames: they start from the beginning and have no big gaps.
    /// </summary>
    /// <remarks>
    /// Finder numbers copies from the second one: "Рио", "Рио 2", "Рио 3".
    /// </remarks>
    public static bool IsSequence(IReadOnlyCollection<int?> frames)
    {
        var numbers = frames.OfType<int>().ToArray();

        if (frames.Count < 2 || numbers.Length == 0 || numbers.Length < frames.Count - (numbers.Min() == 2 ? 1 : 0))
        {
            return false;
        }

        var (first, last) = (numbers.Length < frames.Count ? 1 : numbers.Min(), numbers.Max());
        return first <= 1 && last - first + 1 <= frames.Count * 2;
    }
}
