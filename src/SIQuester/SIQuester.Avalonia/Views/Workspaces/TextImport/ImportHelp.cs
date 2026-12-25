using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Texts which explain the import.
/// </summary>
internal static class ImportHelp
{
    /// <summary>
    /// Text that can be imported without corrections.
    /// </summary>
    public static string Example { get; } = Loc.T(
        """
        Раунд 1

        Кино
        100. Кто снял «Титаник»?
        Ответ: Джеймс Кэмерон
        200. Назовите фильм о восстании рабов, получивший пять «Оскаров» в 2001 году.
        Ответ: Гладиатор
        Источник: oscars.org

        Музыка
        100. У этого инструмента обычно шесть струн.
        Ответ: гитара
        200. У рояля их 88.
        Ответ: клавиши
        """,
        """
        Round 1

        Cinema
        100. Who directed Titanic?
        Answer: James Cameron
        200. Name the film about a Roman general which won five Oscars in 2001.
        Answer: Gladiator
        Source: oscars.org

        Music
        100. This instrument usually has six strings.
        Answer: guitar
        200. A piano has 88 of them.
        Answer: keys
        """).ReplaceLineEndings("\n");

    /// <summary>
    /// Text shown in the empty field.
    /// </summary>
    public static string Placeholder { get; } = Loc.T(
        "Вставьте сюда текст или перетащите файл .txt. Например:",
        "Paste a text here or drop a .txt file. For example:") + "\n\n" + Example;

    /// <summary>
    /// Requirements for the text.
    /// </summary>
    public static string Rules { get; } = string.Join(
        "\n",
        Loc.T(
            "• Каждый вопрос начинается с новой строки и со стоимости: 100, 200, 300… Подойдут и номера 1, 2, 3: они превратятся в стоимости.",
            "• Every question begins with a new line and a price: 100, 200, 300… Numbers 1, 2, 3 are also possible: they will be turned into prices."),
        Loc.T(
            "• Название темы стоит перед её первым вопросом, название раунда — перед первой темой раунда.",
            "• The name of a theme is placed before its first question, the name of a round is placed before its first theme."),
        Loc.T(
            "• Ответ лучше отметить словом: «Ответ:». Так же отмечаются «Комментарий:», «Источник:», «Автор:», «Зачёт:».",
            "• It is better to mark an answer with a word: \"Answer:\". \"Comment:\", \"Source:\", \"Author:\", \"Accept:\" are marked in the same way."),
        Loc.T(
            "• Числа внутри вопроса не мешают, если они записаны иначе, чем стоимости.",
            "• Numbers inside questions are not a problem if they are written differently from prices."),
        Loc.T(
            "• Всё, что не удастся распознать, попадёт в комментарии: ничего не потеряется.",
            "• Everything that cannot be recognized is moved to comments: nothing is lost."));

    /// <summary>
    /// Explanation of the template notation.
    /// </summary>
    public static string Notation { get; } = string.Join(
        "\n",
        string.Format(
            Loc.T(
                "• Имя в фигурных скобках — часть текста, которая попадёт в пакет: {0}, {1}, {2}. Имена вставляются кнопкой {{ }}.",
                "• A name in curly brackets is a part of the text which goes to the package: {0}, {1}, {2}. Names are inserted by the {{ }} button."),
            TemplateSet.Object(TextObjects.Price),
            TemplateSet.Object(TextObjects.Question),
            TemplateSet.Object(TextObjects.Answer)),
        Loc.T(
            "• Перевод строки означает один или несколько переводов строки подряд, две пустых строки — не меньше двух.",
            "• A line break means one or several line breaks, two line breaks mean at least two."),
        Loc.T(
            "• Фрагмент в квадратных скобках может отсутствовать. Несколько таких фрагментов подряд могут идти в любом порядке.",
            "• A fragment in square brackets can be absent. Several fragments of this kind can have any order."),
        Loc.T(
            "• Остальной текст должен встретиться в исходном тексте. Пробелы, регистр букв, вид тире, «е» и «ё» не различаются.",
            "• Any other text must be present in the source text. Spaces, letter case and kinds of dashes do not matter."),
        string.Format(
            Loc.T(
                "• Раунд без дополнительного текста ищется по словам «раунд», «тур», «этап», «финал». Если раунды названы иначе, добавьте в шаблон их общее слово: «Часть {0}». Если раундов или названий тем в тексте нет, оставьте шаблон пустым.",
                "• A round without additional text is found by the words \"round\", \"stage\", \"final\". If rounds are named differently, add their common word to the template: \"Part {0}\". If there are no rounds or theme names in the text, leave the template empty."),
            TemplateSet.Object(TextObjects.Round)),
        string.Format(
            Loc.T("• {0} — текст, который в пакете не нужен.", "• {0} is a text which is not needed in the package."),
            TemplateSet.Object(TextObjects.Trash)),
        Loc.T(
            "• Скобки { } [ ] и знак \\ в самом тексте записываются со знаком \\ перед ними.",
            "• Characters { } [ ] and \\ of the text itself are written with \\ before them."));
}
