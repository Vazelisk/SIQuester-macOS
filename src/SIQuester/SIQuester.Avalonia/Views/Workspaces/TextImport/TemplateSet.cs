namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Templates which describe the format of a text. Every template can have several variants.
/// </summary>
internal sealed record TemplateSet
{
    /// <summary>
    /// Does an answer follow its question. Otherwise a group of questions is followed by a group of answers.
    /// </summary>
    public bool IsStandardLogic { get; init; } = true;

    public required IReadOnlyDictionary<TemplateKind, IReadOnlyList<string>> Variants { get; init; }

    /// <summary>
    /// Gets not empty variants of the template.
    /// </summary>
    public IReadOnlyList<string> Get(TemplateKind kind) =>
        Variants.TryGetValue(kind, out var variants) ? [.. variants.Where(variant => !string.IsNullOrWhiteSpace(variant) || variant.Contains('\n'))] : [];

    /// <summary>
    /// Templates of the "СНС" format of the original editor.
    /// </summary>
    public static TemplateSet Sns { get; } = new()
    {
        Variants = new Dictionary<TemplateKind, IReadOnlyList<string>>
        {
            [TemplateKind.Package] = [Object(TextObjects.PackageText)],
            [TemplateKind.Round] = [$"\n\n{Object(TextObjects.Round)}"],
            [TemplateKind.Theme] = [$"\nТема: {Object(TextObjects.Theme)}[\nАвтор: {Object(TextObjects.ThemeAuthor)}]"],
            [TemplateKind.Question] =
            [
                $"\n{Object(TextObjects.Price)}.\n{Object(TextObjects.Question)}\nОтвет: {Object(TextObjects.Answer)}"
                + $"[\nКомментарий: {Object(TextObjects.QuestionComment)}][\nИсточник: {Object(TextObjects.QuestionSource)}]"
            ],
        }
    };

    /// <summary>
    /// Writes an object as it looks in templates.
    /// </summary>
    public static string Object(TextObject item) => $"{{{item.Name}}}";
}
