using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Services.Spelling;

/// <summary>
/// Defines how a text is checked.
/// </summary>
public enum SpellingKind
{
    /// <summary>
    /// The text is not checked: numbers, links, names of files.
    /// </summary>
    None,

    /// <summary>
    /// Sentences: questions, comments.
    /// </summary>
    Text,

    /// <summary>
    /// Titles and answers. They consist of names of films, people and places, so all unknown words with a capital letter are accepted.
    /// </summary>
    Title
}

/// <summary>
/// Word which must be checked.
/// </summary>
/// <param name="Start">Position in the text.</param>
/// <param name="Length">Length in the text.</param>
/// <param name="Value">Word for the dictionary: without stress marks and soft hyphens, so it can be shorter than the word in the text.</param>
/// <param name="Language">Language of the dictionary.</param>
/// <param name="IsName">Can the word be a name. Then it is not a mistake even if it is unknown.</param>
/// <param name="IsTerm">Is it a part of an English phrase inside a Russian text. Such phrases are often terms from other languages.</param>
internal readonly record struct SpellingWord(int Start, int Length, string Value, string Language, bool IsName, bool IsTerm)
{
    public int End => Start + Length;
}

/// <summary>
/// Decides which words of a text must be checked.
/// </summary>
/// <remarks>
/// The rules were selected on real packages. A mistake which has not been found is better than a correct word which is underlined every time.
/// </remarks>
internal static partial class SpellingRules
{
    private const int MaxAbbreviationLength = 5;

    /// <summary>
    /// A longer answer is a sentence even if there are no full stops in it.
    /// </summary>
    private const int MaxTitleWords = 12;

    private const int MaxLineLength = 1000;

    /// <summary>
    /// Longer words are keys and hashes. The system could look for their corrections for a long time.
    /// </summary>
    private const int MaxWordLength = 50;

    /// <summary>
    /// Shorter parts of compound words are not words: "ва-банк", "по-каковски".
    /// </summary>
    private const int MinPartLength = 3;

