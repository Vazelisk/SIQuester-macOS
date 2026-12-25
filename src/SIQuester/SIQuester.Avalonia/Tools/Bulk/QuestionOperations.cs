using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using System.Globalization;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Changes the order of selected questions inside their themes. Questions which are not selected and empty questions keep their places.
/// </summary>
internal abstract record QuestionOrderOperation : BulkOperation
{
    public override BulkStage Stage => BulkStage.QuestionOrder;

    /// <summary>
    /// Arranges questions of a theme.
    /// </summary>
    protected abstract QuestionViewModel[] Arrange(QuestionViewModel[] questions);

    /// <summary>
    /// Must prices stay in their places while questions are moved.
    /// </summary>
    protected virtual bool KeepPrices => false;

    public override void Apply(BulkSelection selection, BulkNotes notes)
    {
        foreach (var theme in GetFilledQuestions(selection, notes).GroupBy(question => question.OwnerTheme!).ToArray())
        {
            var questions = theme.ToArray();

            if (questions.Length < 2)
            {
                continue;
            }

            var places = questions.Select(theme.Key.Questions.IndexOf).ToArray();
            var prices = questions.Select(question => question.Model.Price).ToArray();
            var arranged = Arrange(questions);

            for (var i = 0; i < places.Length; i++)
            {
                // Items are replaced one by one: moving of several items is not supported by the undo history
                if (theme.Key.Questions[places[i]] != arranged[i])
                {
                    theme.Key.Questions[places[i]] = arranged[i];
                }
            }

            if (KeepPrices)
            {
                for (var i = 0; i < places.Length; i++)
                {
                    arranged[i].Model.Price = prices[i];
                }
            }
        }
    }
}

/// <summary>
/// Sorts questions by price.
/// </summary>
internal sealed record SortQuestions : QuestionOrderOperation
{
    protected override QuestionViewModel[] Arrange(QuestionViewModel[] questions) => [.. questions.OrderBy(question => question.Model.Price)];
}

/// <summary>
/// Shuffles questions. Prices stay in their places.
/// </summary>
/// <param name="Seed">Initial value of the random sequence: the preview must show exactly what will happen.</param>
internal sealed record ShuffleQuestions(int Seed) : QuestionOrderOperation
{
    protected override bool KeepPrices => true;

    protected override QuestionViewModel[] Arrange(QuestionViewModel[] questions)
    {
        // Every theme has its own sequence, so changes of one theme do not affect the others
        var theme = questions[0].OwnerTheme!;
        var round = theme.OwnerRound!;

        return Shuffle(questions, Seed, round.OwnerPackage!.Rounds.IndexOf(round), round.Themes.IndexOf(theme));
    }

    /// <summary>
    /// Creates a shuffled copy of the array. The same numbers always give the same order.
    /// </summary>
    internal static T[] Shuffle<T>(T[] items, params ReadOnlySpan<int> numbers)
    {
        var seed = 0;

        foreach (var number in numbers)
        {
            seed = unchecked(seed * 397 ^ number);
        }

        var result = (T[])items.Clone();
        new Random(seed).Shuffle(result);
        return result;
    }
}

/// <summary>
/// Sets the question type. Parameters required by the type are created by the document, as for a single question.
/// </summary>
internal sealed record QuestionTypeOperation(string TypeName) : BulkOperation
{
    public override BulkStage Stage => BulkStage.QuestionType;

    public override void Apply(BulkSelection selection, BulkNotes notes)
    {
        foreach (var question in GetFilledQuestions(selection, notes))
        {
            question.TypeName = TypeName;
        }
    }
}

/// <summary>
/// Sets the answer type. Existing answers are converted by the same rules as for a single question.
/// </summary>
internal sealed record AnswerTypeOperation(string AnswerType) : BulkOperation
{
    public override BulkStage Stage => BulkStage.AnswerType;

    public override void Apply(BulkSelection selection, BulkNotes notes)
    {
        foreach (var question in GetFilledQuestions(selection, notes))
        {
            if (question.TypeName == QuestionTypes.SecretNoQuestion)
            {
                notes.Skip(question, Loc.T("Вопросы без ответа пропущены", "Questions without an answer are skipped"));
                continue;
            }

            if (question.Parameters.AnswerType == AnswerType)
            {
                continue;
            }

            if (AnswerType == StepParameterValues.SetAnswerTypeType_Select)
            {
                // Options left from a previous answer type do not allow to create new ones
                question.Parameters.RemoveParameter(QuestionParameterNames.AnswerOptions);
            }

            question.SetAnswerType.Execute(AnswerType);
        }
    }
}

