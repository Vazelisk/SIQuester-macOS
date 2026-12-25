using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Views.Workspaces;

/// <summary>
/// Formats numbers of items: "1 раунд", "2 раунда", "5 раундов".
/// </summary>
internal static class CountText
{
    public static string Rounds(int count) => Format(count, "раунд", "раунда", "раундов", "round", "rounds");

    public static string Themes(int count) => Format(count, "тема", "темы", "тем", "theme", "themes");

    public static string Questions(int count) => Format(count, "вопрос", "вопроса", "вопросов", "question", "questions");

    public static string Files(int count) => Format(count, "файл", "файла", "файлов", "file", "files");

    public static string Packages(int count) => Format(count, "пакет", "пакета", "пакетов", "package", "packages");

    public static string Matches(int count) => Format(count, "совпадение", "совпадения", "совпадений", "match", "matches");

    public static string Fragments(int count) => Format(count, "фрагмент", "фрагмента", "фрагментов", "fragment", "fragments");

    private static string Format(int count, string one, string few, string many, string english, string englishMany) =>
        $"{count} {Loc.T(Loc.Plural(count, one, few, many), count == 1 ? english : englishMany)}";
}
