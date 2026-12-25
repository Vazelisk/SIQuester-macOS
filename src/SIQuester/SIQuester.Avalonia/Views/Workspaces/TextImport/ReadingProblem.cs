using SIQuester.Mac.Helpers;
using Resources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Explains problems found in the text.
/// </summary>
internal static class ReadingProblem
{
    /// <summary>
    /// Sign of a line break.
    /// </summary>
    internal const string LineSign = "⏎";

    /// <summary>
    /// Explains why the fragment cannot be read.
    /// </summary>
    public static string Describe(FragmentMatch match)
    {
        if (match.Unused.Count == 0)
        {
            return $"{Resources.Unrecognized}\n{Resources.SourceFail}";
        }

        var problem = match.Unused[0] switch
        {
            // "Перевод строки" itself says nothing to the user when there is a word after it
            LineElement when match.Unused.SkipWhile(element => element is LineElement).FirstOrDefault() is LiteralElement literal =>
                string.Format(Resources.FragmentNotFound, LineSign + literal.Text.Trim()),
            LineElement => string.Format(Resources.ObjectNotFound, Resources.NewLine),
            ObjectElement item => string.Format(Resources.ObjectNotFound, item.Object.Name),
            LiteralElement literal => string.Format(Resources.FragmentNotFound, literal.Text.Trim()),
            _ => Resources.Unrecognized
        };

        // Fragments which can be absent are not the reason of the problem
        var unused = ToSingleLine(TemplateNotation.Format(match.Unused.TakeWhile(element => element is not OptionalElement)));
        return $"{problem}\n[{Resources.UnreadTemplate}: {unused}]\n{Resources.SourceFail}";
    }

    /// <summary>
    /// Explains why the number breaks the order.
    /// </summary>
    public static string Describe(NumberingProblem problem, string text)
    {
        var line = text.AsSpan(0, problem.Position).Count('\n') + 1;

        return problem.Expected == null
            ? string.Format(
                Loc.T(
                    "Строка {0}: после {1} должна идти стоимость {2}, иначе это не начало темы",
                    "Line {0}: {1} must be followed by {2}, otherwise it is not the beginning of a theme"),
                line,
                problem.Found,
                problem.Found * 2)
            : string.Format(
                Loc.T(
                    "Строка {0}: ожидается стоимость {1} или начало новой темы, а найдено {2}",
                    "Line {0}: the price {1} or a new theme is expected, but {2} is found"),
                line,
                problem.Expected,
                problem.Found);
    }

    /// <summary>
    /// Writes a template in one line.
    /// </summary>
    public static string ToSingleLine(string template) => template.Replace("\r", "").Replace("\n", LineSign);
}
