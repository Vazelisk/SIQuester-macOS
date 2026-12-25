namespace SIQuester.Mac.Services.Spelling;

/// <summary>
/// Unknown word of a text.
/// </summary>
/// <param name="Start">Position in the text.</param>
/// <param name="Length">Length in the text.</param>
/// <param name="Word">Word for the dictionary.</param>
/// <param name="Language">Language of the dictionary.</param>
internal readonly record struct SpellingMistake(int Start, int Length, string Word, string Language)
{
    public int End => Start + Length;
}

/// <summary>
/// Finds unknown words of a text.
/// </summary>
internal static class SpellingChecker
{
    /// <summary>
    /// Checks the text word by word. The caller can take a break between words: a request to the dictionary is not fast.
    /// </summary>
    /// <param name="text">Text.</param>
    /// <param name="kind">Text kind.</param>
    /// <param name="isKnown">Looks for a word in the dictionary of a language.</param>
    /// <returns>Mistakes ordered by their positions. Null means that nothing has been found yet, but a break can be taken.</returns>
    public static IEnumerable<SpellingMistake?> Check(string text, SpellingKind kind, Func<string, string, bool> isKnown)
    {
        foreach (var phrase in SpellingRules.Split(text, kind))
        {
            foreach (var result in CheckPhrase(text, phrase, isKnown))
            {
                yield return result;
            }

            yield return null;
        }
    }

    private static IEnumerable<SpellingMistake?> CheckPhrase(string text, IReadOnlyList<SpellingWord> phrase, Func<string, string, bool> isKnown)
    {
        var unknownWords = new List<SpellingWord>();

        foreach (var word in phrase.Where(word => !word.IsName))
        {
            if (!isKnown(word.Value, word.Language))
            {
                unknownWords.Add(word);
            }

            yield return null;
        }

        if (unknownWords.Count > 0 && phrase[0].Language == SpellingLanguages.English)
        {
            var unknownCount = unknownWords.Count;

            // Names are accepted anyway, but they help to recognize the language
            foreach (var name in phrase.Where(word => word.IsName))
            {
                if (!isKnown(name.Value, name.Language))
                {
                    unknownCount++;
                }

                yield return null;
            }

            if (IsForeign(phrase, unknownCount))
            {
                yield break;
            }
        }

        foreach (var word in unknownWords)
        {
            var parts = SpellingRules.SplitCompound(text, word).ToArray();

            if (parts.Length == 0)
            {
                yield return new SpellingMistake(word.Start, word.Length, word.Value, word.Language);
            }

            // A compound word is correct when all its parts are correct
            foreach (var part in parts)
            {
                yield return isKnown(part.Value, part.Language) ? null : new SpellingMistake(part.Start, part.Length, part.Value, part.Language);
            }
        }
    }

    /// <summary>
    /// Is the phrase written in another language with Latin letters: "Histoire d'une passion", "Den goda viljan". Then most of its words are unknown.
    /// A term inside a Russian text is short, so a half of its words is enough: "Amor fati".
    /// </summary>
    private static bool IsForeign(IReadOnlyList<SpellingWord> phrase, int unknownCount) =>
        phrase[0].IsTerm ? unknownCount * 2 >= phrase.Count : phrase.Count > 1 && unknownCount * 2 > phrase.Count;
}
