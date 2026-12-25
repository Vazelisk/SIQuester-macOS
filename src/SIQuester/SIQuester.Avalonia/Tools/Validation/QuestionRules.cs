using Notions;
using SIPackages;
using SIPackages.Core;
using SIPackages.Models;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Tools.Bulk;
using SIQuester.Mac.Tools.Replace;
using SIQuester.ViewModel.Helpers;
using System.Globalization;
using VmResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Rules for questions and answers. Every rule has a stable identifier.
/// </summary>
internal static class QuestionRules
{
    private static readonly PackageLimits Limits = new();

    public static IEnumerable<Finding> Check(QuestionContext context) => context.IsEmpty
        ? CheckPrice(context)
        :
        [
            .. CheckText(context),
            .. CheckAnswer(context),
            .. CheckPrice(context),
            .. CheckType(context),
            .. CheckSecret(context),
            .. CheckSelection(context),
            .. CheckNumber(context),
            .. CheckPoint(context),
            .. CheckClient(context),
            .. CheckAnswerType(context),
            .. CheckAnswerDuration(context),
            .. CheckCompletionMode(context),
            .. CheckExtraParameters(context),
            .. CheckOptionOrder(context),
            .. CheckAnswerTexts(context),
            .. CheckBrackets(context)
        ];

    /// <summary>
    /// Q01: the question has no content.
    /// </summary>
    private static IEnumerable<Finding> CheckText(QuestionContext context)
    {
        if (context.Question.TypeName != QuestionTypes.SecretNoQuestion && HasNoContent(context))
        {
            yield return context.Find(
                "Q01",
                Severity.Error,
                HasNoAnswer(context)
                    ? Loc.T("Вопрос не заполнен: нет ни содержимого, ни ответа", "The question is not filled: it has neither content nor an answer")
                    : VmResources.NoQuestion);
        }
    }

    /// <summary>
    /// Q02: the question has no right answer, or players will not see it. Other answer types have their own rules.
    /// </summary>
    private static IEnumerable<Finding> CheckAnswer(QuestionContext context)
    {
        // A question which is not filled at all is one problem, not two
        if (context.Question.TypeName != QuestionTypes.SecretNoQuestion && HasNoAnswer(context) && !HasNoContent(context))
        {
            yield return context.Find("Q02", Severity.Error, VmResources.NoAnswer);
        }

        if (context.Question.Parameters.TryGetValue(QuestionParameterNames.Answer, out var answer)
            && answer.Type == StepParameterTypes.Content
            && (answer.ContentValue ?? []).All(item => item.Type == ContentTypes.Text && string.IsNullOrWhiteSpace(item.Value)))
        {
            yield return context.Find(
                "Q02",
                Severity.Error,
                Loc.T("Сложный ответ пуст", "The complex answer is empty"),
                Loc.T("Игра показывает его вместо обычного, поэтому игроки не увидят правильного ответа", "The game shows it instead of the usual one, so players will not see the right answer"))
                with { Fix = new FindingFix(FixKind.RemoveComplexAnswer, context.Question) };
        }
    }

    private static bool HasNoContent(QuestionContext context)
    {
        var question = context.Question;

        // "Question" is a stub created by some versions of the editor
        return question.Script == null
            && (!question.HasContent() || !question.HasQuestionMedia() && question.GetText().Trim() == VmResources.Question);
    }

    private static bool HasNoAnswer(QuestionContext context) =>
        PackageTexts.HasTextAnswers(context.AnswerType) && context.Question.Right.All(string.IsNullOrWhiteSpace);

    /// <summary>
    /// Q03: wrong price.
    /// </summary>
    private static IEnumerable<Finding> CheckPrice(QuestionContext context)
    {
        var question = context.Question;

        if (context.IsEmpty)
        {
            if (question.HasContent() || question.Right.Any(answer => !string.IsNullOrWhiteSpace(answer)))
            {
                yield return context.Find(
                    "Q03",
                    Severity.Warning,
                    Loc.T("Вопрос отмечен как пустой, но содержит данные", "The question is marked as empty but contains data"),
                    Loc.T("Игра его не покажет", "The game will not show it"));
            }
        }
        else if (question.Price < 0)
        {
            yield return context.Find("Q03", Severity.Error, Loc.T("Недопустимая цена", "The price is not allowed"));
        }
        else if (question.Price == 0 && context.Round.Type == RoundTypes.Standart)
        {
            yield return context.Find("Q03", Severity.Warning, Loc.T("Нулевая цена", "The price is zero"));
        }
    }

