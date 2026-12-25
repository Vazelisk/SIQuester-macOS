using System.Globalization;

namespace SIPackages.Helpers;

internal static class TextHelper
{
    public static string LimitLengthBy(this string value, int? maxLength) =>
        (maxLength.HasValue && value.Length > maxLength.Value) ? string.Concat(value.AsSpan(0, maxLength.Value - 1), "…") : value;

    /// <summary>
    /// Reads an integer number. Numbers are always written with the ordinary minus; older versions could use the sign from regional settings.
    /// </summary>
    public static bool TryParseNumber(string? text, out int value) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) || int.TryParse(text, out value);
}
