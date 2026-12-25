using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Workspaces.Dialogs;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Plays a question step by step: with the same times as in the game or by the user commands.
/// </summary>
/// <remarks>
/// Messages for the board are created by <see cref="QuestionPlayViewModel" />. The view model does not know about time,
/// so this class decides when the next step must be shown.
/// </remarks>
internal sealed class QuestionPlayer : INotifyPropertyChanged, IDisposable
{
    private readonly QuestionPlayViewModel _viewModel;
    private readonly PlayTimeline _timeline;

    /// <summary>
    /// Messages sent since the last start: a board connected later repeats them to show the same picture.
    /// </summary>
    private readonly List<string> _messages = [];

    private bool _isEngineStarted;
    private bool _isSeeking;
    private Exception? _stepError;
    private TimeSpan? _stepDuration;
    private TimeSpan _elapsed;
    private int _endedMediaCount;
    private int _stepIndex = -1;
    private bool _isPlaying = true;
    private bool _isFinished;
    private bool _canPlayMedia;
    private string? _error;

    public QuestionPlayer(QuestionPlayViewModel viewModel)
    {
        _viewModel = viewModel;
        Question = GetQuestion(viewModel);
        Document = GetDocument(viewModel);

        var defaultType = Question.OwnerTheme?.OwnerRound?.Model.Type == RoundTypes.Final ? QuestionTypes.StakeAll : QuestionTypes.Simple;

        _timeline = PlayTimeline.Create(Question.Model, defaultType);
        AnswerIndex = _timeline.AnswerIndex;
        Media = new PlayerMedia(Document, Question.Model);
        Caption = QuestionDescription.GetCaption(Question);
        Description = QuestionDescription.GetText(Question, defaultType);

        viewModel.SendJsonMessage += OnViewModelMessage;
        viewModel.Error += OnViewModelError;

        // Missing files are shown on the board. A message box over it would stop the playback at every such step
        viewModel.Error -= Document.OnError;
    }

    #region Access to the view model

    // The shared view model keeps the question and the document in private fields

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_originalQuestion")]
    private static extern ref QuestionViewModel GetQuestion(QuestionPlayViewModel viewModel);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_qDocument")]
    private static extern ref QDocument GetDocument(QuestionPlayViewModel viewModel);

    #endregion

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Raised when the board must process a message.
    /// </summary>
    public event Action<string>? MessageSent;

    /// <summary>
    /// Played question.
    /// </summary>
    public QuestionViewModel Question { get; }

    /// <summary>
    /// Package which contains the question.
    /// </summary>
    public QDocument Document { get; }

    /// <summary>
    /// Media files of the question.
    /// </summary>
    public PlayerMedia Media { get; }

    /// <summary>
    /// Question steps.
    /// </summary>
    public IReadOnlyList<PlayStep> Steps => _timeline.Steps;

    /// <summary>
    /// Theme name and price: this text is shown at the top of the board as in the game.
    /// </summary>
    public string Caption { get; }

    /// <summary>
    /// Describes the question: round, theme, price, type and answer settings.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Index of the right answer step or -1.
    /// </summary>
    public int AnswerIndex { get; }

    /// <summary>
    /// Index of the current step. -1 before the start.
    /// </summary>
    public int StepIndex => _stepIndex;

    /// <summary>
    /// Current step.
    /// </summary>
    public PlayStep? Step => _stepIndex >= 0 ? Steps[_stepIndex] : null;

    /// <summary>
    /// Is the next step shown automatically when the time is over.
    /// </summary>
    public bool IsPlaying
    {
        get => _isPlaying;
        private set => Set(ref _isPlaying, value);
    }

    /// <summary>
    /// The time of the last step is over.
    /// </summary>
    public bool IsFinished
    {
        get => _isFinished;
        private set => Set(ref _isFinished, value);
    }

    /// <summary>
    /// The board plays audio and video itself. Otherwise steps with audio and video wait for the user.
    /// </summary>
    public bool CanPlayMedia
    {
        get => _canPlayMedia;
        set
        {
            _canPlayMedia = value;

            if (Step is { HasOpenMedia: true })
            {
                _stepDuration = null;
                NotifyTime();
            }
        }
    }

    /// <summary>
    /// Problem with the current step.
    /// </summary>
    public string? Error
    {
        get => _error;
        private set => Set(ref _error, value);
    }

    /// <summary>
    /// Has the right answer not been shown yet.
    /// </summary>
    public bool CanShowAnswer => AnswerIndex > _stepIndex;

    /// <summary>
    /// Part of the current step which has been played, from 0 to 1.
    /// </summary>
    public double StepProgress => _isFinished
        ? 1
        : _stepDuration is { Ticks: > 0 } duration ? Math.Clamp(_elapsed / duration, 0, 1) : 0;

    /// <summary>
    /// Time left until the next step. Null when it is not known.
    /// </summary>
    public TimeSpan? Remaining => _stepDuration is { } duration ? (duration > _elapsed ? duration - _elapsed : TimeSpan.Zero) : null;

