using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Services;
using Resources = SIQuester.Properties.Resources;
using VmResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Tools.Bulk;

/// <summary>
/// Describes a change of a package item.
/// </summary>
/// <param name="Path">Item position before the change.</param>
/// <param name="Round">Name of the round.</param>
/// <param name="Theme">Name of the theme. It is empty for changes of the round itself.</param>
/// <param name="Element">Title of the changed item: a question price, "Тема" or "Раунд".</param>
/// <param name="Property">Title of the changed property.</param>
/// <param name="OldValue">Value before the change.</param>
/// <param name="NewValue">Value after the change.</param>
internal sealed record BulkChange(ItemPath Path, string Round, string Theme, string Element, string Property, string OldValue, string NewValue);

/// <summary>
/// Shows what bulk operations will do without changing the document.
/// </summary>
/// <remarks>
/// Operations are applied to a copy of the package and the copy is compared with the original,
/// so the preview always corresponds to the real result. The copy has no media files and does not affect anything.
/// </remarks>
internal sealed class BulkPreview
{
    public static BulkPreview Empty { get; } = new([], []);

    /// <summary>
    /// Changes in the order of the document.
    /// </summary>
    public IReadOnlyList<BulkChange> Changes { get; }

    /// <summary>
    /// Notes about skipped items.
    /// </summary>
    public IReadOnlyList<string> Notes { get; }

    public int QuestionCount { get; }

    public int ThemeCount { get; }

    public int RoundCount { get; }

    private BulkPreview(IReadOnlyList<BulkChange> changes, IReadOnlyList<string> notes)
    {
        Changes = changes;
        Notes = notes;

        var paths = changes.Select(change => change.Path).Distinct().ToArray();
        QuestionCount = paths.Count(path => path.Question != -1);
        ThemeCount = paths.Count(path => path is { Question: -1, Theme: not -1 });
        RoundCount = paths.Count(path => path.Theme == -1);
    }

    /// <summary>
    /// Creates a preview. Can be executed in background when the package is not used by anyone else.
    /// </summary>
    /// <param name="package">Copy of the document package. It is not changed.</param>
    /// <param name="items">Positions of selected items.</param>
    /// <param name="operations">Operations to apply.</param>
    /// <param name="services">Application services.</param>
    public static BulkPreview Create(Package package, IReadOnlyCollection<ItemPath> items, IReadOnlyCollection<BulkOperation> operations, IServiceProvider services)
    {
        if (items.Count == 0 || operations.Count == 0)
        {
            return Empty;
        }

        // Life of temporary documents must not be reflected in the application log
        var factory = ActivatorUtilities.CreateInstance<DocumentViewModelFactory>(services, NullLoggerFactory.Instance);

        using var document = factory.CreateViewModelFor(SIDocument.Create(package.Clone()));
        var copies = GetItems(document.Package).ToArray();

        var selection = new BulkSelection(document, items.Select(item => item.Find(document.Package)).OfType<IItemViewModel>());
        var notes = BulkEditor.Apply(selection, operations);

        return new BulkPreview([.. copies.SelectMany(item => Compare(package, item.Path, item.Item))], notes.Texts);
    }

    /// <summary>
    /// Enumerates all rounds, themes and questions with their positions.
    /// </summary>
    internal static IEnumerable<(ItemPath Path, IItemViewModel Item)> GetItems(PackageViewModel package)
    {
        foreach (var (roundIndex, round) in package.Rounds.Index())
        {
            yield return (new ItemPath(roundIndex), round);

            foreach (var (themeIndex, theme) in round.Themes.Index())
            {
                yield return (new ItemPath(roundIndex, themeIndex), theme);

                foreach (var (questionIndex, question) in theme.Questions.Index())
                {
                    yield return (new ItemPath(roundIndex, themeIndex, questionIndex), question);
                }
            }
        }
    }

    #region Comparison

