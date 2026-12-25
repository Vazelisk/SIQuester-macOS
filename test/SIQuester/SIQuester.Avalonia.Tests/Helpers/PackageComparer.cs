using SIPackages;
using System.Text;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Describes packages as text: a difference between two packages is easy to see in a test message.
/// </summary>
internal static class PackageComparer
{
    /// <summary>
    /// Describes rounds with everything they contain. The order of question parameters does not matter.
    /// </summary>
    public static string Describe(Package package) => string.Join('\n', package.Rounds.Select(Describe));

    private static string Describe(Round round) =>
        $"ROUND {round.Name} [{round.Type}]{Describe(round.Info)}\n{string.Join('\n', round.Themes.Select(Describe))}";

    private static string Describe(Theme theme) =>
        $"  THEME {theme.Name}{Describe(theme.Info)}\n{string.Join('\n', theme.Questions.Select(Describe))}";

    public static string Describe(Question question)
    {
        var result = new StringBuilder($"    {question.Price} [{question.TypeName}]{Describe(question.Info)}");

        foreach (var (name, parameter) in question.Parameters.OrderBy(parameter => parameter.Key, StringComparer.Ordinal))
        {
            result.Append($"\n      {name} = {Describe(parameter)}");
        }

        return result.Append($"\n      right = {string.Join(" | ", question.Right)}; wrong = {string.Join(" | ", question.Wrong)}").ToString();
    }

    private static string Describe(StepParameter parameter) =>
        parameter.ContentValue != null
            ? string.Join(" + ", parameter.ContentValue.Select(Describe))
            : parameter.GroupValue != null
                ? string.Join(", ", parameter.GroupValue.OrderBy(option => option.Key, StringComparer.Ordinal).Select(option => $"{option.Key}: {Describe(option.Value)}"))
                : parameter.NumberSetValue != null
                    ? $"{parameter.NumberSetValue.Minimum}-{parameter.NumberSetValue.Maximum}/{parameter.NumberSetValue.Step}"
                    : $"'{parameter.SimpleValue}'";

    private static string Describe(ContentItem item) =>
        $"<{item.Type}{(item.IsRef ? "@" : "")} {item.Placement} {item.Duration:g}{(item.WaitForFinish ? "" : " &")}: {item.Value}>";

    private static string Describe(Info info)
    {
        var parts = new[] { string.Join(", ", info.Authors), string.Join(", ", info.Sources), info.Comments.Text, info.ShowmanComments?.Text ?? "" };
        return parts.All(part => part.Length == 0) ? "" : $" ({string.Join(" / ", parts)})";
    }
}
