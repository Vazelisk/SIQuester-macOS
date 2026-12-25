using SIEngine.Core;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using System.Globalization;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Splits a question into steps with the times used by the game.
/// </summary>
/// <remarks>
/// The question is played in advance by the engine that is used by the player view model, with the same options.
/// So every step except the announcement matches one "Play" command of the view model.
/// </remarks>
internal sealed class PlayTimeline
{
    private PlayTimeline(List<PlayStep> steps)
    {
        Steps = steps;
        AnswerIndex = steps.FindIndex(step => step.Kind == PlayStepKind.Answer);
    }

    /// <summary>
    /// Question steps. There is always at least one step.
    /// </summary>
    public IReadOnlyList<PlayStep> Steps { get; }

    /// <summary>
    /// Index of the step that shows the right answer or -1.
    /// </summary>
    public int AnswerIndex { get; }

    /// <summary>
    /// Creates a timeline.
    /// </summary>
    /// <param name="question">Question to play.</param>
    /// <param name="defaultTypeName">Type of round questions which have no explicit type.</param>
    public static PlayTimeline Create(Question question, string defaultTypeName)
    {
        var recorder = new Recorder();

        var engine = new QuestionEngine(
            question,
            new QuestionEngineOptions { FalseStarts = FalseStartMode.Enabled, ShowSimpleRightAnswers = true, DefaultTypeName = defaultTypeName },
            recorder);

        if (engine.UnsupportedQuestion)
        {
            return new PlayTimeline([CreateNote(
                Loc.T("Вопрос пропускается", "The question is skipped"),
                string.Format(
                    CultureInfo.CurrentUICulture,
                    Loc.T("Тип вопроса «{0}» не описан: игра его пропустит", "Question type \"{0}\" has no script: the game will skip it"),
                    question.TypeName))]);
        }

        while (engine.CanNext)
        {
            recorder.Moves.Add(new Move());

            if (!engine.PlayNext())
            {
                break;
            }
        }

        var steps = new List<PlayStep>();

        if (question.Script == null && GetAnnouncedType(question.TypeName, defaultTypeName) != null)
        {
            steps.Add(CreateAnnouncement(question.TypeName, recorder));
        }

        var frames = recorder.Moves.Where(move => !move.IsAnswer && move.Items.Count > 0).ToList();
        steps.AddRange(recorder.Moves.Select(move => CreateStep(question, recorder, frames, move)));

        return new PlayTimeline(steps);
    }

    /// <summary>
    /// Gets a type that is announced by the game. Default types are not announced.
    /// </summary>
    internal static string? GetAnnouncedType(string typeName, string defaultTypeName) => typeName switch
    {
        QuestionTypes.Default or QuestionTypes.Simple or QuestionTypes.WithButton => null,
        QuestionTypes.ForYourself => QuestionTypes.NoRisk,
        _ => typeName == defaultTypeName ? null : typeName
    };

    private static PlayStep CreateNote(string title, string note) => new(PlayStepKind.Content, title, [], PlayTimes.Note, Note: note);

    private static PlayStep CreateAnnouncement(string typeName, Recorder recorder)
    {
        var details = new List<string>();

        if (!string.IsNullOrEmpty(recorder.ThemeName))
        {
            details.Add($"{Resources.Theme}: {recorder.ThemeName}");
        }

        if (recorder.Price != null)
        {
            details.Add($"{Resources.Price}: {GetPriceText(recorder.Price)}");
        }

        return new PlayStep(
            PlayStepKind.Announcement,
            $"{Resources.QuestionType}: {OptionLists.GetName(OptionLists.QuestionTypes, typeName)}",
            [],
            PlayTimes.Announcement,
            Note: string.Join(". ", details));
    }

    /// <summary>
    /// Describes prices which can be selected by the player.
    /// </summary>
    internal static string GetPriceText(NumberSet price)
    {
        if (price.Maximum == 0)
        {
            return Resources.NumberSetModeMinimumOrMaximumInRound;
        }

        if (price.Minimum == price.Maximum)
        {
            return price.Maximum.ToString(CultureInfo.CurrentUICulture);
        }

        if (price.Step == price.Maximum - price.Minimum)
        {
            return string.Format(CultureInfo.CurrentUICulture, Loc.T("{0} или {1}", "{0} or {1}"), price.Minimum, price.Maximum);
        }

        var range = $"{price.Minimum}–{price.Maximum}";
        return price.Step > 0 ? string.Format(CultureInfo.CurrentUICulture, Loc.T("{0} с шагом {1}", "{0}, step {1}"), range, price.Step) : range;
    }

    /// <summary>
    /// Creates a step for one move of the engine.
    /// </summary>
    /// <param name="question">Played question.</param>
    /// <param name="recorder">Remembered engine actions.</param>
    /// <param name="frames">Moves which show parts of the question.</param>
    /// <param name="move">Move to describe.</param>
    private static PlayStep CreateStep(Question question, Recorder recorder, List<Move> frames, Move move)
    {
        var (duration, hasOpenMedia) = PlayTimes.GetContent(move.Items, move.IsAnswer, move.IsLast);

        if (move.IsAnswer)
        {
            return new PlayStep(
                PlayStepKind.Answer,
                ViewModel.Properties.Resources.RightAnswer,
                move.Items,
                duration > PlayTimes.Reflection ? duration : PlayTimes.Reflection,
                hasOpenMedia,
                GetAnswerNote(question, move, recorder.HasOptions),
                move.Point);
        }

        var frameTitle = GetFrameTitle(frames, move);

        if (move.Ask is { } ask)
        {
            var title = ask.HasButton
                ? Loc.T("Игроки нажимают на кнопку", "Players press the button")
                : recorder.IsSingleAnswerer
                    ? Loc.T("Игрок отвечает", "The player answers")
                    : Loc.T("Отвечают все игроки", "All players answer");

            return new PlayStep(
                PlayStepKind.Answering,
                frameTitle.Length > 0 ? $"{frameTitle} · {title}" : title,
                move.Items,
                PlayTimes.GetAnswering(ask.HasButton, recorder.IsSingleAnswerer, ask.Duration),
                Note: frames.Count == 0 && question.GetContent().All(item => item.Value.Length == 0)
                    ? Loc.T("В вопросе нет содержимого", "The question has no content")
                    : null);
        }

        if (move.Items.Count > 0)
        {
            return new PlayStep(PlayStepKind.Content, frameTitle, move.Items, duration, hasOpenMedia);
        }

        // A bonus: the price is credited and nothing is asked
        return CreateNote(Loc.T("Вопрос не задаётся", "Nothing is asked"), Resources.SecretNoQuestion);
    }