    private static IEnumerable<BulkChange> Compare(Package package, ItemPath path, IItemViewModel item)
    {
        var round = package.Rounds[path.Round];
        var theme = path.Theme == -1 ? null : round.Themes[path.Theme];
        var question = path.Question == -1 ? null : theme!.Questions[path.Question];

        var changes = item switch
        {
            RoundViewModel newRound => CompareRounds(round, newRound.Model),
            ThemeViewModel newTheme => CompareThemes(theme!, newTheme.Model),
            QuestionViewModel newQuestion => CompareQuestions(question!, newQuestion, path.Question),
            _ => []
        };

        var (roundName, themeName) = (GetName(round.Name), theme == null ? "" : GetName(theme.Name));

        var element = question != null
            ? question.Price == Question.InvalidPrice ? Resources.EmptyQuestion : question.Price.ToString()
            : theme != null ? Resources.Theme : Resources.Round;

        foreach (var (property, oldValue, newValue) in changes)
        {
            if (oldValue != newValue)
            {
                yield return new BulkChange(path, roundName, themeName, element, property, oldValue, newValue);
            }
        }

        static string GetName(string name) => string.IsNullOrWhiteSpace(name) ? Resources.Empty : QuestionSummary.ToSingleLine(name);
    }

    private static IEnumerable<(string Property, string OldValue, string NewValue)> CompareRounds(Round oldRound, Round newRound) =>
    [
        (Resources.Title, oldRound.Name, newRound.Name),
        (Resources.Type, OptionLists.GetName(OptionLists.RoundTypes, oldRound.Type), OptionLists.GetName(OptionLists.RoundTypes, newRound.Type)),
        .. CompareInfo(oldRound.Info, newRound.Info)
    ];

    private static IEnumerable<(string Property, string OldValue, string NewValue)> CompareThemes(Theme oldTheme, Theme newTheme) =>
    [
        (Resources.Title, oldTheme.Name, newTheme.Name),
        .. CompareInfo(oldTheme.Info, newTheme.Info)
    ];

    private static IEnumerable<(string Property, string OldValue, string NewValue)> CompareQuestions(Question oldQuestion, QuestionViewModel question, int oldIndex)
    {
        var newQuestion = question.Model;
        var newIndex = question.OwnerTheme!.Questions.IndexOf(question);

        yield return (Loc.T("Место в теме", "Place in the theme"), $"{oldIndex + 1}", $"{newIndex + 1}");
        yield return (Resources.Price, oldQuestion.Price.ToString(), newQuestion.Price.ToString());

        yield return (
            Resources.QuestionType,
            OptionLists.GetName(OptionLists.QuestionTypes, oldQuestion.TypeName),
            OptionLists.GetName(OptionLists.QuestionTypes, newQuestion.TypeName));

        foreach (var parameter in CompareParameters(oldQuestion, newQuestion))
        {
            yield return parameter;
        }

        foreach (var content in CompareContent(oldQuestion, newQuestion, QuestionParameterNames.Question, VmResources.QText))
        {
            yield return content;
        }

        foreach (var content in CompareContent(oldQuestion, newQuestion, QuestionParameterNames.Answer, Loc.T("Сложный ответ", "Complex answer")))
        {
            yield return content;
        }

        yield return (
            Resources.AnswerType,
            OptionLists.GetName(OptionLists.AnswerTypes, QuestionSummary.GetAnswerType(oldQuestion)),
            OptionLists.GetName(OptionLists.AnswerTypes, QuestionSummary.GetAnswerType(newQuestion)));

        yield return (Resources.AnswerOptions, GetOptions(oldQuestion), GetOptions(newQuestion));
        yield return (Resources.Answer, QuestionSummary.GetAnswer(oldQuestion), QuestionSummary.GetAnswer(newQuestion));
        yield return (Resources.WrongAnswers, string.Join(", ", oldQuestion.Wrong), string.Join(", ", newQuestion.Wrong));

        foreach (var info in CompareInfo(oldQuestion.Info, newQuestion.Info))
        {
            yield return info;
        }
    }

