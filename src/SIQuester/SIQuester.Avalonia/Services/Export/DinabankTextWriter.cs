using Notions;
using SIPackages;
using SIPackages.Core;
using SIQuester.Properties;
using System.Globalization;

namespace SIQuester.Mac.Services.Export;

/// <summary>
/// Creates a text in the "Dinabank" format: every question is followed by its answer.
/// </summary>
/// <param name="document">Package.</param>
/// <param name="isDetailed">Add everything that the format does not contain, see <see cref="QuestionTextBuilder" />.</param>
internal sealed class DinabankTextWriter(SIDocument document, bool isDetailed)
{
    private readonly PackageText _text = new();

    public PackageText Write()
    {
        _text.Write(document.Package.Name);
        WriteInfo(document.Package);
        _text.Break();

        foreach (var round in document.Package.Rounds)
        {
            _text.Break().Write(round.Name).Break();
            WriteInfo(round);

            for (var i = 0; i < round.Themes.Count; i++)
            {
                WriteTheme(round.Themes[i], i + 1);
            }
        }

        return _text;
    }

    private void WriteTheme(Theme theme, int number)
    {
        _text.Break().Write($"{Resources.Theme} {number}. {theme.Name.ToUpper(CultureInfo.CurrentUICulture).EndWithPoint()}");
        WriteInfo(theme);
        _text.Break().Break();

        foreach (var question in theme.Questions)
        {
            WriteQuestion(question);
            WriteInfo(question);
            _text.Break();
        }
    }

    private void WriteQuestion(Question question)
    {
        var text = question.GetText().EndWithPoint();
        var answer = string.Join(", ", question.Right).GrowFirstLetter().EndWithPoint();

        if (!isDetailed)
        {
            _text.Write($"{question.Price}. {text}").Break();
            _text.Write($"{Resources.Answer}: {answer}");
            return;
        }

        _text.Write($"{question.Price}. {Join(QuestionDetails.GetDescription(question), text, QuestionDetails.GetFiles(question, QuestionParameterNames.Question))}").Break();

        foreach (var option in QuestionDetails.GetOptions(question))
        {
            _text.Write(option).Break();
        }

        _text.Write($"{Resources.Answer}: {Join(answer, QuestionDetails.GetFiles(question, QuestionParameterNames.Answer))}");

        if (question.Wrong.Any(wrong => wrong.Length > 0))
        {
            _text.Break().Write($"{Resources.WrongAnswers}: {string.Join(", ", question.Wrong).GrowFirstLetter().EndWithPoint()}");
        }
    }

    private static string Join(params IEnumerable<string> parts) => string.Join(' ', parts.Where(part => part.Length > 0));

    private void WriteInfo(InfoOwner owner)
    {
        var info = owner.Info;

        // Plural endings are Russian in the original too: the format itself is Russian
        if (info.Authors.Count > 0)
        {
            _text.Break().Write($"{Resources.BaseAuthors}{(info.Authors.Count > 1 ? "ы" : "")}: {string.Join(", ", document.ResolveAuthors(info.Authors)).EndWithPoint()}");
        }

        if (info.Sources.Count > 0)
        {
            _text.Break().Write($"{Resources.BaseSources}{(info.Sources.Count > 1 ? "и" : "")}: {string.Join(", ", document.ResolveSources(info.Sources)).EndWithPoint()}");
        }

        if (info.Comments.Text.Length > 0)
        {
            _text.Break().Write($"{Resources.Comments}: {info.Comments.Text}");
        }

        if (isDetailed && info.ShowmanComments?.Text is { Length: > 0 } showmanComments)
        {
            _text.Break().Write($"{Resources.ShowmanComments}: {showmanComments}");
        }
    }
}
