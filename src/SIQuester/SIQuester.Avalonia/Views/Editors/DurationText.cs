using SIQuester.Mac.Helpers;
using System.Globalization;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Converts durations to text and back.
/// </summary>
/// <remarks>
/// The original editor shows whole seconds only and drops the fraction when the field is visited.
/// </remarks>
internal static class DurationText
{
    /// <summary>
    /// Maximum duration that can be entered.
    /// </summary>
    public static readonly TimeSpan Maximum = TimeSpan.FromHours(1);

    private static string Separator => Loc.IsRussian ? "," : ".";

    /// <summary>
    /// Gets seconds: "5", "2,5".
    /// </summary>
    public static string Format(TimeSpan duration) =>
        ((decimal)duration.Ticks / TimeSpan.TicksPerSecond).ToString("0.###", CultureInfo.InvariantCulture).Replace(".", Separator);

    /// <summary>
    /// Gets a duration with units: "30 с", "1 мин 15 с".
    /// </summary>
    public static string FormatWithUnits(TimeSpan duration)
    {
        var second = Loc.T("с", "s");

        if (duration < TimeSpan.FromMinutes(1))
        {
            return $"{Format(duration)} {second}";
        }

        var seconds = duration - TimeSpan.FromMinutes((int)duration.TotalMinutes);
        var minutes = $"{(int)duration.TotalMinutes} {Loc.T("мин", "min")}";

        return seconds == TimeSpan.Zero ? minutes : $"{minutes} {Format(seconds)} {second}";
    }

    /// <summary>
    /// Reads seconds ("5", "2,5", "2.5") or minutes with seconds ("1:15"). An empty text means that there is no duration.
    /// </summary>
    public static bool TryParse(string? text, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        text = text?.Trim() ?? "";

        if (text.Length == 0)
        {
            return true;
        }

        var parts = text.Replace(',', '.').Split(':');

        if (parts.Length > 2
            || !decimal.TryParse(parts[^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds))
        {
            return false;
        }

        var minutes = 0;

        if (parts.Length == 2 && !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out minutes))
        {
            return false;
        }

        // The value is limited before the conversion: a long number does not fit into a duration
        seconds = Math.Min(seconds, (decimal)Maximum.TotalSeconds);
        minutes = Math.Min(minutes, (int)Maximum.TotalMinutes);

        duration = TimeSpan.FromMinutes(minutes) + TimeSpan.FromTicks((long)(Math.Round(seconds, 3) * TimeSpan.TicksPerSecond));

        if (duration > Maximum)
        {
            duration = Maximum;
        }

        return true;
    }
}