    /// <summary>
    /// Compares simple parameters: they appear and disappear together with the question type.
    /// </summary>
    private static IEnumerable<(string Property, string OldValue, string NewValue)> CompareParameters(Question oldQuestion, Question newQuestion)
    {
        foreach (var name in oldQuestion.Parameters.Keys.Union(newQuestion.Parameters.Keys))
        {
            if (name is QuestionParameterNames.AnswerType or QuestionParameterNames.AnswerDeviation) // They are a part of the answer
            {
                continue;
            }

            var oldParameter = oldQuestion.Parameters.GetValueOrDefault(name);
            var newParameter = newQuestion.Parameters.GetValueOrDefault(name);

            if ((oldParameter ?? newParameter)!.Type is StepParameterTypes.Content or StepParameterTypes.Group)
            {
                continue;
            }

            // The question itself has a price too, and it is shown in the table by its title
            var title = name switch
            {
                QuestionParameterNames.Theme => Loc.T("Тема секрета", "Secret theme"),
                QuestionParameterNames.Price => Loc.T("Стоимость секрета", "Secret price"),
                _ => OptionLists.GetName(OptionLists.ParameterNames, name)
            };

            yield return (title, GetParameterValue(name, oldParameter), GetParameterValue(name, newParameter));
        }
    }

    private static string GetParameterValue(string name, StepParameter? parameter) => parameter switch
    {
        null => Loc.T("нет", "none"),
        { Type: StepParameterTypes.NumberSet } => parameter.NumberSetValue is null or { Minimum: 0, Maximum: 0 }
            ? Resources.NumberSetModeMinimumOrMaximumInRound
            : parameter.NumberSetValue.ToString(),
        _ when name == QuestionParameterNames.SelectionMode => OptionLists.GetName(OptionLists.SelectionModes, parameter.SimpleValue),
        _ when parameter.SimpleValue.Length == 0 => Loc.T("не задано", "not set"),
        _ => parameter.SimpleValue
    };

    private static IEnumerable<(string Property, string OldValue, string NewValue)> CompareContent(
        Question oldQuestion,
        Question newQuestion,
        string parameterName,
        string title)
    {
        var oldItems = QuestionSummary.GetItems(oldQuestion, parameterName);
        var newItems = QuestionSummary.GetItems(newQuestion, parameterName);

        // Bulk operations never add or remove content items
        foreach (var (oldItem, newItem) in oldItems.Zip(newItems))
        {
            if (oldItem.Type == ContentTypes.Text)
            {
                yield return (title, oldItem.Value, newItem.Value);
            }
        }

        yield return (Resources.Duration, QuestionSummary.GetDuration(oldItems), QuestionSummary.GetDuration(newItems));
        yield return (Loc.T("Размещение", "Placement"), GetPlacement(oldItems), GetPlacement(newItems));
        yield return (Loc.T("Показ вместе со следующим", "Shown together with the next"), GetJoined(oldItems), GetJoined(newItems));
    }

    private static string GetPlacement(IReadOnlyList<ContentItem> items) => string.Join(", ", items.Select(item => item.Placement).Distinct().Select(placement => placement switch
    {
        ContentPlacements.Screen => Loc.T("на экране", "on the screen"),
        ContentPlacements.Replic => Loc.T("устно", "spoken"),
        ContentPlacements.Background => Loc.T("фоном", "in background"),
        _ => placement
    }));

    private static string GetJoined(IReadOnlyList<ContentItem> items)
    {
        var count = items.Count(item => !item.WaitForFinish);
        return count == 0 ? Loc.T("нет", "no") : Loc.T($"{count} из {items.Count}", $"{count} of {items.Count}");
    }

    private static string GetOptions(Question question) =>
        question.Parameters.TryGetValue(QuestionParameterNames.AnswerOptions, out var options) && options.GroupValue != null
            ? string.Join(", ", options.GroupValue.Select(option => $"{option.Key}: {string.Join(" ", option.Value.ContentValue?.Select(item => item.Value) ?? [])}"))
            : "";

    private static IEnumerable<(string Property, string OldValue, string NewValue)> CompareInfo(Info oldInfo, Info newInfo) =>
    [
        (Resources.Authors, string.Join(", ", oldInfo.Authors), string.Join(", ", newInfo.Authors)),
        (Resources.Sources, string.Join(", ", oldInfo.Sources), string.Join(", ", newInfo.Sources)),
        (Resources.Comments, oldInfo.Comments.Text, newInfo.Comments.Text),
        (Resources.ShowmanComments, oldInfo.ShowmanComments?.Text ?? "", newInfo.ShowmanComments?.Text ?? "")
    ];

    #endregion
}
