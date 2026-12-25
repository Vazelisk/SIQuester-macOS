using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Gets film titles from names of video files: "Рио.RIO.2011.BDRip.1080p.mkv" contains "Рио" and "RIO".
/// </summary>
internal static partial class FilmTitle
{
    /// <summary>
    /// The first public film show took place in 1895.
    /// </summary>
    private const int FirstFilmYear = 1895;

    /// <summary>
    /// Shorter texts are contained in many titles by accident.
    /// </summary>
    private const int MinPartLength = 5;

    /// <summary>
    /// Words after which there is no title any more. Words which can be a part of a title ("Extended", "Web") are not included.
    /// </summary>
    private const string Tags =
        @"\d{3,4}[pi]|[248]k|uhd|f?hd|hdr(?:10)?\+?|sdr|dolby ?vision|(?:b[dr]|dvd|web|web-?dl|hd|hdtv|sat|tv|ts|vhs|cam|dvb|ld|vod)-?rip|blu-?ray|b(?:lu)?d-?remux|"
        + @"remux|web-?dl(?:rip)?|hdtv|dvd(?:-?(?:[59r]|scr|video))?|camrip|telesync|telecine|[xh]\.? ?26[3-6]|hevc|avc|xvid|divx|av1|vp9|(?:8|10)-?bits?|"
        + @"aac|e?-?ac-?3|ddp?(?:[ .]?[257][ .][01])?|dts(?:-?(?:hd|x|es|ma))?|truehd|atmos|flac|mp3|[257]\.1|"
        + @"[adlm]vo|dub(?:bed)?|multi|rus|eng|ukr|repack|remastered|unrated|imax edition|open ?matte|director'?s cut|theatrical cut|extended (?:cut|edition)|"
        + @"amzn|nf|dsnp|hmax|itunes|"
        + @"лицензия|дубляж|дублированный|многоголосый|режиссерская версия|режиссёрская версия|расширенная версия|полная версия|театральная версия|ремастер(?:инг)?|трейлер|trailer";

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:" + Tags + @")(?![\p{L}\p{N}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern { get; }

    [GeneratedRegex(@"(?<!\d)(?:18|19|20)\d{2}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex YearPattern { get; }

    /// <summary>
    /// "1920x1080" does not contain a year.
    /// </summary>
    [GeneratedRegex(@"(?<!\d)\d{3,4}\s?[xх×*]\s?\d{3,4}(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ResolutionPattern { get; }

    /// <summary>
    /// "R.I.P.D.", "S.W.A.T.": dots between single letters belong to the title.
    /// </summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:\p{Lu}\.){2,}(?:\p{Lu}(?![\p{L}\p{N}]))?", RegexOptions.CultureInvariant)]
    private static partial Regex AcronymPattern { get; }

    [GeneratedRegex(@"\[[^\]]*\]|\{[^}]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex SquareBracketsPattern { get; }

    [GeneratedRegex(@"\((?<text>[^)]*)\)", RegexOptions.CultureInvariant)]
    private static partial Regex BracketsPattern { get; }

    /// <summary>
    /// Finder shows a slash in names of files as is, but the file system stores it as a colon.
    /// </summary>
    [GeneratedRegex(@"\s+[-–—|=~:/]+\s+|\s*[()]\s*", RegexOptions.CultureInvariant)]
    private static partial Regex SeparatorPattern { get; }

    /// <summary>
    /// "01. Рио", "3) RIO".
    /// </summary>
    [GeneratedRegex(@"^\d{1,3}[.)]\s+(?=\S)", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern { get; }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex SpacePattern { get; }

    /// <summary>
    /// Gets titles from the file name. The Russian title goes first.
    /// </summary>
    /// <param name="fileName">Name of a video file with or without extension.</param>
    /// <returns>One or two titles.</returns>
    public static IReadOnlyList<string> Parse(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName).Normalize(NormalizationForm.FormC);
        var text = NumberPattern.Replace(SplitWords(name), "");

        text = SquareBracketsPattern.Replace(text, " ");
        text = RemoveReleaseInformation(text);

        var titles = Split(text).Select(CleanUp).Where(title => title.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        if (titles.Count == 0)
        {
            return [name.Trim()]; // The whole name looks like technical information
        }

        return [.. titles.OrderByDescending(HasCyrillic)];
    }

    /// <summary>
    /// Gets the year of the film from the file name. It distinguishes films with the same title.
    /// </summary>
    public static int? GetYear(string fileName)
    {
        var text = ResolutionPattern.Replace(NumberPattern.Replace(SplitWords(Path.GetFileNameWithoutExtension(fileName)), ""), " ");
        return YearPattern.Matches(text).LastOrDefault(match => match.Index > 0 && IsYear(match.Value)) is { } year ? int.Parse(year.Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>
    /// "Рио - RIO", "Рио _ RIO", "Рио (RIO)".
    /// </summary>
    [GeneratedRegex(@"\s[-–—|=~_]\s|\([^)]*[a-zA-Z]{2}", RegexOptions.CultureInvariant)]
    private static partial Regex PairPattern { get; }

    /// <summary>
    /// Does the name contain technical information or two titles, so it must be parsed to get an answer.
    /// </summary>
    /// <remarks>
    /// Names of other things are kept as they are: "Группа Queen", "Москва 2018".
    /// </remarks>
    public static bool IsComplex(string name) => TagPattern.IsMatch(SplitWords(name)) || PairPattern.IsMatch(name) && Parse($"{name}.jpg").Count > 1;

    /// <summary>
    /// Replaces dots and underscores by spaces.
    /// </summary>
    private static string SplitWords(string name)
    {
        const char dot = '\u0001';

        name = AcronymPattern.Replace(name, match => match.Value.TrimEnd('.').Replace('.', dot) + (match.Value.EndsWith('.') ? $"{dot} " : ""));
        name = name.Replace('_', ' ');

        // "Mr. Nobody" is an ordinary text, but "Mr.Nobody.2009" is not
        name = name.Contains(' ') ? DotInsideWordsPattern.Replace(name, " ") : name.Replace('.', ' ');
        return SpacePattern.Replace(name.Replace(dot, '.'), " ").Trim();
    }

    [GeneratedRegex(@"(?<=[\p{L}\p{N})\]])\.(?=[\p{L}\p{N}(\[])(?!(?<=\d\.)\d)", RegexOptions.CultureInvariant)]
    private static partial Regex DotInsideWordsPattern { get; }

    /// <summary>
    /// Cuts everything after the title: year, quality, translation, release group.
    /// </summary>
    private static string RemoveReleaseInformation(string text)
    {
        var tag = TagPattern.Matches(text).FirstOrDefault(match => match.Index > 0);
        var title = tag == null ? text : text[..tag.Index];

        // The last number can be a year of release: "Blade Runner 2049 2017", "2012 (2009)", "1917 2019". A title cannot consist of nothing
        var year = YearPattern.Matches(title).LastOrDefault(match => match.Index > 0 && IsYear(match.Value));

        return year == null ? title : title[..year.Index];
    }

    private static bool IsYear(string text) =>
        int.Parse(text, CultureInfo.InvariantCulture) is var year && year >= FirstFilmYear && year <= DateTime.Now.Year + 1;

    /// <summary>
    /// Divides a text into the Russian and the original title.
    /// </summary>
    private static IEnumerable<string> Split(string text)
    {
        // A bracket which has been opened before the year
        text = BracketsPattern.IsMatch(text) ? text : text.Replace('(', ' ').Replace(')', ' ');

        var parts = SeparatorPattern.Split(text).Where(part => part.Trim().Length > 0).ToArray();

        // "Миссия невыполнима - Последствия" is a single title, "Человек из стали - Man of Steel" are two titles
        var groups = new List<(bool? IsCyrillic, string Text)>();

        foreach (var part in parts)
        {
            foreach (var (isCyrillic, words) in SplitByAlphabet(part))
            {
                if (groups.Count > 0 && (isCyrillic == null || groups[^1].IsCyrillic == null || groups[^1].IsCyrillic == isCyrillic))
                {
                    var separator = words == part.Trim() ? " - " : " ";
                    groups[^1] = (groups[^1].IsCyrillic ?? isCyrillic, groups[^1].Text + separator + words);
                }
                else
                {
                    groups.Add((isCyrillic, words));
                }
            }
        }

        // Alphabets alternate: it is not a pair of titles ("Очень страшное кино XXX")
        return groups.Count <= 2 ? groups.Select(group => group.Text) : [string.Join(' ', groups.Select(group => group.Text))];
    }

    /// <summary>
    /// Divides words into groups with the same alphabet. Numbers belong to the words before them.
    /// </summary>
    private static List<(bool? IsCyrillic, string Text)> SplitByAlphabet(string text)
    {
        var result = new List<(bool? IsCyrillic, string Text)>();

        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            bool? isCyrillic = HasCyrillic(word) ? true : word.Any(char.IsLetter) && !IsRomanNumber(word) ? false : null;

            if (result.Count > 0 && (isCyrillic == null || result[^1].IsCyrillic == null || result[^1].IsCyrillic == isCyrillic))
            {
                result[^1] = (result[^1].IsCyrillic ?? isCyrillic, $"{result[^1].Text} {word}");
            }
            else
            {
                result.Add((isCyrillic, word));
            }
        }

        return result;
    }

    /// <summary>
    /// "Рокки IV" is a single title.
    /// </summary>
    private static bool IsRomanNumber(string word) => word.All("IVX".Contains);

    /// <summary>
    /// Is the text written in Russian.
    /// </summary>
    public static bool HasCyrillic(string text) => text.Any(c => c is >= '\u0400' and <= '\u04FF');

    private static string CleanUp(string title)
    {
        title = SpacePattern.Replace(title, " ").Trim(' ', '-', '–', '—', ',', ';', ':', '+', '=', '|', '~', '&', '#', '\'', '"');

        // Dots at the end are kept only in "R.I.P.D." and "Мистер и миссис..."
        title = title.EndsWith('.') && !title.EndsWith("..", StringComparison.Ordinal) && title.Count(c => c == '.') == 1 ? title[..^1] : title;

        return title.Length > 0 && title.Any(char.IsLetter) && !title.Any(char.IsUpper) ? char.ToUpper(title[0], CultureInfo.InvariantCulture) + title[1..] : title;
    }

    /// <summary>
    /// Gets letters and digits of the title: titles written in different ways become equal.
    /// </summary>
    public static string GetKey(string title)
    {
        var text = BracketsPattern.Replace(title, match => match.Index > 0 && YearPattern.IsMatch(match.Value) ? "" : match.Value);
        return string.Concat(text.Normalize(NormalizationForm.FormC).ToLowerInvariant().Replace('ё', 'е').Where(c => char.IsLetterOrDigit(c) && c is not ('\u02BB' or '\u02BC'))); // Uzbek apostrophes
    }

    /// <summary>
    /// Finds an item with the same title for every film. One item is used only once.
    /// </summary>
    /// <param name="films">Titles of every film.</param>
    /// <param name="items">Titles of every item: a line of a list or a name of a file.</param>
    /// <returns>Indexes of items or -1.</returns>
    public static int[] Match(IReadOnlyList<IReadOnlyList<string>> films, IReadOnlyList<IReadOnlyList<string>> items)
    {
        var filmKeys = films.Select(GetKeys).ToArray();
        var itemKeys = items.Select(GetKeys).ToArray();
        var result = Enumerable.Repeat(-1, films.Count).ToArray();
        var free = Enumerable.Range(0, items.Count).ToHashSet();

        // Equal titles are more important than similar ones: "Чужой" must not take the line of "Чужой против Хищника"
        foreach (var isEqual in new Func<string, string, bool>[] { string.Equals, HasSamePart })
        {
            for (var film = 0; film < result.Length; film++)
            {
                if (result[film] < 0)
                {
                    result[film] = free.Order().FirstOrDefault(item => itemKeys[item].Any(key => filmKeys[film].Any(filmKey => isEqual(filmKey, key))), -1);
                    free.Remove(result[film]);
                }
            }
        }

        return result;
    }

    private static string[] GetKeys(IReadOnlyList<string> titles) => [.. titles.Select(GetKey).Where(key => key.Length > 0)];

    private static bool HasSamePart(string first, string second) =>
        Math.Min(first.Length, second.Length) >= MinPartLength && (first.Contains(second, StringComparison.Ordinal) || second.Contains(first, StringComparison.Ordinal));
}
