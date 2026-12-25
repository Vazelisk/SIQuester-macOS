using SIQuester.ViewModel.Properties;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Part of the imported text which has its own place in a package.
/// </summary>
/// <param name="Key">Identifier. The same as in the templates of the original editor.</param>
/// <param name="Name">Name used in templates: {Name}.</param>
/// <param name="Color">Highlighting colour.</param>
public sealed record TextObject(string Key, string Name, string Color);

/// <summary>
/// Kinds of templates.
/// </summary>
public enum TemplateKind
{
    Package,
    Round,
    Theme,
    Question,

    /// <summary>
    /// Text between a group of questions and a group of answers.
    /// </summary>
    Separator,

    /// <summary>
    /// Answer from a group of answers.
    /// </summary>
    Answer
}

/// <summary>
/// Objects which can be used in templates.
/// </summary>
internal static class TextObjects
{
    public static TextObject PackageText { get; } = new("PName", Resources.Package, "#DA70D6");

    public static TextObject Round { get; } = new("RName", Resources.Round, "#E3D26F");

    public static TextObject Theme { get; } = new("TName", Resources.Theme, "#F5B971");

    public static TextObject ThemeAuthor { get; } = new("TAuthor", Resources.Author, "#D98880");

    public static TextObject ThemeComment { get; } = new("TComment", Resources.Comment, "#FFA07A");

    public static TextObject Price { get; } = new("Number", SIQuester.Properties.Resources.Price, "#87CEEB");

    public static TextObject Question { get; } = new("QText", Resources.Question, "#98FB98");

    public static TextObject Answer { get; } = new("Answer", Resources.Answer, "#FFE800");

    /// <summary>
    /// One more accepted answer. The original editor does not have such an object.
    /// </summary>
    public static TextObject Accept { get; } = new("Accept", SIQuester.Properties.Resources.Accept, "#C6E377");

    public static TextObject QuestionAuthor { get; } = new("QAuthor", Resources.Author, "#DAA520");

    public static TextObject QuestionComment { get; } = new("QComment", Resources.Comment, "#40E0E0");

    public static TextObject QuestionSource { get; } = new("QSource", Resources.Source, "#E0905A");

    /// <summary>
    /// Any text which is not needed in the package.
    /// </summary>
    public static TextObject Trash { get; } = new("Some", Resources.Trash, "#C0C0C0");

    /// <summary>
    /// Gets objects of a template.
    /// </summary>
    public static IReadOnlyList<TextObject> Get(TemplateKind kind) => kind switch
    {
        TemplateKind.Package => [PackageText, Trash],
        TemplateKind.Round => [Round, Trash],
        TemplateKind.Theme => [Theme, ThemeAuthor, ThemeComment, Trash],
        TemplateKind.Separator => [Trash],
        _ => [Price, Question, Answer, Accept, QuestionComment, QuestionSource, QuestionAuthor, Trash],
    };
}