    /// <summary>
    /// Q04: unknown question type.
    /// </summary>
    private static IEnumerable<Finding> CheckType(QuestionContext context)
    {
        if (!OptionLists.QuestionTypes.ContainsKey(context.Question.TypeName) && context.Question.Script == null)
        {
            yield return context.Find(
                "Q04",
                Severity.Error,
                Loc.T(
                    $"Неизвестный тип вопроса «{context.Question.TypeName}»: игра его пропустит",
                    $"Unknown question type \"{context.Question.TypeName}\": the game will skip it"));
        }
    }

    /// <summary>
    /// Q05: wrong parameters of a secret question.
    /// </summary>
    private static IEnumerable<Finding> CheckSecret(QuestionContext context)
    {
        if (context.Question.TypeName is not (QuestionTypes.Secret or QuestionTypes.SecretPublicPrice or QuestionTypes.SecretNoQuestion))
        {
            yield break;
        }

        var problem = GetPriceProblem(context.Question)
            ?? (context.GetParameter(QuestionParameterNames.SelectionMode) is not (StepParameterValues.SetAnswererSelect_Any or StepParameterValues.SetAnswererSelect_ExceptCurrent)
                ? Loc.T("не указано, кому можно передать вопрос", "it is not specified who can get the question")
                : null);

        if (problem != null)
        {
            yield return context.Find("Q05", Severity.Warning, $"{Loc.T("Неверные параметры секрета", "Wrong parameters of the secret")}: {problem}");
        }
    }

    private static string? GetPriceProblem(Question question)
    {
        if (!question.Parameters.TryGetValue(QuestionParameterNames.Price, out var parameter) || parameter.NumberSetValue is not { } price)
        {
            return Loc.T("нет стоимости", "there is no price");
        }

        if (price.Minimum < 0 || price.Maximum < 0 || price.Step < 0)
        {
            return Loc.T("отрицательная стоимость", "the price is negative");
        }

        if (price.Minimum > price.Maximum)
        {
            return Loc.T("минимальная стоимость больше максимальной", "the minimum price is greater than the maximum one");
        }

        return price.Step > price.Maximum - price.Minimum ? Loc.T("шаг стоимости больше диапазона", "the price step is greater than the range") : null;
    }

    /// <summary>
    /// Q06: wrong answer options.
    /// </summary>
    private static IEnumerable<Finding> CheckSelection(QuestionContext context)
    {
        if (context.AnswerType != StepParameterValues.SetAnswerTypeType_Select)
        {
            yield break;
        }

        var options = context.Options ?? [];
        var filled = options.Count(option => HasContent(option.Value));

        if (filled < 2)
        {
            yield return context.Find(
                "Q06",
                Severity.Error,
                Loc.T("Нужно не менее двух вариантов ответа", "At least two answer options are required"),
                Loc.T("Игра не покажет варианты и спросит текст", "The game will not show the options and will ask for a text"));
        }

        if (context.Question.Right.FirstOrDefault() is not { } right || !options.ContainsKey(right))
        {
            yield return context.Find("Q06", Severity.Error, Loc.T("Не выбран правильный вариант", "The right option is not selected"));
        }

        foreach (var (label, option) in options)
        {
            var items = option.ContentValue ?? [];

            if (!HasContent(option))
            {
                if (filled > 1)
                {
                    yield return context.Find("Q06", Severity.Warning, Loc.T($"Вариант {label} пустой", $"Option {label} is empty"));
                }
            }
            else if (items.Count > 1)
            {
                yield return context.Find("Q06", Severity.Warning, Loc.T($"В варианте {label} играет только первый элемент", $"Only the first item of option {label} is shown"));
            }
            else if (items[0].Type is not (ContentTypes.Text or ContentTypes.Image))
            {
                yield return context.Find(
                    "Q06",
                    Severity.Warning,
                    Loc.T($"В варианте {label} может быть только текст или изображение", $"Option {label} can contain only a text or an image"));
            }
        }

        static bool HasContent(StepParameter option) => option.ContentValue?.Any(item => !string.IsNullOrWhiteSpace(item.Value)) == true;
    }

