using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Edits everything a question consists of except of its answers: type, special parameters, content, complex answer, answer options, answer time.
/// </summary>
/// <remarks>
/// Parameters are shown in the order of the package. Parameters unknown to the editor are shown as is and never lost.
/// </remarks>
public sealed partial class QuestionParametersView : UserControl
{
    public static readonly StyledProperty<double> ImageSizeProperty =
        AvaloniaProperty.Register<QuestionParametersView, double>(nameof(ImageSize), 200);

    private readonly Dictionary<StepParameterViewModel, ParameterRow> _rows = [];
    private QuestionViewModel? _question;
    private FieldPanel? _header;
    private QuestionTypeEditor? _typeEditor;
    private Button? _addButton;
    private AnswerTimeRow? _timeRow;
    private bool _isShown;
    private bool _isUpdateScheduled;

    /// <summary>
    /// Maximum height of images inside parameters.
    /// </summary>
    public double ImageSize
    {
        get => GetValue(ImageSizeProperty);
        set => SetValue(ImageSizeProperty, value);
    }

    /// <summary>
    /// Shown parameters.
    /// </summary>
    internal IReadOnlyList<ParameterRow> Rows => [.. root.Children.OfType<ParameterRow>()];

    /// <summary>
    /// Question type. Null for an empty question.
    /// </summary>
    internal QuestionTypeEditor? TypeEditor => _header is { Parent: not null } ? _typeEditor : null;

    /// <summary>
    /// Button which opens a menu with new parameters. Null for an empty question.
    /// </summary>
    internal Button? AddButton => _header is { Parent: not null } ? _addButton : null;

    /// <summary>
    /// Time for the answer. Null when it is not limited by the question.
    /// </summary>
    internal AnswerTimeRow? TimeRow => _timeRow is { Parent: not null } ? _timeRow : null;

    public QuestionParametersView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        var question = DataContext as QuestionViewModel;

        if (question == _question)
        {
            return;
        }

        Unsubscribe();

        root.Children.Clear();
        _rows.Clear();
        (_header, _typeEditor, _addButton, _timeRow) = (null, null, null, null);

        _question = question;

        if (_isShown)
        {
            Subscribe();
            Update();
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ImageSizeProperty)
        {
            foreach (var row in _rows.Values)
            {
                row.SetImageSize(ImageSize);
            }
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isShown = true;
        Subscribe();
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _isShown = false;
        Unsubscribe();
        base.OnDetachedFromVisualTree(e);
    }

    private void Subscribe()
    {
        if (_question != null)
        {
            _question.Parameters.CollectionChanged += Parameters_CollectionChanged;
            _question.PropertyChanged += Question_PropertyChanged;
            _question.Model.PropertyChanged += Question_PropertyChanged;
        }
    }

    private void Unsubscribe()
    {
        if (_question != null)
        {
            _question.Parameters.CollectionChanged -= Parameters_CollectionChanged;
            _question.PropertyChanged -= Question_PropertyChanged;
            _question.Model.PropertyChanged -= Question_PropertyChanged;
        }
    }

    private void Parameters_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScheduleUpdate();

    private void Question_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(QuestionViewModel.AnswerDuration) or nameof(Question.Price))
        {
            ScheduleUpdate();
        }
    }

    /// <summary>
    /// A single command (e.g. another question type) changes several parameters.
    /// </summary>
    private void ScheduleUpdate()
    {
        if (!_isUpdateScheduled)
        {
            _isUpdateScheduled = true;
            Dispatcher.UIThread.Post(Update);
        }
    }

    private void Update()
    {
        _isUpdateScheduled = false;

        if (_question is not { } question || !_isShown)
        {
            return;
        }

        foreach (var parameter in _rows.Keys.Except(question.Parameters.Select(parameter => parameter.Value)).ToArray())
        {
            _rows.Remove(parameter);
        }

        if (question.Model.Price == Question.InvalidPrice)
        {
            // There is only a gap at the place of such a question on the board
            root.Children.Clear();
            return;
        }

        _header ??= CreateHeader(question);
        var controls = new List<Control> { _header };

        foreach (var parameter in question.Parameters)
        {
            // They are shown together with the answer
            if (parameter.Key is QuestionParameterNames.AnswerType or QuestionParameterNames.AnswerDeviation or QuestionParameterNames.AnswerDuration)
            {
                continue;
            }

            if (!_rows.TryGetValue(parameter.Value, out var row))
            {
                row = _rows[parameter.Value] = new ParameterRow(question, parameter, ImageSize);
            }

            controls.Add(row);
        }

        if (question.AnswerDuration != null)
        {
            controls.Add(_timeRow ??= new AnswerTimeRow(question));
            _timeRow.Update();
        }

        EditorUi.SetChildren(root, controls);
    }

    private FieldPanel CreateHeader(QuestionViewModel question)
    {
        var label = EditorUi.CreateLabel(Strings.QuestionType);
        label.Margin = new Thickness(3, 0, 8, 0);

        _addButton = EditorUi.CreateTextButton(Loc.T("Параметр", "Parameter"), button => CreateAddMenu().ShowAt(button), "app_add").WithToolTip(Strings.AddParameter);
        _addButton.VerticalAlignment = VerticalAlignment.Center;

        var header = new FieldPanel();
        header.SetContent(label, _typeEditor = new QuestionTypeEditor(question), _addButton);
        return header;
    }

    /// <summary>
    /// Creates a menu with parameters which the question does not have yet.
    /// </summary>
    internal MenuFlyout CreateAddMenu()
    {
        var menu = new MenuFlyout();

        if (_question is not { } question)
        {
            return menu;
        }

        if (!question.Parameters.HasComplexAnswer)
        {
            menu.Items.Add(EditorUi.CreateMenuItem(Strings.AddComplexAnswer, () => question.AddComplexAnswer.Execute(null), "app_mark"));
        }

        if (question.Parameters.AnswerType == StepParameterValues.SetAnswerTypeType_Text && question.Wrong.Count == 0)
        {
            menu.Items.Add(EditorUi.CreateMenuItem(Strings.WrongAnswers, () => question.AddWrongAnswers.Execute(null), "app_wrong"));
        }

        if (question.AnswerDuration == null)
        {
            menu.Items.Add(EditorUi.CreateMenuItem(Strings.SetAnswerTime, () => AddAnswerTime(question), "app_time"));
        }

        // The game takes this parameter into account only when everybody answers
        if (question.TypeName == QuestionTypes.ForAll && QuestionParameters.Find(question, QuestionParameterNames.CompletionMode) == null)
        {
            menu.Items.Add(EditorUi.CreateMenuItem(
                Services.OptionLists.GetName(Services.OptionLists.ParameterNames, QuestionParameterNames.CompletionMode),
                () => QuestionParameters.SetSimpleValue(question, QuestionParameterNames.CompletionMode, StepParameterValues.AskAnswerCompletionMode_FirstCorrect),
                "app_answer"));
        }

        if (question.Info.Comments.Text.Length == 0)
        {
            menu.Items.Add(EditorUi.CreateMenuItem(Strings.Comments, () => question.AddComments.Execute(null), "app_text"));
        }

        if (!question.Info.ShowmanComments.HasValue)
        {
            menu.Items.Add(EditorUi.CreateMenuItem(Strings.ShowmanComments, () => question.AddShowmanComments.Execute(null), "app_at"));
        }

        return menu;
    }

    private void AddAnswerTime(QuestionViewModel question)
    {
        question.SetAnswerTime.Execute(null);
        Update();
        _timeRow?.FocusEditor();
    }
}
