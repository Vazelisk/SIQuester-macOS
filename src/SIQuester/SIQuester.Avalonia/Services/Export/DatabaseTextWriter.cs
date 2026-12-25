using Notions;
using SIPackages;
using SIPackages.Core;
using SIQuester.Properties;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Creates a text in the format of the question database: answers of a theme follow all its questions.
/// </summary>
/// <param name="document">Package.</param>
/// <param name="isDetailed">Add everything that the format does not contain, see <see cref="QuestionTextBuilder" />.</param>
internal sealed partial class DatabaseTextWriter(SIDocument document, bool isDetailed)
{
    private const int MaximumLineLength = 72;

    /// <summary>
    /// Questions with greater numbers are marked as reserve ones.
    /// </summary>
    private const int ThemeQuestionCount = 5;

    /// <summary>
    /// Shorter sources are considered as empty marks (e.g. "-").
    /// </summary>
    private const int MinimumSourceLength = 4;

    private readonly PackageText _text = new();

    public PackageText Write()
    {
        var package = document.Package;

        WriteLine($"{Resources.Championship}:");
        WriteLine(Normalize(package.Name.EndWithPoint()));
        _text.Break();

        WritePackageInfo();

        foreach (var round in package.Rounds)
        {
            WriteRound(round);
        }

        return Format(_text);
    }

    private void WritePackageInfo()
    {
        var info = document.Package.Info;
        var authors = IsUnknownAuthor(info.Authors) ? [] : document.ResolveAuthors(info.Authors);

        if (authors.Length == 0 && info.Sources.Count == 0 && info.Comments.Text.Length == 0)
        {
            return;
        }

        WriteLine($"{Resources.Info}:");
        WriteList(authors);
        WriteList(document.ResolveSources(info.Sources));

        if (info.Comments.Text.Length > 0)
        {
            WriteList([Normalize(info.Comments.Text).EndWithPoint()]);
        }
    }

    private void WriteRound(Round round)
    {
        WriteLine($"{Resources.Tour}:");
        WriteLine(Normalize(round.Name) + (round.Type == RoundTypes.Final ? $" ({Resources.Final.ToUpper(CultureInfo.CurrentUICulture)})" : ""));
        _text.Break();

        WriteBlock(Resources.BaseAuthors, document.ResolveAuthors(round.Info.Authors));
        WriteBlock(Resources.BaseSources, document.ResolveSources(round.Info.Sources));

        if (round.Info.Comments.Text.Length > 0)
        {
            WriteBlock(Resources.Comments, [Normalize(round.Info.Comments.Text).EndWithPoint()]);
        }

        for (var i = 0; i < round.Themes.Count; i++)
        {
            WriteTheme(round, round.Themes[i], i + 1);
        }
    }

    private void WriteTheme(Round round, Theme theme, int number)
    {
        WriteLine($"{Resources.Question} {number}:");
        WriteLine(Normalize(theme.Name.EndWithPoint()));

        if (theme.Info.Comments.Text.Length > 0)
        {
            WriteLine($"   ({Normalize(theme.Info.Comments.Text)})");
        }

        for (var i = 0; i < theme.Questions.Count; i++)
        {
            WriteLine($"   {GetNumber(i)}. {GetQuestionText(theme.Questions[i])}");
        }

        _text.Break();
        WriteLine($"{Resources.Answer}:");

        for (var i = 0; i < theme.Questions.Count; i++)
        {
            WriteLine($"   {GetNumber(i)}. {GetAnswerText(theme.Questions[i])}".EndWithPoint());
        }

        if (theme.Questions.Any(HasSource))
        {
            _text.Break();
            WriteLine($"{Resources.BaseSources}:");

            for (var i = 0; i < theme.Questions.Count; i++)
            {
                if (HasSource(theme.Questions[i]))
                {
                    WriteLine($"   {GetNumber(i)}. {string.Join(", ", document.ResolveSources(theme.Questions[i].Info.Sources)).EndWithPoint().Trim()}");
                }
            }
        }

        _text.Break();

        var authors = GetThemeAuthors(round, theme);

        if (!IsUnknownAuthor(authors))
        {
            WriteBlock(Resources.BaseAuthors, authors.Count > 0 ? [string.Join(", ", authors)] : []);
        }

        WriteBlock(Resources.BaseSources, document.ResolveSources(theme.Info.Sources));
    }

    private static string GetNumber(int index) => index < ThemeQuestionCount ? (index + 1).ToString(CultureInfo.InvariantCulture) : Resources.Reserve;

