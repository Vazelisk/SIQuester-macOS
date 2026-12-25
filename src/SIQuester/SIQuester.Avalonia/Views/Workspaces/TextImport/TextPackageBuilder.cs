using Notions;
using SIPackages;
using SIPackages.Core;
using SIPackages.Helpers;
using System.Text.RegularExpressions;
using Resources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Workspaces.TextImport;

/// <summary>
/// Fragment with the result of its reading.
/// </summary>
/// <param name="Fragment">Fragment.</param>
/// <param name="Match">Found objects. Null when the fragment is skipped: its text goes to comments.</param>
/// <param name="Names">Names of the next theme and round found in the skipped fragment.</param>
internal sealed record ReadFragment(TextFragment Fragment, FragmentMatch? Match, FragmentMatch? Names = null);

/// <summary>
/// Creates a package from fragments which have been read.
/// </summary>
internal static partial class TextPackageBuilder
{
    /// <summary>
    /// Fills the package.
    /// </summary>
    /// <param name="package">Package without rounds.</param>
    /// <param name="groups">Fragments. The first group contains the header.</param>
    /// <param name="isStandardLogic">Does an answer follow its question.</param>
    /// <param name="priceMultiplier">Multiplier for numbers of questions.</param>
    public static void Fill(Package package, IReadOnlyList<IReadOnlyList<ReadFragment>> groups, bool isStandardLogic, int priceMultiplier)
    {
        var header = groups[0][0];

        AddComments(package, header.Match == null
            ? header.Fragment.Text
            : string.Join("\n", header.Match.GetAll(TextObjects.PackageText)));

        var names = header.Match;
        var step = isStandardLogic ? 1 : 2;

        for (var i = 1; i < groups.Count; i += step)
        {
            var theme = CreateTheme(package, names);

            foreach (var item in groups[i])
            {
                AddQuestion(theme, item, priceMultiplier);
            }

            var last = groups[i][^1];

            if (!isStandardLogic && i + 1 < groups.Count)
            {
                foreach (var item in groups[i + 1])
                {
                    AddAnswer(theme, item, priceMultiplier);
                }

                last = groups[i + 1][^1];
            }

            names = last.Match ?? last.Names;
        }

        foreach (var round in package.Rounds.Where(round => FinalPattern().IsMatch(round.Name) && round.Themes.All(theme => theme.Questions.Count == 1)))
        {
            round.Type = RoundTypes.Final;
        }
    }

    /// <summary>
    /// Creates a theme and, when it is necessary, a new round.
    /// </summary>
    private static Theme CreateTheme(Package package, FragmentMatch? names)
    {
        var (roundName, roundComments) = GetName(names?.Get(TextObjects.Round));

        if (package.Rounds.Count == 0 || roundName.Length > 0)
        {
            var name = roundName.Length == 0
                ? Resources.ThemesCollection
                : roundName.All(char.IsAsciiDigit) ? string.Format(Resources.RoundNameTemplate, roundName) : roundName;

            AddComments(package.CreateRound(RoundTypes.Standart, name), roundComments);
        }

        var (themeName, themeComments) = GetName(names?.Get(TextObjects.Theme));
        var theme = package.Rounds[^1].CreateTheme(themeName);

        AddComments(theme, themeComments);

        foreach (var comment in names?.GetAll(TextObjects.ThemeComment) ?? [])
        {
            AddComments(theme, Clean(comment));
        }

        theme.Info.Authors.AddRange((names?.GetAll(TextObjects.ThemeAuthor) ?? []).Select(Clean));
        return theme;
    }

    private static void AddQuestion(Theme theme, ReadFragment item, int priceMultiplier)
    {
        if (item.Match is not { } match)
        {
            AddSkipped(theme, item);
            return;
        }

        var question = theme.CreateQuestion(GetPrice(item, priceMultiplier), text: Clean(match.Get(TextObjects.Question) ?? ""));
        FillQuestion(question, match);
    }

    private static void AddAnswer(Theme theme, ReadFragment item, int priceMultiplier)
    {
        var price = GetPrice(item, priceMultiplier);

        if (item.Match is { } match && theme.Questions.FirstOrDefault(question => question.Price == price) is { } question)
        {
            FillQuestion(question, match);
        }
        else
        {
            AddSkipped(theme, item);
        }
    }

    private static int GetPrice(ReadFragment item, int priceMultiplier) =>
        priceMultiplier * (int.TryParse(item.Match?.Get(TextObjects.Price), out var price) ? price : item.Fragment.Price);

    private static void FillQuestion(Question question, FragmentMatch match)
    {
        var answers = match.GetAll(TextObjects.Answer)
            .Concat(match.GetAll(TextObjects.Accept).SelectMany(text => text.Split(';', '\n')))
            .Select(Clean)
            .Where(text => text.Length > 0)
            .ToArray();

        if (answers.Length > 0)
        {
            question.Right.Clear();
            question.Right.AddRange(answers);
        }

        question.Info.Sources.AddRange(match.GetAll(TextObjects.QuestionSource).Select(Clean));
        question.Info.Authors.AddRange(match.GetAll(TextObjects.QuestionAuthor).Select(Clean));

        foreach (var comment in match.GetAll(TextObjects.QuestionComment))
        {
            AddComments(question, Clean(comment));
        }
    }

    /// <summary>
    /// Keeps the text of a skipped fragment, so nothing is lost.
    /// </summary>
    private static void AddSkipped(Theme theme, ReadFragment item) =>
        AddComments(theme, $"?: {item.Names?.Get(TextObjects.Trash) ?? item.Fragment.Text.Trim()}");

    private static void AddComments(InfoOwner owner, string text)
    {
        text = text.Trim();

        if (text.Length > 0)
        {
            var comments = owner.Info.Comments;
            comments.Text = comments.Text.Length > 0 ? $"{comments.Text}\n{text}" : text;
        }
    }

    /// <summary>
    /// The first line of a header is a name, the rest are comments.
    /// </summary>
    private static (string name, string comments) GetName(string? text)
    {
        var parts = (text ?? "").Trim().Split('\n', 2);
        return (Clean(parts[0]), parts.Length > 1 ? parts[1].Trim() : "");
    }

    /// <summary>
    /// Removes a final dot and makes the first letter capital, as the original editor does.
    /// </summary>
    private static string Clean(string text)
    {
        text = text.Trim();
        return (text.EndsWith("...", StringComparison.Ordinal) ? text : text.ClearPoints()).GrowFirstLetter();
    }

    [GeneratedRegex("финал|final", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FinalPattern();
}
