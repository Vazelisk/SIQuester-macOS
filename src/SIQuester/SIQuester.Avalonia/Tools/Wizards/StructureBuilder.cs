using SIPackages;
using SIPackages.Core;
using System.Globalization;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Contains descriptions of rounds and themes given by the source: names, types and information.
/// </summary>
internal sealed class StructureSource
{
    /// <summary>
    /// Rounds by <see cref="DraftQuestion.RoundKey" />.
    /// </summary>
    public Dictionary<string, Round> Rounds { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Themes by <see cref="DraftQuestion.ThemeKey" />.
    /// </summary>
    public Dictionary<string, Theme> Themes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Keys of rounds and themes in the order of the source. Allows to keep rounds and themes without questions.
    /// </summary>
    public List<(string? RoundKey, string? ThemeKey)> Order { get; } = [];
}

/// <summary>
/// Divides questions into themes and rounds.
/// </summary>
internal static class StructureBuilder
{
    /// <summary>
    /// Theme before it gets a name and a round.
    /// </summary>
    private sealed record ThemePart(string? RoundKey, string? Key, List<DraftQuestion> Questions, bool IsFinal = false);

    /// <summary>
    /// Creates rounds and themes, sets names and prices.
    /// </summary>
    /// <param name="questions">Questions in the order of the source.</param>
    /// <param name="options">Structure options.</param>
    /// <param name="source">Known information about rounds and themes.</param>
    public static List<DraftRound> Build(IReadOnlyList<DraftQuestion> questions, StructureOptions options, StructureSource? source = null)
    {
        var ordered = questions.ToList();

        if (options.ShuffleSeed is { } seed)
        {
            QuestionDistribution.Shuffle(ordered, seed);
        }

        var finalCount = Math.Clamp(options.FinalQuestionCount, 0, ordered.Count);
        var finalQuestions = ordered.GetRange(ordered.Count - finalCount, finalCount);
        ordered.RemoveRange(ordered.Count - finalCount, finalCount);

        var themes = CreateThemes(questions, ordered, options, source);
        var rounds = DivideIntoRounds(themes, options);

        if (finalQuestions.Count > 0)
        {
            rounds.Add((null, [.. finalQuestions.Select(question => new ThemePart(null, GetThemeKey(question, options), [question], true))]));
        }

        return CreateRounds(rounds, options, source);
    }

    private static string? GetThemeKey(DraftQuestion question, StructureOptions options) =>
        options.UseSourceThemes && !string.IsNullOrWhiteSpace(question.ThemeKey) ? question.ThemeKey : null;

    private static string? GetRoundKey(DraftQuestion question, StructureOptions options) =>
        options.UseSourceRounds && !string.IsNullOrWhiteSpace(question.RoundKey) ? question.RoundKey : null;

    /// <summary>
    /// Creates themes. Named themes stand in the order of the source even if questions are shuffled.
    /// </summary>
    private static List<ThemePart> CreateThemes(IReadOnlyList<DraftQuestion> allQuestions, List<DraftQuestion> questions, StructureOptions options, StructureSource? source)
    {
        var included = questions.ToHashSet();

        IEnumerable<(string? Round, string? Theme)> knownKeys = options.UseSourceRounds && options.UseSourceThemes && source != null ? source.Order : [];

        var keys = knownKeys
            .Concat(allQuestions.Where(included.Contains).Select(GetKey))
            .Distinct(KeyComparer.Instance);

        var groups = questions.ToLookup(GetKey, KeyComparer.Instance);
        var result = new List<ThemePart>();

        var questionsPerTheme = options.QuestionsPerTheme > 0
            ? options.QuestionsPerTheme
            : QuestionDistribution.SuggestQuestionsPerTheme(questions.Count(question => GetKey(question).Theme == null));

        foreach (var key in keys)
        {
            if (key.Theme != null)
            {
                result.Add(new ThemePart(key.Round, key.Theme, [.. groups[key]]));
                continue;
            }

            var parts = groups[key].Chunk(questionsPerTheme).Select(part => new ThemePart(key.Round, null, [.. part])).ToArray();
            result.AddRange(parts.Length > 0 ? parts : [new ThemePart(key.Round, null, [])]);
        }

        return result;

        (string? Round, string? Theme) GetKey(DraftQuestion question) => (GetRoundKey(question, options), GetThemeKey(question, options));
    }

