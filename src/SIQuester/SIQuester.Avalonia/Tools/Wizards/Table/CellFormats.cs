using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Converts values of table cells to values of a package and back.
/// </summary>
internal static partial class CellFormats
{
    /// <summary>
    /// Separator between items of one cell.
    /// </summary>
    private const string ItemSeparator = "; ";

    /// <summary>
    /// Starts an item of a list. Used when items contain separators themselves.
    /// </summary>
    private const string ItemStart = "[[]]";

    private const string EscapedItemStart = "\\[[]]";

    private static readonly string[] EmptyPriceNames = ["пустой", "пусто", "empty", "-1"];
    private static readonly string[] OwnPriceNames = ["цена вопроса", "question price"];

    [GeneratedRegex(@"[\s\u00A0\u202F\u2009']|₽|\$|€|руб\.?|очк\p{L}*|балл\p{L}*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PriceDecoration { get; }

    /// <summary>
    /// "1 000" and "1,000" are written by spreadsheets for one thousand.
    /// </summary>
    [GeneratedRegex(@"^\d{1,3}(?:[.,]\d{3})+$")]
    private static partial Regex ThousandsPattern { get; }

    [GeneratedRegex(@"^(?<value>\d+(?:[.,]\d+)?)\s*(?:с|сек|секунд\p{L}*|s|sec|second\p{L}*)?\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecondsPattern { get; }

    [GeneratedRegex(@"^\s*(?<min>\d+)\s*(?:-|–|—|;|\.\.)\s*(?<max>\d+)\s*(?:/\s*(?<step>\d+))?\s*$")]
    private static partial Regex NumberSetPattern { get; }

    [GeneratedRegex(@"(?<!\\)\[\[\]\]")]
    private static partial Regex ItemStartPattern { get; }

    #region Texts

    /// <summary>
    /// Gets a text in the form in which it is stored in packages. Spaces and empty lines at the ends have no meaning, tables are full of them.
    /// </summary>
    public static string NormalizeText(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();

    /// <summary>
    /// Gets a name of a round, a theme or a package. It is written in one line: the game cannot show line breaks in names.
    /// </summary>
    public static string NormalizeName(string text) =>
        string.Join(' ', text.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>
    /// Writes a fraction with the decimal separator of the interface language: "1.5" would become a date in a Russian spreadsheet.
    /// </summary>
    private static string FormatFraction(string number) => Loc.IsRussian ? number.Replace('.', ',') : number;

    #endregion

    #region Prices

    /// <summary>
    /// Reads a price: "100", "1 000", "200 ₽", "(пустой)".
    /// </summary>
    public static bool TryParsePrice(string text, out int price)
    {
        var value = text.Trim();

        if (EmptyPriceNames.Contains(value.Trim('(', ')'), StringComparer.OrdinalIgnoreCase))
        {
            price = Question.InvalidPrice;
            return true;
        }

        value = PriceDecoration.Replace(value, "");
        value = ThousandsPattern.IsMatch(value) ? value.Replace(",", "").Replace(".", "") : value.Replace(',', '.');

        if (decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) && number <= int.MaxValue && number == decimal.Truncate(number))
        {
            price = (int)number;
            return true;
        }

        price = 0;
        return false;
    }

    public static string FormatPrice(int price) => price == Question.InvalidPrice ? Loc.T("(пустой)", "(empty)") : price.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Reads a price of a secret question: "" (minimum or maximum of the round), "300", "100-500", "100-500/100".
    /// </summary>
    public static bool TryParseNumberSet(string text, out NumberSet numberSet)
    {
        numberSet = new NumberSet();

        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var match = NumberSetPattern.Match(PriceDecoration.Replace(text, ""));

        if (match.Success)
        {
            return TryParseGroup(match, "min", out var minimum)
                && TryParseGroup(match, "max", out var maximum)
                && TryParseGroup(match, "step", out var step)
                && Set(numberSet, minimum, maximum, step);
        }

        return TryParsePrice(text, out var price) && price >= 0 && Set(numberSet, price, price, 0);
    }

    private static bool TryParseGroup(Match match, string name, out int value)
    {
        value = 0;
        return !match.Groups[name].Success || int.TryParse(match.Groups[name].Value, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static bool Set(NumberSet numberSet, int minimum, int maximum, int step)
    {
        (numberSet.Minimum, numberSet.Maximum, numberSet.Step) = (minimum, maximum, step);
        return true;
    }

    /// <summary>
    /// Does the text mean that a secret question has no price range: its own price is used.
    /// </summary>
    public static bool IsOwnPrice(string text) => OwnPriceNames.Contains(text.Trim(' ', '(', ')'), StringComparer.OrdinalIgnoreCase);

    public static string FormatOwnPrice() => $"({Loc.T(OwnPriceNames[0], OwnPriceNames[1])})";

    public static string FormatNumberSet(NumberSet numberSet) => (numberSet.Minimum, numberSet.Maximum, numberSet.Step) switch
    {
        (0, 0, 0) => "",
        var (minimum, maximum, step) when minimum == maximum && step == 0 => $"{minimum}",
        var (minimum, maximum, step) => step == 0 ? $"{minimum}-{maximum}" : $"{minimum}-{maximum}/{step}",
    };

    #endregion

    #region Durations

    /// <summary>
    /// Reads a duration: "5", "1,5", "5 с", "1:30", "00:01:30".
    /// </summary>
    public static bool TryParseDuration(string text, out TimeSpan duration)
    {
        var value = text.Trim();
        var match = SecondsPattern.Match(value);

        if (match.Success)
        {
            var isValid = double.TryParse(match.Groups["value"].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds)
                && seconds <= TimeSpan.FromDays(1).TotalSeconds;

            duration = isValid ? TimeSpan.FromSeconds(seconds) : TimeSpan.Zero;
            return isValid;
        }

        var parts = value.Split(':');

        if (parts.Length is 2 or 3 && parts.All(part => part.Trim().Length > 0))
        {
            // "1:30" is a minute and a half, not an hour and a half
            return TimeSpan.TryParse(parts.Length == 2 ? $"0:{value}" : value, CultureInfo.InvariantCulture, out duration) && duration < TimeSpan.FromDays(1);
        }

        duration = TimeSpan.Zero;
        return false;
    }

    /// <summary>
    /// Writes a duration in seconds.
    /// </summary>
    public static string FormatDuration(TimeSpan duration) => FormatFraction(duration.TotalSeconds.ToString("0.#######", CultureInfo.InvariantCulture));

    /// <summary>
    /// Reads durations of several items: "5" (the same for all) or "5; 5; 3".
    /// </summary>
    public static bool TryParseDurations(string text, out IReadOnlyList<TimeSpan> durations)
    {
        var result = new List<TimeSpan>();
        durations = result;

        foreach (var part in text.Split([';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryParseDuration(part, out var duration))
            {
                return false;
            }

            result.Add(duration);
        }

        return true;
    }

    public static string FormatDurations(IEnumerable<TimeSpan> durations) => string.Join(ItemSeparator, durations.Select(FormatDuration));

    #endregion

    #region Deviation

    /// <summary>
    /// Reads a deviation of a numeric answer or of a point: "5", "± 5", "0,05". The result has the format used in packages.
    /// </summary>
    public static bool TryParseDeviation(string text, out string deviation)
    {
        deviation = text.Trim().TrimStart('±').Replace(',', '.').Trim();
        return double.TryParse(deviation, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _);
    }

    public static string FormatDeviation(string deviation) => FormatFraction(deviation);

    #endregion

    #region Lists

    /// <summary>
    /// Reads a list of answers, authors or sources.
    /// </summary>
    /// <remarks>
    /// Items are separated by semicolons or stand on separate lines. "[[]]" marks the beginning of an item which contains separators.
    /// </remarks>
    public static List<string> ParseList(string text)
    {
        var parts = ItemStartPattern.Split(text).Select(part => part.Replace(EscapedItemStart, ItemStart)).ToArray();
        return parts.Length == 1 ? AnswerSplitter.Split(parts[0], false) : NormalizeList(parts);
    }

    /// <summary>
    /// Removes items which mean nothing: empty and repeated ones.
    /// </summary>
    public static List<string> NormalizeList(IEnumerable<string> items) => [.. items.Select(NormalizeText).Where(item => item.Length > 0).Distinct()];

    /// <summary>
    /// Writes a list so that <see cref="ParseList" /> gives the same items.
    /// </summary>
    public static string FormatList(IEnumerable<string> items)
    {
        var values = NormalizeList(items).ConvertAll(item => item.Replace(ItemStart, EscapedItemStart));

        var hasLineBreaks = values.Exists(value => value.Contains('\n'));

        if (!hasLineBreaks && !values.Exists(value => value.Contains(';') || value.Contains(" / ")))
        {
            return string.Join(ItemSeparator, values);
        }

        // Items with separators stand on their own lines. When it is not enough, beginnings of items are marked
        return string.Join('\n', hasLineBreaks || values.Count == 1 ? values.Select(value => $"{ItemStart} {value}") : values);
    }

    #endregion
}
