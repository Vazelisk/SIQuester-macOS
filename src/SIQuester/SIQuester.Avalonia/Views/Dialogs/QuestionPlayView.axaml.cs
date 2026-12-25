using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIPackages;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Player;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Workspaces.Dialogs;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace SIQuester.Mac.Views.Dialogs;

/// <summary>
/// Shows questions as players see them. The author can go to neighbour questions without closing the preview.
/// </summary>
/// <remarks>
/// <see cref="QuestionPlayer" /> decides what is shown at the moment, <see cref="QuestionBoard" /> shows it.
/// </remarks>
public sealed partial class QuestionPlayView : UserControl
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(40);

    /// <summary>
    /// Time which has passed while the application did not respond is not taken into account.
    /// </summary>
    private static readonly TimeSpan MaximumTick = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// Texts are placed above the buttons when the view is narrower.
    /// </summary>
    private const double NarrowWidth = 900;

    private readonly DispatcherTimer _timer;

    private QuestionPlayViewModel? _viewModel;
    private QuestionPlayer? _player;

    /// <summary>
    /// Questions of the package. They cannot be changed while the preview covers the document.
    /// </summary>
    private List<QuestionViewModel> _questions = [];

    private long _lastTick;
    private bool _isUpdatingButtons;

    /// <summary>
    /// Current player.
    /// </summary>
    internal QuestionPlayer? Player => _player;

    public QuestionPlayView()
    {
        InitializeComponent();
        root.DataContext = null;

        _timer = new DispatcherTimer { Interval = TickInterval };
        _timer.Tick += OnTick;

        startButton.Click += (_, _) => _player?.Start();
        previousButton.Click += (_, _) => _player?.Previous();
        playButton.Click += (_, _) => _player?.TogglePlay();
        nextButton.Click += (_, _) => _player?.Next();
        answerButton.Click += (_, _) => _player?.ShowAnswer();
        track.StepSelected += index => _player?.MoveTo(index);

        previousQuestionButton.Click += (_, _) => ShowNeighbour(-1);
        nextQuestionButton.Click += (_, _) => ShowNeighbour(1);
        continueButton.Click += (_, _) => ShowNeighbour(1);

        gameBoardButton.IsCheckedChanged += OnBoardSelected;
        simpleBoardButton.IsCheckedChanged += OnBoardSelected;
        browserButton.Click += OnOpenBrowser;

        board.BoardChanged += UpdateBoardButtons;
        board.KeyPressed += (key, code) => ProcessKey(string.IsNullOrEmpty(code) ? key : code);

        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        UpdateSession();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UpdateSession();

        // The player is controlled from the keyboard without a click
        Dispatcher.UIThread.Post(() => Focus(), DispatcherPriority.Loaded);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        CloseSession();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);

        var isNarrow = e.NewSize.Width < NarrowWidth;
        playerPanel.RowSpacing = isNarrow ? 8 : 0;
        Grid.SetRow(stepTitle, isNarrow ? 0 : 1);
        Grid.SetRow(stepTime, isNarrow ? 0 : 1);
        Grid.SetColumnSpan(stepTitle, isNarrow ? 2 : 1);
        Grid.SetColumn(playerButtons, isNarrow ? 0 : 1);
        Grid.SetColumnSpan(playerButtons, isNarrow ? 3 : 1);
    }

    #region Session

    private void UpdateSession()
    {
        var viewModel = TopLevel.GetTopLevel(this) != null ? DataContext as QuestionPlayViewModel : null;

        if (viewModel == _viewModel)
        {
            return;
        }

        CloseSession();

        if (viewModel != null)
        {
            OpenSession(viewModel);
        }
    }

    private void OpenSession(QuestionPlayViewModel viewModel)
    {
        _viewModel = viewModel;
        OpenQuestion(viewModel);

        _questions =
        [
            .. _player.Document.Package.Rounds
                .SelectMany(round => round.Themes)
                .SelectMany(theme => theme.Questions)
                .Where(question => question.Model.Price != Question.InvalidPrice || question == _player.Question)
        ];

        UpdateQuestionButtons();
        _timer.Start();
    }

    private void CloseSession()
    {
        if (_player == null)
        {
            return;
        }

        ReturnToDocument(_player.Document, _player.Question);

        _timer.Stop();
        board.Close();
        MediaPlayback.Stop();
        ClosePlayer();
        _questions = [];
        _viewModel = null;
    }

    /// <summary>
    /// Activates the question which has been shown last: the author goes on with it.
    /// </summary>
    private static void ReturnToDocument(QDocument document, QuestionViewModel question)
    {
        // The page of the document returns the focus to the question which was active before, so navigation is started after it.
        // The dialog is still there when the whole document is being closed
        Dispatcher.UIThread.Post(() =>
        {
            if (document.Dialog == null && document.ActiveNode != question)
            {
                document.Navigate.Execute(question);
            }
        }, DispatcherPriority.Background);
    }

    [MemberNotNull(nameof(_player))]
    private void OpenQuestion(QuestionPlayViewModel viewModel)
    {
        ClosePlayer();

        _player = new QuestionPlayer(viewModel);
        _player.PropertyChanged += OnPlayerPropertyChanged;
        root.DataContext = _player;

        _ = _player.Media.PreloadAsync();
        _lastTick = Stopwatch.GetTimestamp();

        board.Open(_player);
        UpdateBoardButtons();
        UpdateButtons();
    }

    private void ClosePlayer()
    {
        if (_player == null)
        {
            return;
        }

        root.DataContext = null;
        _player.PropertyChanged -= OnPlayerPropertyChanged;
        _player.Dispose();
        _player = null;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var time = Stopwatch.GetElapsedTime(_lastTick);
        _lastTick = Stopwatch.GetTimestamp();

        if (_player == null)
        {
            return;
        }

        if (!IsEffectivelyVisible)
        {
            // Another tab has been opened
            if (_player is { IsPlaying: true, StepIndex: >= 0 })
            {
                _player.TogglePlay();
            }

            return;
        }

        _player.Advance(time < MaximumTick ? time : MaximumTick);
    }

    #endregion

    #region Questions

    private int QuestionIndex => _player == null ? -1 : _questions.IndexOf(_player.Question);

    private void ShowNeighbour(int offset)
    {
        var index = QuestionIndex + offset;

        if (_player == null || index < 0 || index >= _questions.Count)
        {
            return;
        }

        MediaPlayback.Stop();
        OpenQuestion(new QuestionPlayViewModel(_questions[index], _player.Document));
        UpdateQuestionButtons();
    }

    private void UpdateQuestionButtons()
    {
        var index = QuestionIndex;
        previousQuestionButton.IsEnabled = index > 0;
        nextQuestionButton.IsEnabled = continueButton.IsEnabled = index + 1 < _questions.Count;
        questionNumber.Text = string.Format(CultureInfo.CurrentUICulture, Loc.T("Вопрос {0} из {1}", "Question {0} of {1}"), index + 1, _questions.Count);
    }

    #endregion

    #region Buttons

    private void OnPlayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(QuestionPlayer.IsPlaying) or nameof(QuestionPlayer.IsFinished) or nameof(QuestionPlayer.StepIndex):
                UpdateButtons();
                break;

            case nameof(QuestionPlayer.Error):
                UpdateError();
                break;
        }
    }

    private void UpdateButtons()
    {
        if (_player == null)
        {
            return;
        }

        replayIcon.IsVisible = _player.IsFinished;
        pauseIcon.IsVisible = _player is { IsFinished: false, IsPlaying: true };
        playIcon.IsVisible = _player is { IsFinished: false, IsPlaying: false };
        nextButton.IsEnabled = !_player.IsFinished;
        continueButton.IsVisible = _player.IsFinished;
        previousButton.IsEnabled = _player.IsFinished || _player.StepIndex > 0;

        ToolTip.SetTip(
            playButton,
            _player.IsFinished
                ? SIQuester.Properties.Resources.Replay
                : _player.IsPlaying ? Loc.T("Пауза (P)", "Pause (P)") : Loc.T("Воспроизвести (P)", "Play (P)"));
    }

    private void UpdateBoardButtons()
    {
        _isUpdatingButtons = true;
        gameBoardButton.IsEnabled = QuestionBoard.HasWebView;
        gameBoardButton.IsChecked = !board.IsSimple;
        simpleBoardButton.IsChecked = board.IsSimple;
        browserButton.IsEnabled = QuestionBoard.HasPage;
        _isUpdatingButtons = false;

        UpdateError();
    }

    private void UpdateError()
    {
        errorText.Text = _player?.Error ?? board.Error;
        errorPanel.IsVisible = !string.IsNullOrEmpty(errorText.Text);
    }

    private void OnBoardSelected(object? sender, RoutedEventArgs e)
    {
        if (!_isUpdatingButtons && sender is RadioButton { IsChecked: true })
        {
            board.Select(sender == simpleBoardButton);
            Focus();
        }
    }

    private void OnOpenBrowser(object? sender, RoutedEventArgs e)
    {
        try
        {
            board.ShowInBrowser();
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }

    #endregion

    #region Keyboard

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        // Names are the same as in web pages: a page sends the keys pressed while it has the focus
        var code = e.Key switch
        {
            Key.Space => "Space",
            Key.Enter => "Enter",
            Key.Escape => "Escape",
            Key.Left => "ArrowLeft",
            Key.Right => "ArrowRight",
            Key.Up => "ArrowUp",
            Key.Down => "ArrowDown",
            Key.P => "KeyP",
            Key.R => "KeyR",
            Key.A => "KeyA",
            _ => null
        };

        e.Handled = ProcessKey(code);
    }

    private bool ProcessKey(string? code)
    {
        if (_player == null)
        {
            return false;
        }

        switch (code)
        {
            case "Space":
            case "Enter":
            case "ArrowRight":
                _player.Next();
                return true;

            case "ArrowLeft":
                _player.Previous();
                return true;

            case "ArrowUp":
                ShowNeighbour(-1);
                return true;

            case "ArrowDown":
                ShowNeighbour(1);
                return true;

            case "KeyP":
                _player.TogglePlay();
                return true;

            case "KeyR":
                _player.Start();
                return true;

            case "KeyA":
                _player.ShowAnswer();
                return true;

            case "Escape":
                _viewModel?.CloseDialog.Execute(null);
                return true;

            default:
                return false;
        }
    }

    #endregion
}
