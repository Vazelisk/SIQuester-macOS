using SIQuester.ViewModel;
using System.Xml;

namespace SIQuester.Mac.Tools.Replace;

/// <summary>
/// Defines kinds of package texts.
/// </summary>
[Flags]
public enum PackageTextKinds
{
    None = 0,

    /// <summary>
    /// Names of the package, rounds and themes. The theme of a secret question belongs here too.
    /// </summary>
    Names = 1,

    /// <summary>
    /// Texts of questions.
    /// </summary>
    Questions = 2,

    /// <summary>
    /// Right and wrong answers, texts of complex answers and answer options.
    /// </summary>
    Answers = 4,

    /// <summary>
    /// Comments for players and for the showman.
    /// </summary>
    Comments = 8,

    /// <summary>
    /// Authors and sources.
    /// </summary>
    Sources = 16,

    All = Names | Questions | Answers | Comments | Sources
}

/// <summary>
/// Represents a single editable text of the package: a name, a content item, an answer, a comment, an author...
/// </summary>
/// <param name="owner">Package item which contains the text.</param>
/// <param name="kind">Text kind.</param>
/// <param name="title">Text title shown to the user.</param>
/// <param name="getter">Reads the text.</param>
/// <param name="setter">Writes the text. Must be tracked by the document history.</param>
internal sealed class PackageText(IItemViewModel owner, PackageTextKinds kind, string title, Func<string> getter, Action<string> setter)
{
    public IItemViewModel Owner { get; } = owner;

    public PackageTextKinds Kind { get; } = kind;

    public string Title { get; } = title;

    /// <summary>
    /// Content item which contains the text or null for other texts.
    /// </summary>
    public ContentItemViewModel? ContentItem { get; init; }

    /// <summary>
    /// Current text. Only a really changed value is written: every write is an undo step.
    /// </summary>
    public string Value
    {
        get => getter();
        set
        {
            var text = RemoveInvalidCharacters(value);

            if (text != getter())
            {
                setter(text);
            }
        }
    }

    /// <summary>
    /// Removes characters which cannot be stored in XML: a package with them cannot be saved.
    /// </summary>
    internal static string RemoveInvalidCharacters(string text)
    {
        if (IsValid(text))
        {
            return text;
        }

        var result = new System.Text.StringBuilder(text.Length);

        for (var i = 0; i < text.Length; i++)
        {
            if (XmlConvert.IsXmlChar(text[i]))
            {
                result.Append(text[i]);
            }
            else if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i]))
            {
                result.Append(text[i]).Append(text[++i]);
            }
        }

        return result.ToString();
    }

    private static bool IsValid(string text)
    {
        foreach (var c in text)
        {
            if (!XmlConvert.IsXmlChar(c))
            {
                return false;
            }
        }

        return true;
    }
}
