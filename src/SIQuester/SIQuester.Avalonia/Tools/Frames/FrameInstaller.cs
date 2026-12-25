using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Tools.Wizards;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;
using System.Globalization;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Adds films to a document. Every operation is a single undo step.
/// </summary>
internal static class FrameInstaller
{
    /// <summary>
    /// Adds films to selected places.
    /// </summary>
    /// <param name="document">Document.</param>
    /// <param name="films">Films and their places.</param>
    /// <param name="isReplaced">Replace the content of existing questions. Otherwise, pictures are added to it.</param>
    /// <returns>Questions of films in the same order.</returns>
    public static IReadOnlyList<QuestionViewModel> Add(QDocument document, IReadOnlyList<(FilmContent Film, FramePlace Place)> films, bool isReplaced = false)
    {
        var result = new List<QuestionViewModel>();
        var newThemes = new Dictionary<int, ThemeViewModel>();

        using var change = document.OperationsManager.BeginComplexChange();

        foreach (var (film, place) in films)
        {
            if (place.Question is { } question)
            {
                Fill(document, question, film, isReplaced);
                result.Add(question);
                continue;
            }

            if (place.Theme is not { } theme && !newThemes.TryGetValue(place.NewTheme, out theme))
            {
                theme = newThemes[place.NewTheme] = AddTheme(document.Package);
            }

            result.Add(AddQuestion(document, theme, film));
        }

        change.Commit();
        return result;
    }

    /// <summary>
    /// Creates new rounds and themes for films.
    /// </summary>
    /// <param name="document">Document.</param>
    /// <param name="films">Films.</param>
    /// <param name="options">Distribution of questions over themes and rounds.</param>
    /// <param name="placement">Place of new rounds.</param>
    /// <param name="round">Round for new themes.</param>
    /// <returns>Questions of films in the same order.</returns>
    public static IReadOnlyList<QuestionViewModel> AddThemes(
        QDocument document,
        IReadOnlyList<FilmContent> films,
        StructureOptions options,
        DraftPlacement placement,
        RoundViewModel? round)
    {
        using var change = document.OperationsManager.BeginComplexChange();

        var questions = films.Select(film => CreateQuestion(document, film)).ToArray();
        DraftInstaller.AddToDocument(document, CreateDraft(questions, options), [], placement, round);
        change.Commit();

        // The order can be changed by options
        var all = document.Package.Rounds.SelectMany(item => item.Themes).SelectMany(theme => theme.Questions).ToArray();
        return [.. questions.Select(question => all.First(item => item.Model == question))];
    }

    /// <summary>
    /// Creates a structure for questions. It is also used to show the user what will be created.
    /// </summary>
    public static PackageDraft CreateDraft(IReadOnlyList<Question> questions, StructureOptions options)
    {
        var drafts = questions.Select((question, index) => new DraftQuestion(question) { Number = index + 1 }).ToArray();
        return new PackageDraft(StructureBuilder.Build(drafts, options), new DraftMedia([]), []);
    }

    private static Question CreateQuestion(QDocument document, FilmContent film)
    {
        var question = new Question();
        question.Parameters[QuestionParameterNames.Question] = QuestionFactory.CreateContent(film.CreateBody(document));

        if (film.CreateAnswer(document) is { Count: > 0 } answer)
        {
            question.Parameters[QuestionParameterNames.Answer] = QuestionFactory.CreateContent(answer);
        }

        question.Right.AddRange(film.Answers.Count > 0 ? film.Answers : [""]);
        return question;
    }

    private static QuestionViewModel AddQuestion(QDocument document, ThemeViewModel theme, FilmContent film)
    {
        var question = CreateQuestion(document, film);
        question.Price = theme.OwnerRound == null ? 0 : theme.DetectNextQuestionPrice(theme.OwnerRound);

        var result = new QuestionViewModel(question);
        theme.Questions.Add(result);
        return result;
    }

    /// <summary>
    /// Adds a theme to the last ordinary round. Creates the round if there is none.
    /// </summary>
    public static ThemeViewModel AddTheme(PackageViewModel package)
    {
        var round = package.Rounds.LastOrDefault(item => item.Model.Type != RoundTypes.Final);

        if (round == null)
        {
            round = new RoundViewModel(new Round { Name = Format(StructureOptions.DefaultRoundTemplate, 1), Type = RoundTypes.Standart }) { IsExpanded = true };
            package.Rounds.Insert(0, round);
        }

        var theme = new ThemeViewModel(new Theme { Name = Format(StructureOptions.DefaultThemeTemplate, package.Rounds.Sum(item => item.Themes.Count) + 1) });
        round.Themes.Add(theme);
        return theme;
    }

    private static string Format(string template, int number) => template.Replace(StructureOptions.NumberPlace, number.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Adds pictures and titles to an existing question.
    /// </summary>
    private static void Fill(QDocument document, QuestionViewModel question, FilmContent film, bool isReplaced)
    {
        if (question.Model.Price == Question.InvalidPrice)
        {
            question.SwitchEmpty.Execute(null);
        }

        if (NodeCommands.GetBody(question) is not { } body)
        {
            // The body is described by a script, for example
            question.Parameters.RemoveParameter(QuestionParameterNames.Question);
            question.Parameters.AddParameter(QuestionParameterNames.Question, new StepParameterViewModel(question, QuestionFactory.CreateContent([QuestionFactory.CreateText("")])));
            body = NodeCommands.GetBody(question)!;
        }

        AddContent(body, film.CreateBody(document), isReplaced || IsNoteOnly(body));

        if (film.CreateAnswer(document) is { Count: > 0 } answer)
        {
            if (question.Parameters.TryGetValue(QuestionParameterNames.Answer, out var parameter) && parameter.ContentValue is { } content)
            {
                AddContent(content, answer, isReplaced);
            }
            else
            {
                question.Parameters.AddAnswer(new StepParameterViewModel(question, QuestionFactory.CreateContent(answer)));
            }
        }

        // The answer can be also a number, a point or a letter of an option
        if (question.Parameters.AnswerType == StepParameterValues.SetAnswerTypeType_Text)
        {
            AddAnswers(question.Right, film.Answers);
        }
    }

    /// <summary>
    /// The wizard which creates a package from a list of answers leaves a note instead of pictures.
    /// </summary>
    private static bool IsNoteOnly(ContentItemsViewModel body) =>
        body.Count == 1 && body[0].Model is { Type: ContentTypes.Text } item && item.Value == MediaPackageOptions.DefaultMissingFilesText;

    /// <summary>
    /// Adds items to the end of the list or instead of all existing ones.
    /// </summary>
    private static void AddContent(ContentItemsViewModel list, IReadOnlyList<ContentItem> items, bool isReplaced)
    {
        var old = isReplaced ? list.ToArray() : [];
        ContentOperations.Insert(list, list.Count, items);

        // Old items are removed last: files which are used by both must stay in the package
        if (old.Length > 0)
        {
            ContentOperations.Remove(list, old);
        }
    }

    /// <summary>
    /// Adds titles which the question does not have yet.
    /// </summary>
    private static void AddAnswers(AnswersViewModel answers, IReadOnlyList<string> titles)
    {
        foreach (var title in titles)
        {
            if (answers.Any(answer => FilmTitle.GetKey(answer) == FilmTitle.GetKey(title)))
            {
                continue;
            }

            if (answers.Count == 1 && string.IsNullOrWhiteSpace(answers[0]))
            {
                answers[0] = title;
            }
            else
            {
                answers.Add(title);
            }
        }
    }
}
