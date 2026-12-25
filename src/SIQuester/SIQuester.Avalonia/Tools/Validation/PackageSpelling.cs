using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Tools.Replace;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Text of the package in a natural language.
/// </summary>
/// <param name="Context">Package element which contains the text.</param>
/// <param name="Target">Element which is shown to the user: the package element or its content item.</param>
/// <param name="Text">Text.</param>
/// <param name="Kind">Text kind.</param>
internal sealed record SpellingText(ElementContext Context, object Target, string Text, SpellingKind Kind);

/// <summary>
/// Unknown word of the package.
/// </summary>
/// <param name="Word">Word.</param>
/// <param name="Language">Language of the dictionary.</param>
internal sealed record UnknownWord(string Word, string Language)
{
    /// <summary>
    /// Is it the same word. The first word of a sentence has a capital letter.
    /// </summary>
    public bool Matches(SpellingMistake mistake) => mistake.Language == Language && mistake.Word.Equals(Word, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Looks for misprints in texts of the package. Every unknown word is reported once.
/// </summary>
internal static class PackageSpelling
{
    /// <summary>
    /// Kinds of texts which are checked. Authors and sources consist of names.
    /// </summary>
    private const PackageTextKinds CheckedKinds = PackageTextKinds.Names | PackageTextKinds.Questions | PackageTextKinds.Answers | PackageTextKinds.Comments;

    #region Texts

    /// <summary>
    /// Collects texts of the package. Can be executed in background.
    /// </summary>
    public static IEnumerable<SpellingText> GetTexts(IEnumerable<ElementContext> elements) =>
        elements.SelectMany(element => GetTexts(element)).Where(text => !string.IsNullOrWhiteSpace(text.Text));

    private static IEnumerable<SpellingText> GetTexts(ElementContext element)
    {
        if (element is QuestionContext question)
        {
            if (question.IsEmpty)
            {
                yield break; // It is not shown in the game
            }

            foreach (var text in GetQuestionTexts(question))
            {
                yield return text;
            }
        }
        else
        {
            yield return new SpellingText(element, element.Owner, element.Owner.Name, SpellingKind.Title);
        }

        yield return new SpellingText(element, element.Owner, element.Owner.Info.Comments.Text, SpellingKind.Text);
        yield return new SpellingText(element, element.Owner, element.Owner.Info.ShowmanComments?.Text ?? "", SpellingKind.Text);
    }

    private static IEnumerable<SpellingText> GetQuestionTexts(QuestionContext question)
    {
        foreach (var (name, parameter) in question.Question.Parameters)
        {
            if (name == QuestionParameterNames.Theme)
            {
                yield return new SpellingText(question, question.Question, parameter.SimpleValue, SpellingKind.Title);
            }

            foreach (var item in GetTextItems(parameter))
            {
                yield return new SpellingText(question, item, item.Value, SpellingKind.Text);
            }

            // Answer options
            foreach (var item in parameter.GroupValue?.Values.SelectMany(GetTextItems) ?? [])
            {
                yield return new SpellingText(question, item, item.Value, SpellingKind.Title);
            }
        }

        if (PackageTexts.HasTextAnswers(question.AnswerType))
        {
            foreach (var answer in question.Question.Right.Concat(question.Question.Wrong))
            {
                yield return new SpellingText(question, question.Question, answer, SpellingKind.Title);
            }
        }
    }

    private static IEnumerable<ContentItem> GetTextItems(StepParameter parameter) =>
        parameter.ContentValue?.Where(item => item.Type == ContentTypes.Text && !item.IsRef) ?? [];

    #endregion

    #region Check

    /// <summary>
    /// Finds unknown words. Dictionaries work only in the UI thread, so the work is divided into short portions.
    /// </summary>
    public static async Task<IReadOnlyList<Finding>> CheckAsync(IReadOnlyList<SpellingText> texts, SpellingService service, CancellationToken cancellationToken)
    {
        var words = new Dictionary<UnknownWord, List<SpellingText>>();
        var portion = new WorkPortion();

        foreach (var text in texts)
        {
            foreach (var mistake in SpellingChecker.Check(text.Text, text.Kind, service.IsKnown))
            {
                if (mistake is { } found)
                {
                    AddWord(words, found, text);
                }

                await portion.ContinueAsync(cancellationToken);
            }
        }

        return [.. words.Select(word => CreateFinding(word.Key, word.Value))];
    }

    private static void AddWord(Dictionary<UnknownWord, List<SpellingText>> words, SpellingMistake mistake, SpellingText text)
    {
        var key = new UnknownWord(mistake.Word.ToLowerInvariant(), mistake.Language);

        if (!words.TryGetValue(key, out var places))
        {
            words[key] = places = [];
        }

        if (places.Count == 0 || places[^1] != text)
        {
            places.Add(text);
        }
    }

    /// <summary>
    /// S01: unknown word.
    /// </summary>
    private static Finding CreateFinding(UnknownWord word, List<SpellingText> places)
    {
        var first = places[0].Context;
        var place = first.Element.Length == 0 ? first.Group : $"{first.Group} › {first.Element}";
        var others = places.Count - 1;

        return new Finding("S01", Severity.Info, Loc.T($"Возможная опечатка: «{word.Word}»", $"Possible misprint: \"{word.Word}\""))
        {
            Area = FindingArea.Spelling,
            Path = first.Path,
            Target = places[0].Target,
            UnknownWord = word,
            Details = others == 0 ? place : Loc.T($"{place} и ещё в {others} {Loc.Plural(others, "месте", "местах", "местах")}", $"{place} and {others} more {(others == 1 ? "place" : "places")}")
        };
    }

    #endregion

    #region Correction

    /// <summary>
    /// Replaces the word in the whole document. The operation is a single undo step.
    /// </summary>
    /// <returns>Number of replaced words.</returns>
    public static int Replace(QDocument document, UnknownWord word, string correction, SpellingService service)
    {
        var count = 0;
        using var change = document.OperationsManager.BeginComplexChange();

        foreach (var text in PackageTexts.Enumerate(document.Package, CheckedKinds))
        {
            var value = text.Value;

            // From the end: positions of other words are not changed
            foreach (var mistake in SpellingChecker.Check(value, GetKind(text), service.IsKnown).OfType<SpellingMistake>().Where(word.Matches).Reverse())
            {
                value = value[..mistake.Start] + SpellingService.CopyCase(mistake.Word, correction) + value[mistake.End..];
                count++;
            }

            text.Value = value;
        }

        change.Commit();
        return count;
    }

    private static SpellingKind GetKind(PackageText text) =>
        text.Kind is PackageTextKinds.Questions or PackageTextKinds.Comments || text.ContentItem?.Owner?.IsTopLevel == true ? SpellingKind.Text : SpellingKind.Title;

    #endregion
}