    /// <summary>
    /// Q07: the answer is not a number.
    /// </summary>
    private static IEnumerable<Finding> CheckNumber(QuestionContext context)
    {
        if (context.AnswerType != StepParameterValues.SetAnswerTypeType_Number)
        {
            yield break;
        }

        if (!TryParse(context.Question.Right.FirstOrDefault(), out _))
        {
            yield return context.Find("Q07", Severity.Error, Loc.T("Ответ должен быть целым числом", "The answer must be an integer"));
        }

        if (context.GetParameter(QuestionParameterNames.AnswerDeviation) is { Length: > 0 } deviation && (!TryParse(deviation, out var value) || value < 0))
        {
            yield return context.Find("Q07", Severity.Error, Loc.T("Допустимое отклонение должно быть целым числом не меньше нуля", "The deviation must be a non-negative integer"));
        }

        static bool TryParse(string? text, out int number) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>
    /// Q08: the point is not selected.
    /// </summary>
    private static IEnumerable<Finding> CheckPoint(QuestionContext context)
    {
        if (context.AnswerType != StepParameterValues.SetAnswerTypeType_Point)
        {
            yield break;
        }

        var parts = (context.Question.Right.FirstOrDefault() ?? "").Split(',');
        var numbers = parts.Select(part => double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : double.NaN).ToArray();

        if (numbers.Length != 3 || numbers.Any(double.IsNaN) || numbers[0] is < 0 or > 1 || numbers[1] is < 0 or > 1)
        {
            yield return context.Find("Q08", Severity.Error, Loc.T("Не указана точка на изображении", "The point on the image is not selected"));
        }

        if (QuestionSummary.GetBody(context.Question).LastOrDefault()?.Type != ContentTypes.Image)
        {
            yield return context.Find(
                "Q08",
                Severity.Error,
                Loc.T("Последним элементом вопроса должно быть изображение", "The last item of the question must be an image"),
                Loc.T("На нём игроки отмечают точку", "Players select a point on it"));
        }

        if (context.GetParameter(QuestionParameterNames.AnswerDeviation) is { Length: > 0 } text
            && (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var deviation) || deviation is < 0 or > 0.5))
        {
            yield return context.Find("Q08", Severity.Warning, Loc.T("Допустимое отклонение точки должно быть от 0 до 0,5", "The deviation of the point must be from 0 to 0.5"));
        }
    }

    /// <summary>
    /// Q09: a mini-game without an HTML file.
    /// </summary>
    private static IEnumerable<Finding> CheckClient(QuestionContext context)
    {
        if (context.AnswerType == StepParameterValues.SetAnswerTypeType_ManagedByClient
            && QuestionSummary.GetBody(context.Question).All(item => item.Type != ContentTypes.Html))
        {
            yield return context.Find("Q09", Severity.Warning, Loc.T("Нет HTML-файла с заданием", "There is no HTML file with the task"));
        }
    }

    /// <summary>
    /// Q10: unknown answer type.
    /// </summary>
    private static IEnumerable<Finding> CheckAnswerType(QuestionContext context)
    {
        if (!OptionLists.AnswerTypes.ContainsKey(context.AnswerType))
        {
            yield return context.Find(
                "Q10",
                Severity.Warning,
                Loc.T($"Неизвестный тип ответа «{context.AnswerType}»: игра спросит текст", $"Unknown answer type \"{context.AnswerType}\": the game will ask for a text"));
        }
    }