    /// <summary>
    /// Explains why there is no right answer on the board.
    /// </summary>
    private static string? GetAnswerNote(Question question, Move move, bool hasOptions)
    {
        if (move.Items.Any(item => item.Value.Length > 0) || move.Point != null || hasOptions && question.Right.Any(answer => answer.Length > 0))
        {
            return null;
        }

        return question.Parameters.TryGetValue(QuestionParameterNames.AnswerType, out var type) && type.SimpleValue == StepParameterValues.SetAnswerTypeType_ManagedByClient
            ? Loc.T("Ответ проверяет сама мини-игра", "The answer is checked by the mini-game itself")
            : Loc.T("Правильный ответ не задан", "There is no right answer");
    }

    /// <summary>
    /// Creates a title for a part of the question. Pictures and videos shown one after another are called frames.
    /// </summary>
    private static string GetFrameTitle(List<Move> frames, Move move)
    {
        if (!frames.Contains(move))
        {
            return "";
        }

        var types = string.Join(" + ", move.Items.Select(item => GetTypeName(item.Type)).Distinct());

        if (frames.Count == 1)
        {
            return $"{Resources.Question} · {types}";
        }

        var format = frames.SelectMany(frame => frame.Items).All(item => item.Type is ContentTypes.Image or ContentTypes.Video)
            ? Loc.T("Кадр {0} из {1} · {2}", "Frame {0} of {1} · {2}")
            : Loc.T("Часть {0} из {1} · {2}", "Part {0} of {1} · {2}");

        return string.Format(CultureInfo.CurrentUICulture, format, frames.IndexOf(move) + 1, frames.Count, types);
    }

    private static string GetTypeName(string type) => type == ContentTypes.Text ? Resources.Text : OptionLists.GetName(OptionLists.MediaTypes, type);

    /// <summary>
    /// Everything that happens between two pauses of the engine.
    /// </summary>
    private sealed class Move
    {
        public List<ContentItem> Items { get; } = [];

        public bool IsLast { get; set; }

        public bool IsAnswer { get; set; }

        public (bool HasButton, int Duration)? Ask { get; set; }

        public string? Point { get; set; }
    }

    /// <summary>
    /// Remembers engine actions. Results of all methods must be the same as in the player view model.
    /// </summary>
    private sealed class Recorder : IQuestionEnginePlayHandler
    {
        private bool _isAnswer;

        public List<Move> Moves { get; } = [];

        public bool IsSingleAnswerer { get; private set; } = true;

        public bool HasOptions { get; private set; }

        public string? ThemeName { get; private set; }

        public NumberSet? Price { get; private set; }

        public void OnQuestionContent(IReadOnlyCollection<ContentItem> content, bool isLast)
        {
            var move = Moves[^1];
            move.Items.AddRange(content);
            move.IsLast = isLast;
            move.IsAnswer = _isAnswer;
        }

        public void OnAskAnswer(string mode, int duration) => Moves[^1].Ask = (mode == StepParameterValues.AskAnswerMode_Button, duration);

        public void OnAnswerStart()
        {
            _isAnswer = true;
            Moves[^1].IsAnswer = true;
        }

        public bool OnSetAnswerer(string mode, string? select, string? stakeVisibility)
        {
            IsSingleAnswerer = mode != StepParameterValues.SetAnswererMode_All
                && (mode != StepParameterValues.SetAnswererMode_Stake || select != StepParameterValues.SetAnswererSelect_AllPossible);

            return false;
        }

        public bool OnSetTheme(string themeName)
        {
            ThemeName = themeName;
            return false;
        }

        public bool OnAnnouncePrice(NumberSet availableRange)
        {
            Price = availableRange;
            return false;
        }

        public bool OnSetPrice(string mode, NumberSet? availableRange)
        {
            Price = availableRange ?? Price;
            return false;
        }

        public bool OnAnswerOptions(AnswerOption[] answerOptions, IReadOnlyList<ContentItem[]> screenContentSequence)
        {
            HasOptions = true;
            return false;
        }

        public bool OnRightAnswerOption(string rightOptionLabel) => HasOptions;

        public bool OnRightAnswerPoint(string rightAnswer)
        {
            Moves[^1].Point = rightAnswer;
            return false;
        }

        public void OnQuestionStart(bool buttonsRequired, ICollection<string> rightAnswers, Action skipQuestionCallback) { }

        public void OnContentStart(IReadOnlyList<ContentItem> contentItems, Action<int> moveToContentCallback) { }

        public void OnSimpleRightAnswerStart() { }

        public bool OnRightAnswer() => false;

        public bool OnButtonPressStart() => false;

        public bool OnAccept() => false;

        public bool OnNumericAnswerType(int deviation) => false;

        public bool OnPointAnswerType(double deviation) => false;

        public bool OnClientAnswerType() => false;
    }
}