    private static List<(string? Key, List<ThemePart> Themes)> DivideIntoRounds(List<ThemePart> themes, StructureOptions options)
    {
        if (themes.Exists(theme => theme.RoundKey != null))
        {
            return
            [
                .. themes
                    .GroupBy(theme => theme.RoundKey, StringComparer.OrdinalIgnoreCase)
                    .Select(group => (group.Key, group.ToList()))
            ];
        }

        var sizes = options.ThemesPerRound is { Count: > 0 } themesPerRound
            ? QuestionDistribution.Fit(themesPerRound, themes.Count)
            : themes.Count == 0 ? [] : QuestionDistribution.Split(themes.Count, options.RoundCount > 0 ? options.RoundCount : QuestionDistribution.SuggestRoundCount(themes.Count));

        var result = new List<(string?, List<ThemePart>)>();
        var position = 0;

        foreach (var size in sizes)
        {
            result.Add((null, themes.GetRange(position, size)));
            position += size;
        }

        return result;
    }

    private static List<DraftRound> CreateRounds(List<(string? Key, List<ThemePart> Themes)> rounds, StructureOptions options, StructureSource? source)
    {
        var result = new List<DraftRound>();
        var themeNumber = options.FirstThemeNumber;

        foreach (var (key, themes) in rounds)
        {
            var roundNumber = options.FirstRoundNumber + result.Count;
            var isFinal = themes.Exists(theme => theme.IsFinal);

            var model = Find(source?.Rounds, key) ?? new Round
            {
                Name = key ?? (isFinal ? ViewModel.Properties.Resources.FinalName : Format(options.RoundTemplate, roundNumber, roundNumber)),
                Type = isFinal ? RoundTypes.Final : RoundTypes.Standart
            };

            var round = new DraftRound(model);

            foreach (var part in themes.Where(part => part.Key != null || part.Questions.Count > 0))
            {
                var theme = new DraftTheme(Find(source?.Themes, part.Key) ?? new Theme { Name = part.Key ?? Format(options.ThemeTemplate, themeNumber, roundNumber) });
                theme.Questions.AddRange(part.Questions);
                SetPrices(theme, model.Type == RoundTypes.Final, roundNumber, options);

                round.Themes.Add(theme);
                themeNumber++;
            }

            result.Add(round);
        }

        return result;
    }

    private static T? Find<T>(Dictionary<string, T>? items, string? key) where T : class => key == null ? null : items?.GetValueOrDefault(key);

    private static void SetPrices(DraftTheme theme, bool isFinal, int roundNumber, StructureOptions options)
    {
        for (var i = 0; i < theme.Questions.Count; i++)
        {
            var question = theme.Questions[i];

            if (!question.HasOwnPrice)
            {
                question.Model.Price = isFinal ? 0 : options.GetPrice(roundNumber, i);
            }
        }
    }

    private static string Format(string template, int number, int roundNumber) => template
        .Replace(StructureOptions.NumberPlace, number.ToString(CultureInfo.InvariantCulture))
        .Replace(StructureOptions.RoundPlace, roundNumber.ToString(CultureInfo.InvariantCulture))
        .Trim();

    private sealed class KeyComparer : IEqualityComparer<(string? Round, string? Theme)>
    {
        public static KeyComparer Instance { get; } = new();

        public bool Equals((string? Round, string? Theme) x, (string? Round, string? Theme) y) =>
            string.Equals(x.Round, y.Round, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Theme, y.Theme, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string? Round, string? Theme) key) => HashCode.Combine(
            key.Round == null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(key.Round),
            key.Theme == null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(key.Theme));
    }
}