    /// <summary>
    /// Q11: wrong time for the answer.
    /// </summary>
    private static IEnumerable<Finding> CheckAnswerDuration(QuestionContext context)
    {
        if (context.GetParameter(QuestionParameterNames.AnswerDuration) is { } duration
            && (!int.TryParse(duration, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds == 0))
        {
            yield return context.Find("Q11", Severity.Warning, Loc.T($"Неверное время на ответ: «{duration}»", $"Wrong time for the answer: \"{duration}\""));
        }
    }

    /// <summary>
    /// Q12: the completion mode does not work.
    /// </summary>
    private static IEnumerable<Finding> CheckCompletionMode(QuestionContext context)
    {
        if (context.GetParameter(QuestionParameterNames.CompletionMode) is { } mode
            && (mode != StepParameterValues.AskAnswerCompletionMode_FirstCorrect || context.Question.TypeName != QuestionTypes.ForAll))
        {
            yield return context.Find("Q12", Severity.Warning, Loc.T("Параметр завершения не действует", "The completion mode has no effect"));
        }
    }

    /// <summary>
    /// Q13: parameters of another answer type.
    /// </summary>
    private static IEnumerable<Finding> CheckExtraParameters(QuestionContext context)
    {
        var hasOptions = context.Options is { Count: > 0 } && context.AnswerType != StepParameterValues.SetAnswerTypeType_Select;

        var hasDeviation = context.GetParameter(QuestionParameterNames.AnswerDeviation) != null
            && context.AnswerType is not (StepParameterValues.SetAnswerTypeType_Number or StepParameterValues.SetAnswerTypeType_Point);

        if (hasOptions || hasDeviation)
        {
            yield return context.Find(
                "Q13",
                Severity.Warning,
                Loc.T("Лишние параметры ответа", "There are extra answer parameters"),
                Loc.T(
                    "Они остались от другого типа ответа и не используются. Возможно, тип ответа указан неверно",
                    "They have been left from another answer type and are not used. Maybe the answer type is wrong"));
        }
    }

    /// <summary>
    /// Q14: answer options are written in a wrong order.
    /// </summary>
    private static IEnumerable<Finding> CheckOptionOrder(QuestionContext context)
    {
        if (context.AnswerType == StepParameterValues.SetAnswerTypeType_Select && context.Options is { } options && !options.Keys.SequenceEqual(SortLabels(options.Keys)))
        {
            yield return context.Find(
                "Q14",
                Severity.Warning,
                Loc.T("Варианты ответа перепутаны местами", "Answer options are in a wrong order"),
                string.Join(", ", options.Keys))
                with { Fix = new FindingFix(FixKind.SortOptions, context.Question) };
        }
    }

    /// <summary>
    /// Sorts labels of options: A, B, ... Z, A1, A2.
    /// </summary>
    internal static IEnumerable<string> SortLabels(IEnumerable<string> labels) => labels
        .OrderBy(label => label.Length)
        .ThenBy(label => label, StringComparer.Ordinal);

    /// <summary>
    /// Q15: empty, long and repeated answers.
    /// </summary>
    private static IEnumerable<Finding> CheckAnswerTexts(QuestionContext context)
    {
        if (!PackageTexts.HasTextAnswers(context.AnswerType))
        {
            yield break;
        }

        var right = context.Question.Right.Where(answer => !string.IsNullOrWhiteSpace(answer)).Select(answer => answer.Trim()).ToArray();
        var wrong = context.Question.Wrong.Where(answer => !string.IsNullOrWhiteSpace(answer)).Select(answer => answer.Trim()).ToArray();
        var comparer = StringComparer.CurrentCultureIgnoreCase;

        if (right.Length > 0 && right.Length < context.Question.Right.Count)
        {
            yield return context.Find(
                "Q15",
                Severity.Error,
                Loc.T("Среди правильных ответов есть пустой", "One of right answers is empty"),
                Loc.T("При автоматической проверке игра засчитает любой ответ игрока", "The game will accept any answer of a player when it checks answers itself"))
                with { Fix = new FindingFix(FixKind.RemoveEmptyAnswers, context.Question) };
        }

        foreach (var answer in right.Concat(wrong).Where(answer => answer.Length > Limits.TextLength))
        {
            yield return context.Find(
                "Q15",
                Severity.Warning,
                Loc.T($"Слишком длинный ответ: {answer.Length} символов", $"The answer is too long: {answer.Length} characters"),
                Loc.T($"Игрок может ввести не больше {Limits.TextLength}", $"A player can type no more than {Limits.TextLength}"));
        }

        foreach (var answer in GetRepeated(right).Concat(GetRepeated(wrong)))
        {
            yield return context.Find("Q15", Severity.Warning, Loc.T($"Ответ «{answer}» повторяется", $"Answer \"{answer}\" is repeated"));
        }

        foreach (var answer in right.Intersect(wrong, comparer))
        {
            yield return context.Find(
                "Q15",
                Severity.Warning,
                Loc.T($"Ответ «{answer}» указан и среди правильных, и среди неправильных", $"Answer \"{answer}\" is both right and wrong"));
        }

        IEnumerable<string> GetRepeated(string[] answers) => answers.GroupBy(answer => answer, comparer).Where(group => group.Skip(1).Any()).Select(group => group.Key);
    }

    /// <summary>
    /// Q17: unbalanced brackets.
    /// </summary>
    private static IEnumerable<Finding> CheckBrackets(QuestionContext context)
    {
        var texts = new List<(string Title, string Text)> { (VmResources.QText, context.Question.GetText()) };

        if (PackageTexts.HasTextAnswers(context.AnswerType))
        {
            texts.Add((VmResources.QAnswer, context.Question.Right.FirstOrDefault() ?? ""));
        }

        texts.Add((VmResources.Source, context.Question.Info.Sources.FirstOrDefault() ?? ""));
        texts.Add((VmResources.Comment, context.Question.Info.Comments.Text));

        foreach (var (title, text) in texts)
        {
            if (!text.ValidateTextBrackets())
            {
                yield return context.Find("Q17", Severity.Warning, $"{VmResources.WrongBrackets} ({title}): {QuestionSummary.ToSingleLine(text)}");
            }
        }
    }

    /// <summary>
    /// Q18: the same question is used twice, for example, a copy has not been edited.
    /// </summary>
    public static IEnumerable<Finding> CheckRepeated(IReadOnlyCollection<QuestionContext> questions)
    {
        var groups = questions
            .Where(context => !context.IsEmpty && context.Question.HasContent() && context.Question.HasAnswer())
            .GroupBy(context => GetKey(context.Question));

        foreach (var group in groups)
        {
            var original = group.First();

            foreach (var copy in group.Skip(1))
            {
                yield return copy.Find(
                    "Q18",
                    Severity.Warning,
                    Loc.T("Такой же вопрос уже есть в пакете", "The package already contains the same question"),
                    $"{original.Group} › {original.Element}");
            }
        }

        static string GetKey(Question question) => string.Join(
            '\0',
            question.GetContent().Select(item => $"{item.Type}\u0001{item.Value.Trim()}").Append("\u0002").Concat(question.Right.Select(answer => answer.Trim())));
    }

    /// <summary>
    /// Q19: questions with different answers have the same text and nothing else. Usually it is a stub which has to be replaced.
    /// </summary>
    public static IEnumerable<Finding> CheckStubs(IReadOnlyCollection<QuestionContext> questions)
    {
        var groups = questions
            .Where(context => !context.IsEmpty && context.Question.HasContent() && !context.Question.HasQuestionMedia())
            .GroupBy(context => context.Question.GetText().Trim());

        foreach (var group in groups.Where(group => group.Select(context => context.Question.Right.FirstOrDefault()?.Trim()).Distinct().Skip(1).Any()))
        {
            var count = group.Count();

            yield return group.First().Find(
                "Q19",
                Severity.Info,
                Loc.T(
                    $"Одинаковый текст в {count} {Loc.Plural(count, "вопросе", "вопросах", "вопросах")}: «{QuestionSummary.ToSingleLine(group.Key).LeaveFirst(100)}»",
                    $"The same text in {count} questions: \"{QuestionSummary.ToSingleLine(group.Key).LeaveFirst(100)}\""),
                Loc.T("Ответы разные, а медиафайлов нет. Возможно, это заготовки", "Answers are different and there are no media files. Maybe these are stubs"));
        }
    }
}
