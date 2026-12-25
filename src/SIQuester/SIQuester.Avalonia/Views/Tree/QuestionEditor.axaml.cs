using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Editing;
using SIQuester.Mac.Views.Editors;
using SIQuester.Model;
using SIQuester.ViewModel;
using System.ComponentModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Editor of a question. A collapsed question shows its short description, an expanded one contains editors of content, parameters and answers.
/// </summary>
public sealed partial class QuestionEditor : UserControl, ITreeRowEditor
{
    /// <summary>
    /// When there is less space, answers are placed under the content.
    /// </summary>
    private const double MinLineWidth = 700;

    /// <summary>
    /// Part of the width which can be occupied by answers.
    /// </summary>
    private const double AnswerShare = 0.45;

    /// <summary>
    /// Width of the answer column. It can be wider, for example when there are answer options.
    /// </summary>
    private const double AnswerWidth = 300;

    private readonly NodeWatcher<QuestionViewModel> _question;
    private readonly QuestionSummaryView _summary = new();
    private StackPanel? _editors;
    private WrapPanel? _emptyMessage;
    private TitlePanel? _mainEditors;

    /// <summary>
    /// The row is not shown, but it still has the data of the last question: changes of this question do not matter.
    /// </summary>
    private bool _isReleased;

    public QuestionEditor()
    {
        InitializeComponent();
        _question = new NodeWatcher<QuestionViewModel>(this, Attach, Detach);
    }

    /// <inheritdoc />
    Control ITreeRowEditor.TitleElement => priceBox.IsVisible ? priceBox : emptyText;

    /// <summary>
    /// Expands the question and moves the focus to its part.
    /// </summary>
    /// <param name="source">Double-clicked control of the short description. By default the first item of the content gets the focus.</param>
    public void StartEditing(Visual? source = null)
    {
        if (_question.Value is not { } question)
        {
            return;
        }

        var (part, item) = question.IsExpanded ? default : _summary.GetPart(source);
        question.IsExpanded = true;

        // Nested editors are created during the layout
        Dispatcher.UIThread.Post(() => FocusPart(question, part, item ?? NodeCommands.GetBody(question)?.FirstOrDefault()), DispatcherPriority.Loaded);
    }

    private void FocusPart(QuestionViewModel question, QuestionPart part, ContentItemViewModel? item)
    {
        if (_question.Value != question)
        {
            return;
        }

        if (part == QuestionPart.Content && item != null && _editors?.FindDescendant<ContentItemsView>(view => view.DataContext == item.Owner) is { } content)
        {
            content.FocusItem(item);
            return;
        }

        InputElement? field = part switch
        {
            QuestionPart.Answer => _editors?.FindDescendant<AnswersView>()?.FindDescendant<InputElement>(control =>
                control is { Focusable: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true }),
            QuestionPart.Type => _editors?.FindDescendant<QuestionParametersView>()?.TypeEditor?.Picker,
            _ => null
        };

        (field ?? (priceBox.IsVisible ? priceBox : null))?.Focus();

        if (field is TextBox answerBox)
        {
            answerBox.CaretIndex = answerBox.Text?.Length ?? 0; // The user continues the text, as in the content
        }
    }

    private void Attach(QuestionViewModel question)
    {
        question.PropertyChanged += Question_PropertyChanged;
        _isReleased = false;
        UpdateBody();
        Refresh();
    }

    private void Detach(QuestionViewModel question) => question.PropertyChanged -= Question_PropertyChanged;

    private void Question_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QuestionViewModel.IsExpanded) && !_isReleased)
        {
            UpdateBody();
            Refresh();
        }
    }

    /// <summary>
    /// Creates editors of an expanded question. It is done as late as possible: when many questions are expanded at once,
    /// most of them leave the screen before they are measured.
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        if (_question.Value is { IsExpanded: true } && _editors == null && !_isReleased)
        {
            CreateEditors();
            RefreshEditors();
        }

        return base.MeasureOverride(availableSize);
    }

    private void CreateEditors()
    {
        _mainEditors = new TitlePanel
        {
            Spacing = 12,
            LineSpacing = 6,
            MinLineWidth = MinLineWidth,
            OthersShare = AnswerShare,
            OthersMinWidth = AnswerWidth,
            Children = { new QuestionParametersView(), new AnswersView { VerticalAlignment = VerticalAlignment.Top } }
        };

        _emptyMessage = new WrapPanel
        {
            ItemSpacing = 8,
            Children =
            {
                EditorUi.CreateHint(Loc.T("На табло на месте этого вопроса нет цены", "There is no price in place of this question on the board")),
                EditorUi.CreateTextButton(Strings.MakeNonEmpty, () => _question.Value?.SwitchEmpty.Execute(null), "app_contrast", "IconBrush")
            }
        };

        body.Child = _editors = new StackPanel { Children = { _emptyMessage, _mainEditors, new InfoHost() } };
    }

    /// <summary>
    /// A question which is empty on purpose has nothing to edit.
    /// </summary>
    private void RefreshEditors()
    {
        if (_mainEditors != null && _emptyMessage != null)
        {
            var isEmpty = _question.Value?.Model.Price == Question.InvalidPrice;
            _emptyMessage.IsVisible = isEmpty;
            _mainEditors.IsVisible = !isEmpty;
            _mainEditors.IsStretched = AppSettings.Default.AlightAnswersRight;
        }
    }

    private void UpdateBody()
    {
        var isExpanded = _question.Value?.IsExpanded == true;
        priceArea.VerticalAlignment = isExpanded ? VerticalAlignment.Top : VerticalAlignment.Center;

        if (isExpanded)
        {
            InvalidateMeasure();
            return;
        }

        if (_editors?.IsKeyboardFocusWithin == true)
        {
            // The text being typed is written when the focus leaves the editor. It must happen before the editor is removed
            this.FindAncestor<TreeRowView>()?.Focus();
        }

        ShowSummary();
    }

    private void ShowSummary()
    {
        body.Child = _summary;
        _editors = null;
        _emptyMessage = null;
        _mainEditors = null;
    }

    /// <inheritdoc />
    public void Refresh()
    {
        if (_question.Value is not { } question)
        {
            return;
        }

        if (_isReleased)
        {
            // The row shows the same question again
            _isReleased = false;
            UpdateBody();
        }

        var isEmpty = question.Model.Price == Question.InvalidPrice;
        var document = PackageItemMover.GetDocument(question);

        priceBox.IsVisible = !isEmpty;
        priceBox.Step = AppSettings.Default.QuestionBase;
        emptyText.IsVisible = isEmpty;
        statistics.IsVisible = document?.ShowQuestionStatistics == true && question.TriesPercent.HasValue;

        if (question.IsExpanded)
        {
            RefreshEditors();
            return;
        }

        _summary.IsAnswerAtRight = AppSettings.Default.AlightAnswersRight;
        _summary.Show(QuestionSummary.Create(question));
        _summary.CurrentItem = (document?.ActiveItem as ContentItemsViewModel)?.CurrentItem;
    }

    /// <inheritdoc />
    public void Release()
    {
        // The next question gets new editors: they must not inherit selection and other state of this one
        _isReleased = true;
        ShowSummary();
        _summary.Clear();
    }
}