    /// <summary>
    /// Abbreviations which are placed before names: a sentence is not finished by their full stops.
    /// </summary>
    private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "акад", "англ", "араб", "вв", "гг", "гр", "греч", "др", "изд", "им", "исп", "итал", "кв", "кн", "коп", "корп", "лат", "мин", "млн", "млрд", "наб", "напр", "нем",
        "обл", "оз", "пер", "пл", "пр", "прим", "проф", "ред", "реж", "рис", "руб", "рус", "св", "сек", "см", "соч", "ср", "стр", "тт", "тыс", "ул", "фр", "франц", "яп",
        "dr", "etc", "feat", "ft", "jr", "mr", "mrs", "ms", "mt", "no", "prof", "sr", "st", "vol", "vs"
    };

    /// <summary>
    /// Finds words which must be checked. Links, names of files, abbreviations, numbers and words with letters of different alphabets are skipped.
    /// </summary>
    /// <returns>
    /// Phrases: neighbour words of a sentence which are written in the same alphabet.
    /// There is also an empty phrase after every line, so the caller can take a break even if the text contains nothing to check.
    /// </returns>
    public static IEnumerable<IReadOnlyList<SpellingWord>> Split(string text, SpellingKind kind)
    {
        if (kind == SpellingKind.None)
        {
            yield break;
        }

        foreach (var (start, length) in GetLines(text))
        {
            var tokens = GetTokens(text, start, length);
            var hasRussian = tokens.Any(token => token.Language == SpellingLanguages.Russian);

            // The number in the beginning is not a separate sentence: "1. Титаник"
            var isTitle = kind == SpellingKind.Title
                && tokens.Count <= MaxTitleWords
                && tokens.SkipWhile(token => token.Language.Length == 0).Skip(1).All(token => !token.IsSentenceStart);

            foreach (var words in GetPhrases(tokens))
            {
                var values = words.ConvertAll(token => GetValue(text.AsSpan(token.Start, token.Length)));
                var language = words[0].Language;
                var isForeign = values.Exists(value => HasForeignLetters(value, language));
                var isTerm = hasRussian && language == SpellingLanguages.English;
                var phrase = new List<SpellingWord>(words.Count);

                for (var i = 0; i < words.Count; i++)
                {
                    if (IsChecked(values[i]))
                    {
                        var word = words[i];
                        var isName = isForeign || char.IsUpper(values[i][0]) && (isTitle || !word.IsSentenceStart);
                        phrase.Add(new SpellingWord(word.Start, word.Length, values[i], language, isName, isTerm));
                    }
                }

                yield return phrase;
            }

            yield return [];
        }
    }

    /// <summary>
    /// Divides a word with hyphens into parts. Returns nothing if there are no hyphens in it.
    /// </summary>
    public static IEnumerable<SpellingWord> SplitCompound(string text, SpellingWord word)
    {
        if (!word.Value.Contains('-'))
        {
            yield break;
        }

        for (var (start, i) = (word.Start, word.Start); i <= word.End; i++)
        {
            if (i < word.End && !IsHyphen(text[i]))
            {
                continue;
            }

            var value = GetValue(text.AsSpan(start, i - start));

            if (value.Length >= MinPartLength && IsChecked(value))
            {
                yield return word with { Start = start, Length = i - start, Value = value };
            }

            start = i + 1;
        }
    }

    #region Tokens

    /// <summary>
    /// Word or another sequence of characters without spaces.
    /// </summary>
    /// <param name="Start">Position in the text.</param>
    /// <param name="Length">Length in the text.</param>
    /// <param name="Language">Language of the word. An empty string for everything which must not be checked.</param>
    /// <param name="IsSentenceStart">Is it the first word of a sentence.</param>
    private readonly record struct Token(int Start, int Length, string Language, bool IsSentenceStart);

    /// <summary>
    /// Divides the text into lines. Very long ones are divided too, so the next words are found quickly.
    /// </summary>
    private static IEnumerable<(int Start, int Length)> GetLines(string text)
    {
        for (var start = 0; start < text.Length;)
        {
            var end = text.AsSpan(start).IndexOfAny('\r', '\n');
            var length = end == -1 ? text.Length - start : end;

            if (length > MaxLineLength)
            {
                var part = text.AsSpan(start, MaxLineLength);
                var sentenceEnd = part.LastIndexOf(". ");
                var partEnd = sentenceEnd > 0 ? sentenceEnd : part.LastIndexOf(' ');
                length = partEnd > 0 ? partEnd + 1 : MaxLineLength;
            }

            if (length > 0)
            {
                yield return (start, length);
            }

            // The line break is skipped too
            start += Math.Max(length, 1);
        }
    }

    private static List<Token> GetTokens(string text, int start, int length)
    {
        var ranges = new List<(int Start, int End)>();
        var lineEnd = start + length;

        foreach (var match in TokenRegex().EnumerateMatches(text.AsSpan(0, lineEnd), start))
        {
            ranges.Add((match.Index, match.Index + match.Length));
        }

        var tokens = new List<Token>(ranges.Count);
        var isSentenceStart = true;

        for (var i = 0; i < ranges.Count; i++)
        {
            var (wordStart, wordEnd) = ranges[i];
            var word = text.AsSpan(wordStart, wordEnd - wordStart);
            var nextStart = i + 1 < ranges.Count ? ranges[i + 1].Start : lineEnd;
            var separator = text.AsSpan(wordEnd, nextStart - wordEnd);

            var isAbbreviation = IsAbbreviation(word, separator, nextStart < lineEnd && char.IsLower(text[nextStart]));
            var isFragment = separator.Length > 0 && IsHyphen(separator[0]); // "теле- и радиопередачи"

            tokens.Add(new Token(wordStart, word.Length, isAbbreviation || isFragment ? "" : GetLanguage(word), isSentenceStart));
            isSentenceStart = !isAbbreviation && IsSentenceEnd(separator);
        }

        return tokens;
    }

    /// <summary>
    /// Is it a shortened word with a full stop: "8 тыс. солдат", "(фр.)", "ул. Садовая".
    /// </summary>
    private static bool IsAbbreviation(ReadOnlySpan<char> word, ReadOnlySpan<char> separator, bool isNextLower) =>
        word.Length <= MaxAbbreviationLength
        && separator.Length > 0
        && separator[0] == '.'
        && !separator.StartsWith("..")
        && (word.Length == 1 || isNextLower || separator is [_, ')' or ']' or ',' or ';', ..] || Abbreviations.GetAlternateLookup<ReadOnlySpan<char>>().Contains(word));

    /// <summary>
    /// Is a sentence finished between two words.
    /// </summary>
    /// <param name="separator">Characters between the words.</param>
    private static bool IsSentenceEnd(ReadOnlySpan<char> separator)
    {
        if (separator.IndexOfAny('!', '?') > -1)
        {
            return true;
        }

        // An ellipsis is often used inside a sentence
        var dot = separator.IndexOf('.');
        return dot > -1 && !separator[dot..].StartsWith("..");
    }

    /// <summary>
    /// Selects a language by letters of the word. Returns an empty string if the word must not be checked.
    /// </summary>
    private static string GetLanguage(ReadOnlySpan<char> word)
    {
        var (hasCyrillic, hasLatin) = (false, false);

        foreach (var c in word)
        {
            if (char.IsDigit(c) || c is '_' or '@' or '#' or '/' or '.' or '\\' or ':')
            {
                return "";
            }

            if (!char.IsLetter(c) || IsApostrophe(c))
            {
                continue;
            }

            if (c is >= '\u0400' and <= '\u052F')
            {
                hasCyrillic = true;
            }
            else if (c is <= '\u024F' or >= '\u1E00' and <= '\u1EFF')
            {
                hasLatin = true;
            }
            else
            {
                return "";
            }
        }

        return (hasCyrillic, hasLatin) switch
        {
            (true, false) => SpellingLanguages.Russian,
            (false, true) => SpellingLanguages.English,
            _ => ""
        };
    }

    /// <summary>
    /// Groups neighbour words of a sentence which are written in the same alphabet. Numbers and abbreviations do not break a phrase.
    /// </summary>
    private static IEnumerable<List<Token>> GetPhrases(List<Token> tokens)
    {
        var phrase = new List<Token>();

        foreach (var token in tokens.Where(token => token.Language.Length > 0))
        {
            if (phrase.Count > 0 && (token.IsSentenceStart || token.Language != phrase[0].Language))
            {
                yield return phrase;
                phrase = [];
            }

            phrase.Add(token);
        }

        if (phrase.Count > 0)
        {
            yield return phrase;
        }
    }

    #endregion

    #region Words

    /// <summary>
    /// Prepares the word for a dictionary.
    /// </summary>
    private static string GetValue(ReadOnlySpan<char> word)
    {
        // Letters "й" and "ё" copied from names of files can consist of two characters. They must be joined before stress marks are removed
        var text = word.ToString().Normalize(NormalizationForm.FormC);
        var result = new StringBuilder(text.Length);

        foreach (var c in text)
        {
            if (char.GetUnicodeCategory(c) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.Format))
            {
                result.Append(IsHyphen(c) ? '-' : IsApostrophe(c) ? '\'' : c);
            }
        }

        return result.ToString();
    }

    private static bool IsHyphen(char c) => c is '-' or '\u2010' or '\u2011';

    private static bool IsApostrophe(char c) => c is '\'' or '’' or '‘' or 'ʼ' or '`' or '´';

    /// <summary>
    /// Single letters, abbreviations, Roman numerals and words with capital letters inside are not checked.
    /// </summary>
    private static bool IsChecked(string word)
    {
        var letters = word.Count(char.IsLetter);

        if (letters < 2 || word.Length > MaxWordLength)
        {
            return false;
        }

        if (word.Count(char.IsUpper) == letters)
        {
            // Every part can be an abbreviation: "США-СССР"
            return word.Split('-').Any(part => part.Length > MaxAbbreviationLength) && !word.All(c => c is 'I' or 'V' or 'X' or 'L' or 'C' or 'D' or 'M');
        }

        // "МиГ", "iPhone", "Нью-Йорк", "O'Brien"
        return !word.Skip(1).Any(char.IsUpper);
    }

    /// <summary>
    /// Words with other letters of the same alphabet belong to other languages, and so do their neighbours: "La vita è bella", "Тіні забутих предків".
    /// </summary>
    private static bool HasForeignLetters(string word, string language) => language == SpellingLanguages.Russian
        ? word.Any(c => char.IsLetter(c) && c is not (>= 'а' and <= 'я' or >= 'А' and <= 'Я' or 'ё' or 'Ё'))
        : !Ascii.IsValid(word);

    #endregion

    /// <summary>
    /// Finds words and technical values: links, addresses, tags, names of files and sites. The latter are found as a whole: their parts are not words.
    /// </summary>
    [GeneratedRegex("""
        [\w+.-]+://\S+
        | [\w.+-]+@[\w.-]+
        | (?<!\w)[@#]\w\S*
        | (?<!\w)www\.\S+
        | (?<![\w.])\.[A-Za-z]{2,4}(?!\w)
        | [\w-]+(?:[./\\][\w-]+)*\.(?:[a-z][a-z\d]{1,3}|[A-Z][A-Z\d]{1,3}|рф)(?!\w)(?:/\S*)?
        | [\w\p{Cf}]+(?:['’‘ʼ`´\u2010\u2011-][\w\p{Cf}]+)*
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex TokenRegex();
}
