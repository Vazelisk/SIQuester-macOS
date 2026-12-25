namespace SIQuester;

/// <summary>
/// Коллекция вспомогательных методов
/// </summary>
internal static class Utils
{
    /// <summary>
    /// Совпадает ли число открывающих и закрывающих скобок в тексте
    /// </summary>
    /// <param name="text">Входной текст</param>
    /// <returns>Совпадает ли число открывающих и закрывающих скобок в тексте</returns>
    /// <remarks>
    /// Lists ("а) Рио б) Олдбой") and smiles (":)", ")))") are not mistakes.
    /// </remarks>
    internal static bool ValidateTextBrackets(this string text) =>
        text == null || IsBalanced(text, _ => false) || IsBalanced(text, total => total == 0) || IsBalanced(text, _ => true);

    /// <summary>
    /// Compares numbers of opening and closing brackets.
    /// </summary>
    /// <param name="text">Text.</param>
    /// <param name="skipMarks">Can brackets of lists and smiles be skipped when there is such a number of opened brackets.</param>
    private static bool IsBalanced(string text, Func<int, bool> skipMarks)
    {
        var total = 0;

        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is not ('(' or ')') || skipMarks(total) && (IsSmile(text, i) || IsListItem(text, i)))
            {
                continue;
            }

            total += text[i] == '(' ? 1 : -1;

            if (total < 0)
            {
                return false;
            }
        }

        return total == 0;
    }

    /// <summary>
    /// Is the bracket a part of a smile: ":)", ";-(", ")))".
    /// </summary>
    private static bool IsSmile(string text, int index)
    {
        var (start, end) = (index, index);

        while (start > 0 && text[start - 1] == text[index])
        {
            start--;
        }

        while (end < text.Length - 1 && text[end + 1] == text[index])
        {
            end++;
        }

        if (end < text.Length - 1 && char.IsLetterOrDigit(text[end + 1]))
        {
            return false; // "Ответ:(Рио"
        }

        return text[index] == ')' && end > start
            || start > 0 && text[start - 1] is ':' or ';' or '='
            || start > 1 && text[start - 1] == '-' && text[start - 2] is ':' or ';' or '=';
    }

    /// <summary>
    /// Does the bracket go after a letter or a number of a list item: "а)", "12)".
    /// </summary>
    private static bool IsListItem(string text, int index)
    {
        var start = index;

        while (start > 0 && char.IsDigit(text[start - 1]))
        {
            start--;
        }

        if (start == index && start > 0 && char.IsLetter(text[start - 1]))
        {
            start--;
        }

        return text[index] == ')' && index - start is 1 or 2 && (start == 0 || !char.IsLetterOrDigit(text[start - 1]));
    }
}
