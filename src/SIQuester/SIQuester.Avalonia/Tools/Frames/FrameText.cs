using SIQuester.Mac.Helpers;
using SIQuester.Mac.Tools.Frames.Sources;
using SIQuester.ViewModel.Helpers;
using System.Globalization;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Formats texts of the tool.
/// </summary>
internal static class FrameText
{
    /// <summary>
    /// "6 кадров".
    /// </summary>
    public static string Frames(int count) => $"{count} {Loc.T(Loc.Plural(count, "кадр", "кадра", "кадров"), count == 1 ? "frame" : "frames")}";

    /// <summary>
    /// "88 фильмов".
    /// </summary>
    public static string Films(int count) => $"{count} {Loc.T(Loc.Plural(count, "фильм", "фильма", "фильмов"), count == 1 ? "film" : "films")}";

    /// <summary>
    /// "1:05:09" or "5:09".
    /// </summary>
    public static string Time(TimeSpan time) => time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);

    /// <summary>
    /// "1:05:09,48": neighbour frames differ by hundredths of a second.
    /// </summary>
    public static string ExactTime(TimeSpan time) => $"{Time(time)}{CultureInfo.CurrentUICulture.NumberFormat.NumberDecimalSeparator}{time.Milliseconds / 10:00}";

    /// <summary>
    /// Explains why a video cannot be used.
    /// </summary>
    /// <param name="exception">Problem.</param>
    /// <param name="path">Video file.</param>
    /// <param name="hasFfmpeg">Is ffmpeg installed.</param>
    public static string Error(Exception exception, string path, bool hasFfmpeg) => exception is FrameSourceException { Problem: var problem }
        ? Error(problem, path, hasFfmpeg)
        : exception.GetDescription(); // For example, there is no free space for pictures

    private static string Error(FrameSourceProblem problem, string path, bool hasFfmpeg) => problem switch
    {
        FrameSourceProblem.NotFound => Loc.T("Файл не найден: его переместили или отключён диск", "The file is not found: it has been moved or the disk is not connected"),

        FrameSourceProblem.UnknownFormat when !hasFfmpeg => Loc.T(
            $"Система не открывает этот файл ({GetFormat(path)}). Поможет бесплатная программа ffmpeg",
            $"The system cannot open this file ({GetFormat(path)}). The free program ffmpeg can help"),

        FrameSourceProblem.UnknownFormat or FrameSourceProblem.Broken => Loc.T("Файл повреждён или это не видео", "The file is damaged or it is not a video"),
        FrameSourceProblem.NoAnswer => Loc.T("Видео не отвечает: возможно, файл повреждён", "The video does not answer: the file can be damaged"),
        FrameSourceProblem.NoEngine when hasFfmpeg => Loc.T("Не удалось запустить ffmpeg", "ffmpeg cannot be started"),

        _ => Loc.T(
            "Встроенный просмотр не запустился. Откройте видео в браузере или установите ffmpeg",
            "The built-in view has not started. Open the video in a browser or install ffmpeg")
    };

    private static string GetFormat(string path) => Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
}