    /// <summary>
    /// Description of the current step.
    /// </summary>
    public string Title => _isFinished ? Loc.T("Вопрос завершён", "The question is over") : Step?.Title ?? "";

    /// <summary>
    /// Describes time left.
    /// </summary>
    public string TimeText
    {
        get
        {
            if (Step == null || _isFinished)
            {
                return "";
            }

            if (Remaining is not { } remaining)
            {
                return _canPlayMedia
                    ? Loc.T("Загрузка…", "Loading…")
                    : Loc.T("Нажмите «Дальше», чтобы продолжить", "Press \"Next\" to continue");
            }

            var time = TimeSpan.FromSeconds(Math.Ceiling(remaining.TotalSeconds)).ToString(@"m\:ss", CultureInfo.InvariantCulture);

            return _isPlaying
                ? $"{Loc.T("Осталось", "Time left")} {time}"
                : $"{Loc.T("Пауза, осталось", "Paused, time left")} {time}";
        }
    }

    /// <summary>
    /// Can a sound be heard now. As in the game, it goes on during the next steps until the right answer.
    /// </summary>
    private bool HasSound => Step is { Kind: PlayStepKind.Answer } answer
        ? answer.Items.Any(IsSound)
        : Steps.Take(_stepIndex + 1).Any(step => step.Items.Any(IsSound));

    /// <summary>
    /// Messages that bring a new board to the current state.
    /// </summary>
    public IReadOnlyList<string> GetState() => IsSilent ? [.. _messages, PlayerMessages.StopMedia] : [.. _messages];

    /// <summary>
    /// The user has stopped the playback of a sound.
    /// </summary>
    private bool IsSilent => !_isPlaying && HasSound;

    /// <summary>
    /// Plays the question from the beginning.
    /// </summary>
    public void Start()
    {
        IsPlaying = true;
        MoveTo(0);
    }

    /// <summary>
    /// Shows the next step or finishes the question.
    /// </summary>
    public void Next()
    {
        if (_stepIndex + 1 < Steps.Count)
        {
            MoveTo(_stepIndex + 1);
        }
        else if (!_isFinished)
        {
            Finish();
        }
    }

    /// <summary>
    /// Shows the previous step.
    /// </summary>
    public void Previous() => MoveTo(_isFinished ? _stepIndex : Math.Max(0, _stepIndex - 1));

    /// <summary>
    /// Shows the right answer at once.
    /// </summary>
    public void ShowAnswer()
    {
        if (CanShowAnswer)
        {
            MoveTo(AnswerIndex);
        }
    }

    /// <summary>
    /// Pauses or continues the automatic playback. Starts again when the question is over.
    /// </summary>
    public void TogglePlay()
    {
        if (_isFinished || _stepIndex < 0)
        {
            Start();
            return;
        }

        IsPlaying = !_isPlaying;

        if (IsSilent)
        {
            MessageSent?.Invoke(PlayerMessages.StopMedia);
        }
        else if (HasSound)
        {
            MessageSent?.Invoke(PlayerMessages.ResumeMedia);

            // The board shows only one of two states: a sound is stopped or players press the button
            if (Step?.Kind == PlayStepKind.Answering && _messages.Contains(PlayerMessages.PressButton))
            {
                MessageSent?.Invoke(PlayerMessages.PressButton);
            }
        }

        NotifyTime();
    }

    /// <summary>
    /// Shows the step with the provided index.
    /// </summary>
    /// <remarks>
    /// The engine can only move forward, so previous steps are reached from the beginning of the question.
    /// </remarks>
    public void MoveTo(int index)
    {
        index = Math.Clamp(index, 0, Steps.Count - 1);
        var firstMessage = _messages.Count;
        _isSeeking = true;

        try
        {
            if (index <= _stepIndex)
            {
                firstMessage = 0;
                _stepIndex = -1;
            }

            if (_stepIndex < 0)
            {
                Reset();
            }

            while (_stepIndex < index)
            {
                ShowNextStep();
            }
        }
        finally
        {
            _isSeeking = false;
        }

        IsFinished = false;
        OnStepChanged();

        foreach (var message in GetState().Skip(firstMessage))
        {
            MessageSent?.Invoke(message);
        }
    }

    /// <summary>
    /// Processes the passed time.
    /// </summary>
    public void Advance(TimeSpan time)
    {
        if (!_isPlaying || _isFinished || _stepIndex < 0 || _stepDuration == null)
        {
            return;
        }

        _elapsed += time;

        if (_elapsed >= _stepDuration)
        {
            Next();
        }
        else
        {
            NotifyTime();
        }
    }

