using SIQuester.Mac.Helpers;
using System.Globalization;

namespace SIQuester.Mac.Tools.MediaOptimizer;

/// <summary>
/// Formats file sizes.
/// </summary>
internal static class FileSize
{
    private const double Kilobyte = 1024;
    private const double Megabyte = Kilobyte * 1024;

    /// <summary>
    /// Formats the size in kilobytes or megabytes: "512 КБ", "1,4 МБ".
    /// </summary>
    public static string Format(long length) => length < Megabyte
        ? $"{Math.Max(length > 0 ? 1 : 0, Math.Round(length / Kilobyte)).ToString(CultureInfo.CurrentUICulture)} {Loc.T("КБ", "KB")}"
        : $"{(length / Megabyte).ToString("0.#", CultureInfo.CurrentUICulture)} {Loc.T("МБ", "MB")}";
}