    private string GetQuestionText(Question question)
    {
        var text = Normalize(question.GetText().EndWithPoint());

        if (!isDetailed)
        {
            return text;
        }

        string[] parts =
        [
            QuestionDetails.GetDescription(question),
            text,
            QuestionDetails.GetFiles(question, QuestionParameterNames.Question),
            .. QuestionDetails.GetOptions(question).Select(option => option.EndWithPoint())
        ];

        return string.Join(' ', parts.Where(part => part.Length > 0));
    }

    private string GetAnswerText(Question question)
    {
        var answer = Normalize(question.Right.FirstOrDefault("").ClearPoints());

        if (question.Right.Count > 1)
        {
            answer += $" {Resources.Accept}: {string.Join(", ", question.Right.Skip(1).Select(right => right.ClearPoints().GrowFirstLetter()))}";
        }

        if (isDetailed)
        {
            if (QuestionDetails.GetFiles(question, QuestionParameterNames.Answer) is { Length: > 0 } files)
            {
                answer += $" {files}";
            }

            if (question.Wrong.Any(wrong => wrong.Length > 0))
            {
                answer += $" {Resources.WrongAnswers}: {string.Join(", ", question.Wrong.Select(wrong => wrong.ClearPoints().GrowFirstLetter()))}";
            }

            if (question.Info.ShowmanComments?.Text is { Length: > 0 } showmanComments)
            {
                answer += $" {Resources.ShowmanComments}: {showmanComments.ClearPoints()}";
            }
        }

        var comments = question.Info.Comments.Text;
        return comments.Length > 0 ? $"{answer} ({Normalize(comments.ClearPoints())})" : answer;
    }

    private static bool HasSource(Question question) => question.Info.Sources.Count > 0 && question.Info.Sources[0].Length >= MinimumSourceLength;

    private List<string> GetThemeAuthors(Round round, Theme theme)
    {
        List<string> authors = [.. document.ResolveAuthors(theme.Info.Authors), .. theme.Questions.SelectMany(question => document.ResolveAuthors(question.Info.Authors))];

        return authors.Count > 0
            ? authors
            : round.Info.Authors.Count > 0
                ? [.. document.ResolveAuthors(round.Info.Authors)]
                : [.. document.ResolveAuthors(document.Package.Info.Authors)];
    }

    private static bool IsUnknownAuthor(IReadOnlyList<string> authors) => authors.Count == 1 && authors[0] == Resources.Empty;

    private static string Normalize(string text) => text.GrowFirstLetter().Trim();

    private void WriteLine(string line) => _text.Write(line).Break();

    private void WriteList(ICollection<string> lines)
    {
        if (lines.Count > 0)
        {
            WriteLine(string.Join('\n', lines).Trim());
            _text.Break();
        }
    }

    private void WriteBlock(string title, ICollection<string> lines)
    {
        if (lines.Count > 0)
        {
            WriteLine($"{title}:");
            WriteList(lines);
        }
    }

    /// <summary>
    /// Replaces typographic characters and splits long lines.
    /// </summary>
    private static PackageText Format(PackageText text)
    {
        var result = new PackageText();
        var isFirst = true;

        foreach (var line in text.Lines)
        {
            var plainLine = line.Replace('«', '"').Replace('»', '"').Replace('–', '-').Replace('—', '-').Replace("…", "...");

            foreach (var part in Wrap(plainLine))
            {
                if (!isFirst)
                {
                    result.Break();
                }

                result.Write(part);
                isFirst = false;
            }
        }

        return result;
    }

    /// <summary>
    /// "   1. " or "   Резерв. " at the beginning of a line.
    /// </summary>
    [GeneratedRegex(@"^\s+\w+\.\s")]
    private static partial Regex QuestionNumberRegex();

    /// <summary>
    /// Splits the line at white spaces. Words are never broken, and the question number is never left alone.
    /// </summary>
    internal static IEnumerable<string> Wrap(string line)
    {
        while (line.Length > MaximumLineLength)
        {
            var start = QuestionNumberRegex().Match(line).Length;
            var end = line.LastIndexOf(' ', MaximumLineLength, MaximumLineLength + 1 - start);

            if (end <= 0)
            {
                end = line.IndexOf(' ', MaximumLineLength);
            }

            if (end <= 0)
            {
                break;
            }

            yield return line[..end];
            line = line[(end + 1)..];
        }

        yield return line;
    }
}