    /// <summary>
    /// Processes the length of audio or video reported by the board.
    /// </summary>
    /// <param name="type">Media type.</param>
    /// <param name="length">Length of the file.</param>
    public void OnMediaOpened(string? type, TimeSpan length)
    {
        if (Step is not { } step || GetOpenMediaCount(step, type) == 0 || length <= TimeSpan.Zero)
        {
            return;
        }

        var time = length < PlayTimes.MediaLimit ? length : PlayTimes.MediaLimit;

        if (_stepDuration == null)
        {
            _elapsed = TimeSpan.Zero;
            _stepDuration = step.Duration;
        }

        _stepDuration = time > _stepDuration ? time : _stepDuration;
        NotifyTime();
    }

    /// <summary>
    /// Processes the end of audio or video.
    /// </summary>
    public void OnMediaEnded(string? type)
    {
        // A sound of the previous step can end now too
        if (Step is not { } step || GetOpenMediaCount(step, type) == 0 || ++_endedMediaCount < step.Items.Count(IsOpenMedia))
        {
            return;
        }

        _stepDuration = step.Duration > _elapsed ? step.Duration : _elapsed;
        NotifyTime();
    }

    /// <summary>
    /// Processes a playback error. The author must have time to read it, so the playback is paused.
    /// </summary>
    public void OnMediaFailed(string message)
    {
        Error = message;
        _stepDuration ??= Step?.Duration;
        IsPlaying = false;
        NotifyTime();
    }

    private static bool IsSound(ContentItem item) => item.Type is ContentTypes.Audio or ContentTypes.Video;

    /// <summary>
    /// The item is played to its end: it has no explicit duration.
    /// </summary>
    private static bool IsOpenMedia(ContentItem item) => IsSound(item) && item.Duration <= TimeSpan.Zero;

    private static int GetOpenMediaCount(PlayStep step, string? type) => step.Items.Count(item => item.Type == type && IsOpenMedia(item));

    private void Reset()
    {
        _messages.Clear();
        _messages.Add(PlayerMessages.StopMedia);
        _messages.Add(PlayerMessages.Clear);
        _messages.Add(PlayerMessages.Replic(""));
        _messages.Add(PlayerMessages.Caption(Caption));
        _messages.Add(PlayerMessages.ShowTextAtOnce);
        _isEngineStarted = false;
    }

    private void ShowNextStep()
    {
        var step = Steps[++_stepIndex];
        _stepError = null;

        if (step.Kind == PlayStepKind.Announcement)
        {
            Announce(step);
            return;
        }

        // The first command creates a new engine, shows an empty screen and plays the first step
        (_isEngineStarted ? _viewModel.Play : _viewModel.Replay).Execute(null);
        _isEngineStarted = true;

        if (_stepError != null)
        {
            _messages.AddRange(SpecialContent.GetAvailable(step, Media));
        }

        if (!string.IsNullOrEmpty(step.Note))
        {
            _messages.Add(PlayerMessages.Screen([(ContentTypes.Text, step.Note)]));
        }

        if (step.Point != null)
        {
            ShowPoint(step.Point);
        }
    }

    private void Announce(PlayStep step)
    {
        var type = Question.Model.TypeName;
        _messages.Add(PlayerMessages.QuestionType(type == QuestionTypes.ForYourself ? QuestionTypes.NoRisk : type));

        if (!string.IsNullOrEmpty(step.Note))
        {
            _messages.Add(PlayerMessages.Replic(step.Note));
        }
    }

    private void ShowPoint(string point)
    {
        // Players select a point on the last image of the question
        var image = Steps.SelectMany(step => step.Kind == PlayStepKind.Answer ? [] : step.Items).LastOrDefault(item => item.Type == ContentTypes.Image);

        Question.Model.Parameters.TryGetValue(QuestionParameterNames.AnswerDeviation, out var deviationParameter);
        _ = double.TryParse(deviationParameter?.SimpleValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var deviation);

        _messages.AddRange(SpecialContent.GetPoint(point, deviation, image, Media));
    }

    private void Finish()
    {
        // The view model finishes the question by one more command
        _viewModel.Play.Execute(null);

        IsPlaying = false;
        IsFinished = true;

        if (IsSilent)
        {
            MessageSent?.Invoke(PlayerMessages.StopMedia);
        }

        NotifyTime();
    }

    private void OnStepChanged()
    {
        _elapsed = TimeSpan.Zero;
        _endedMediaCount = 0;
        _stepDuration = Step is { HasOpenMedia: true } ? null : Step?.Duration;
        Error = _stepError?.Message;

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StepIndex)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanShowAnswer)));
        NotifyTime();
    }

    private void OnViewModelMessage(string message)
    {
        // The view model stops media before every step. In the game a sound goes on until players have answered
        if (_isSeeking && (message != PlayerMessages.StopMedia || _stepIndex > 0 && Steps[_stepIndex - 1].Kind == PlayStepKind.Answering))
        {
            _messages.Add(message);
        }
    }

    private void OnViewModelError(Exception exc, string? message) => _stepError = exc;

    private void NotifyTime()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StepProgress)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TimeText)));
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public void Dispose()
    {
        _viewModel.SendJsonMessage -= OnViewModelMessage;
        _viewModel.Error -= OnViewModelError;
    }
}
