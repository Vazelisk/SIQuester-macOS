using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Formats numbers and lists for messages.
/// </summary>
internal static class WizardText
{
    private const int MaxListLength = 8;

    /// <summary>
    /// Joins values and cuts a long list: "1, 2, 3 и ещё 40".
    /// </summary>
    public static string Join<T>(IReadOnlyCollection<T> values, int maxCount = MaxListLength)
    {
        var text = string.Join(", ", values.Take(maxCount));
        return values.Count > maxCount ? $"{text} {Loc.T("и ещё", "and more:")} {values.Count - maxCount}" : text;
    }

    /// <summary>
    /// Describes selected files and folders: "/Фото/Кадры + 2 файла".
    /// </summary>
    public static string Paths(IReadOnlyList<string> paths) => paths.Count switch
    {
        0 => "",
        1 => paths[0],
        _ when Directory.Exists(paths[0]) => $"{paths[0]} + {Files(paths.Count - 1)}",
        _ => Files(paths.Count)
    };

    /// <summary>
    /// "528 файлов".
    /// </summary>
    public static string Files(int count) =>
        $"{count} {Loc.T(Loc.Plural(count, "файл", "файла", "файлов"), count == 1 ? "file" : "files")}";

    /// <summary>
    /// "88 ответов".
    /// </summary>
    public static string Answers(int count) =>
        $"{count} {Loc.T(Loc.Plural(count, "ответ", "ответа", "ответов"), count == 1 ? "answer" : "answers")}";
}
