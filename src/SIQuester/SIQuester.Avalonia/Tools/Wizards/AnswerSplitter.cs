namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Divides a text into several accepted answers.
/// </summary>
internal static class AnswerSplitter
{
    /// <summary>
    /// Separators from the strongest to the weakest. Only the strongest one found in the text is used,
    /// so "Без лица; Face/Off" and "Без лица / Face/Off" are divided correctly.
    /// </summary>
    private static readonly string[] Separators = ["\n", ";", " / ", "/"];

    /// <summary>
    /// Divides the text. Empty and repeated answers are skipped.
    /// </summary>
    /// <param name="text">Answers.</param>
    /// <param name="useSlash">Does a slash without spaces separate answers too.</param>
    public static List<string> Split(string text, bool useSlash = true)
    {
        text = text.Replace("\r", "");
        var separator = Separators.FirstOrDefault(item => text.Contains(item) && (useSlash || item != "/"));
        var parts = separator == null ? [text] : text.Split(separator);
        var result = new List<string>();

        foreach (var part in parts.Select(part => part.Trim()))
        {
            if (part.Length > 0 && !result.Contains(part))
            {
                result.Add(part);
            }
        }

        return result;
    }
}