/// <summary>
/// Shuffles or sorts answer options. The right option stays right.
/// </summary>
/// <param name="Shuffle">Shuffle options instead of sorting them by text.</param>
/// <param name="Seed">Initial value of the random sequence.</param>
internal sealed record AnswerOptionsOperation(bool Shuffle, int Seed = 0) : BulkOperation
{
    public override BulkStage Stage => BulkStage.AnswerOptions;

    public override void Apply(BulkSelection selection, BulkNotes notes)
    {
        foreach (var question in GetFilledQuestions(selection, notes))
        {
            if (question.Parameters.AnswerType != StepParameterValues.SetAnswerTypeType_Select || question.AnswerOptions?.GroupValue is not { } options)
            {
                notes.Skip(question, Loc.T("Вопросы без вариантов ответа пропущены", "Questions without answer options are skipped"));
                continue;
            }

            var values = options.Select(option => option.Value).ToArray();

            Arrange(question, options, Shuffle ? ShuffleOptions(question, values) : Sort(values));
        }
    }

    /// <summary>
    /// Puts options into the new order. Labels are assigned again: A, B, C...
    /// </summary>
    internal static void Arrange(QuestionViewModel question, StepParametersViewModel options, IReadOnlyList<StepParameterViewModel> arranged)
    {
        var rightLabel = question.Right.FirstOrDefault();
        var rightOption = options.FirstOrDefault(option => option.Key == rightLabel).Value;

        for (var i = 0; i < arranged.Count; i++)
        {
            var option = new StepParameterRecord(IndexLabelHelper.GetIndexLabel(i), arranged[i]);

            if (options[i] != option)
            {
                options[i] = option;
            }
        }

        if (rightOption != null)
        {
            var newLabel = options.First(option => option.Value == rightOption).Key;

            if (newLabel != rightLabel)
            {
                question.Right[0] = newLabel;
            }
        }
    }

    private StepParameterViewModel[] ShuffleOptions(QuestionViewModel question, StepParameterViewModel[] options)
    {
        var theme = question.OwnerTheme!;
        var round = theme.OwnerRound!;

        return ShuffleQuestions.Shuffle(
            options,
            Seed,
            round.OwnerPackage!.Rounds.IndexOf(round),
            round.Themes.IndexOf(theme),
            theme.Questions.IndexOf(question));
    }

    private static StepParameterViewModel[] Sort(StepParameterViewModel[] options)
    {
        var texts = options.Select(option => option.ContentValue?.FirstOrDefault()?.Model is { Type: ContentTypes.Text } item ? item.Value.Trim() : null).ToArray();
        var numbers = texts.Select(text => TryGetNumber(text, out var number) ? number : (double?)null).ToArray();
        var indices = Enumerable.Range(0, options.Length);

        // Numbers are sorted by value: 9, 10, 11. Pictures go after texts
        var sorted = numbers.All(number => number != null)
            ? indices.OrderBy(index => numbers[index])
            : indices.OrderBy(index => texts[index] == null).ThenBy(index => texts[index], StringComparer.Create(CultureInfo.CurrentUICulture, true));

        return [.. sorted.Select(index => options[index])];
    }

    private static bool TryGetNumber(string? text, out double number)
    {
        number = 0;

        return text != null && double.TryParse(
            string.Concat(text.Where(c => !char.IsWhiteSpace(c))).Replace(',', '.'),
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out number);
    }
}

/// <summary>
/// Sets or removes the time for the answer.
/// </summary>
/// <param name="Seconds">Time in seconds. Null means the default time of the game.</param>
internal sealed record AnswerTimeOperation(int? Seconds) : BulkOperation
{
    public override BulkStage Stage => BulkStage.AnswerTime;

    public override void Apply(BulkSelection selection, BulkNotes notes)
    {
        foreach (var question in GetFilledQuestions(selection, notes))
        {
            if (question.AnswerDuration != Seconds)
            {
                question.AnswerDuration = Seconds;
            }
        }
    }
}
