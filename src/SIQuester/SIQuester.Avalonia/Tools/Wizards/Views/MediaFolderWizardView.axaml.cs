using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SIQuester.Mac.Views.Workspaces;
using System.ComponentModel;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Creates a package from a folder with media files.
/// </summary>
/// <remarks>
/// The list of answers and the preview are connected: the line being edited shows its question and the selected question shows its line.
/// </remarks>
internal sealed partial class MediaFolderWizardView : UserControl
{
    private MediaFolderWizardViewModel? _viewModel;
    private MediaAnswersViewModel? _answers;

    /// <summary>
    /// Will the question of the current line be shown after the current event. Pasting moves the caret several times, but the preview must not jump after it.
    /// </summary>
    private bool _isQuestionRequested;

    public MediaFolderWizardView()
    {
        InitializeComponent();
        WizardLayout.Attach(layout, splitter);
        FileDropBehavior.Attach(dropArea, paths => _viewModel?.Execute(() => _viewModel.DropAsync(paths)));
        PageFocus.Track(this, () => answers.IsEffectivelyVisible ? answers : useNames);
        CreateShortcut.Attach(this);
        preview.List.AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel); // The list uses arrows itself

        // Files and tables copied in other applications are pasted too
        answers.PastingFromClipboard += (_, e) =>
        {
            e.Handled = true;
            _viewModel?.Execute(() => PasteAsync(_viewModel));
        };

        answers.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.CaretIndexProperty && answers.IsKeyboardFocusWithin && !_isQuestionRequested)
            {
                _isQuestionRequested = true;
                Dispatcher.UIThread.Post(ShowQuestion);
            }
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel != null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
            _viewModel.Preview.PropertyChanged -= OnPreviewChanged;
        }

        TrackAnswers(null);

        _viewModel = DataContext as MediaFolderWizardViewModel;

        if (_viewModel != null)
        {
            _viewModel.PropertyChanged += OnViewModelChanged;
            _viewModel.Preview.PropertyChanged += OnPreviewChanged;
            TrackAnswers(_viewModel.Answers);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        TrackAnswers(_viewModel?.Answers);
    }

    /// <summary>
    /// Answers are remembered when the wizard is closed. They must not keep the whole page and the package in memory.
    /// </summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        TrackAnswers(null);
        base.OnDetachedFromVisualTree(e);
    }

    private void TrackAnswers(MediaAnswersViewModel? viewModel)
    {
        _answers?.ListReplacing -= ReplaceList;
        _answers = viewModel;
        _answers?.ListReplacing += ReplaceList;
    }

    /// <summary>
    /// Replaces the text like the user does it: "Undo" returns the list which has been typed before.
    /// </summary>
    private void ReplaceList(string text)
    {
        _isQuestionRequested = true; // The preview must not jump after the caret
        answers.SelectAll();
        answers.SelectedText = text;
        answers.CaretIndex = 0;
        _isQuestionRequested = false;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Another list is used when the last state is returned
        if (e.PropertyName == nameof(MediaFolderWizardViewModel.Answers))
        {
            TrackAnswers(_viewModel?.Answers);
        }

        // The list of answers is usually pasted right after the folder is selected
        if (e.PropertyName == nameof(MediaFolderWizardViewModel.HasFiles) && string.IsNullOrEmpty(answers.Text))
        {
            Dispatcher.UIThread.Post(() => answers.Focus());
        }
    }

    #region Answers

    private async Task PasteAsync(MediaFolderWizardViewModel viewModel)
    {
        if (await viewModel.GetPastedTextAsync() is not { Length: > 0 } text)
        {
            return;
        }

        answers.SelectedText = text; // The previous text can be returned with Undo

        if (text.Contains('\n'))
        {
            viewModel.Answers.SetList(answers.Text ?? "");
            answers.CaretIndex = 0;
        }

        viewModel.UpdateNow();
    }

    /// <summary>
    /// Shows the question for the line with the caret.
    /// </summary>
    private void ShowQuestion()
    {
        _isQuestionRequested = false;
        var text = answers.Text ?? "";
        _viewModel?.Preview.ShowAnswer(text.AsSpan(0, Math.Min(answers.CaretIndex, text.Length)).Count('\n') + 1);
    }

    /// <summary>
    /// Shows the answer to the selected question.
    /// </summary>
    private void OnPreviewChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PreviewViewModel.SelectedRow)
            || answers.IsKeyboardFocusWithin
            || _viewModel?.Preview.SelectedRow is not QuestionRow { Question.AnswerLine: > 0 and var line }
            || answers.Text is not { Length: > 0 } text)
        {
            return;
        }

        var start = 0;

        for (var i = 1; i < line; i++)
        {
            var end = text.IndexOf('\n', start);

            if (end < 0)
            {
                return; // There is no answer yet
            }

            start = end + 1;
        }

        var next = text.IndexOf('\n', start);
        answers.CaretIndex = start;
        (answers.SelectionStart, answers.SelectionEnd) = (start, next < 0 ? text.Length : next);
        answers.ScrollToLine(line - 1);
    }

    #endregion

    /// <summary>
    /// Corrects the selected file with the keyboard.
    /// </summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (_viewModel is not { Preview.SelectedFrame: not null } viewModel)
        {
            return;
        }

        var command = (e.Key, e.KeyModifiers) switch
        {
            (Key.Delete or Key.Back, KeyModifiers.None) => viewModel.ExcludeFile,
            (Key.Left, KeyModifiers.Alt) => viewModel.MoveBack,
            (Key.Right, KeyModifiers.Alt) => viewModel.MoveForward,
            _ => null
        };

        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
            e.Handled = true;
        }
    }
}
