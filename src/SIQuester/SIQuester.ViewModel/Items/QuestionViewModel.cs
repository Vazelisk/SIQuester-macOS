using SIPackages;
using SIPackages.Core;
using SIQuester.Model;
using SIQuester.ViewModel.Helpers;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using Utils.Commands;

namespace SIQuester.ViewModel;

/// <summary>
/// Defines a package question view model.
/// </summary>
public sealed class QuestionViewModel : ItemViewModel<Question>
{
    private const int DefaultAnswerDurationSeconds = 5;

    public ThemeViewModel? OwnerTheme { get; set; }

    public override IItemViewModel? Owner => OwnerTheme;

    public AnswersViewModel Right { get; private set; }

    public AnswersViewModel Wrong { get; private set; }

    public event Action<QuestionViewModel, string>? TypeNameChanged;

    public string TypeName
    {
        get => Model.TypeName;
        set
        {
            if (Model.TypeName == value)
            {
                return;
            }

            var oldValue = Model.TypeName;
            Model.TypeName = value;
            TypeNameChanged?.Invoke(this, oldValue);
            OnPropertyChanged();
        }
    }

    public StepParametersViewModel Parameters { get; private set; }

    public ICommand AddComplexAnswer { get; private set; }

    public ICommand RemoveComplexAnswer { get; private set; }

    public SimpleCommand AddWrongAnswers { get; private set; }

    public ICommand ClearType { get; private set; }

    public override ICommand Add { get; protected set; }

    public override ICommand? Remove { get; protected set; }

    public ICommand Clone { get; private set; }

    public ICommand SetQuestionType { get; private set; }

    public ICommand SetAnswerType { get; private set; }

    public ICommand SwitchEmpty { get; private set; }

    public SimpleCommand SetAnswerTime { get; private set; }

    /// <summary>
    /// Gets the answer duration in seconds if set, or null if not set.
    /// </summary>
    public int? AnswerDuration
    {
        get
        {
            if (Parameters.TryGetValue(QuestionParameterNames.AnswerDuration, out var durationParam)
                && int.TryParse(durationParam.Model.SimpleValue, out var duration)
                && duration > 0)
            {
                return duration;
            }

            return null;
        }
        set
        {
            // Remove parameter when value is null or 0 (like content item duration)
            if (value == null || value == 0)
            {
                Parameters.RemoveParameter(QuestionParameterNames.AnswerDuration);
                SetAnswerTime.CanBeExecuted = true;
            }
            else
            {
                if (!Parameters.TryGetValue(QuestionParameterNames.AnswerDuration, out var durationParam))
                {
                    durationParam = new StepParameterViewModel(this, new StepParameter
                    {
                        Type = StepParameterTypes.Simple,
                        SimpleValue = value.Value.ToString()
                    });

                    Parameters.AddParameter(QuestionParameterNames.AnswerDuration, durationParam);
                }
                else
                {
                    durationParam.Model.SimpleValue = value.Value.ToString();
                }

                SetAnswerTime.CanBeExecuted = false;
            }

            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Tries to get question answer options.
    /// </summary>
    public StepParameterViewModel? AnswerOptions
    {
        get
        {
            if (Parameters == null)
            {
                return null;
            }

            Parameters.TryGetValue(QuestionParameterNames.AnswerOptions, out var answerOptionsParameter);
            return answerOptionsParameter;
        }
    }

    /// <summary>
    /// Gets the numeric answer view model if the question uses numeric answers.
    /// </summary>
    public NumericAnswerViewModel? NumericAnswer
    {
        get
        {
            if (Parameters.TryGetValue(QuestionParameterNames.AnswerType, out var answerTypeParameter)
                && answerTypeParameter.Model.SimpleValue == StepParameterValues.SetAnswerTypeType_Number)
            {
                return new NumericAnswerViewModel(this);
            }

            return null;
        }
    }

    /// <summary>
    /// Gets the point answer view model if the question uses point answers.
    /// </summary>
    public PointAnswerViewModel? PointAnswer
    {
        get
        {
            if (Parameters.TryGetValue(QuestionParameterNames.AnswerType, out var answerTypeParameter)
                && answerTypeParameter.Model.SimpleValue == StepParameterValues.SetAnswerTypeType_Point)
            {
                 return _pointAnswer ??= new PointAnswerViewModel(this);
            }

            if (_pointAnswer != null)
            {
                _pointAnswer.Dispose();
                _pointAnswer = null;
            }

            return null;
        }
    }

    /// <summary>
    /// Gets whether this question uses numeric answers.
    /// </summary>
    public bool IsNumericAnswer
    {
        get
        {
            return Parameters.TryGetValue(QuestionParameterNames.AnswerType, out var answerTypeParameter)
                && answerTypeParameter.Model.SimpleValue == StepParameterValues.SetAnswerTypeType_Number;
        }
    }

    /// <summary>
    /// Gets whether this question uses point answers.
    /// </summary>
    public bool IsPointAnswer
    {
        get
        {
            return Parameters.TryGetValue(QuestionParameterNames.AnswerType, out var answerTypeParameter)
                && answerTypeParameter.Model.SimpleValue == StepParameterValues.SetAnswerTypeType_Point;
        }
    }

    /// <summary>
    /// Gets whether this question answer validation is managed by client.
    /// </summary>
    public bool IsManagedByClient
    {
        get
        {
            return Parameters.TryGetValue(QuestionParameterNames.AnswerType, out var answerTypeParameter)
                && answerTypeParameter.Model.SimpleValue == StepParameterValues.SetAnswerTypeType_ManagedByClient;
        }
    }

    private int? _triesPercent;

    /// <summary>
    /// Gets the percentage of times the question was answered (answered / shown * 100).
    /// Returns null if statistics are not available.
    /// </summary>
    public int? TriesPercent
    {
        get => _triesPercent;
        set
        {
            if (_triesPercent != value)
            {
                _triesPercent = value;
                OnPropertyChanged();
            }
        }
    }
    
    private int? _rightPercent;
    private PointAnswerViewModel? _pointAnswer;

    /// <summary>
    /// Gets the percentage of correct answers (correct / (correct + wrong) * 100).
    /// Returns null if statistics are not available.
    /// </summary>
    public int? RightPercent
    {
        get => _rightPercent;
        set
        {
            if (_rightPercent != value)
            {
                _rightPercent = value;
                OnPropertyChanged();
            }
        }
    }

    public QuestionViewModel(Question question)
        : base(question)
    {
        Right = new AnswersViewModel(this, question.Right, true);
        Wrong = new AnswersViewModel(this, question.Wrong, false);
        Parameters = new StepParametersViewModel(this, question.Parameters);

        BindHelper.Bind(Right, question.Right);
        BindHelper.Bind(Wrong, question.Wrong);

        Add = new SimpleCommand(Add_Executed);

        AddComplexAnswer = new SimpleCommand(AddComplexAnswer_Executed);
        RemoveComplexAnswer = new SimpleCommand(RemoveComplexAnswer_Executed);
        AddWrongAnswers = new SimpleCommand(AddWrongAnswers_Executed);

        ClearType = new SimpleCommand(ClearType_Executed);

        Clone = new SimpleCommand(CloneQuestion_Executed);
        Remove = new SimpleCommand(RemoveQuestion_Executed);

        SetQuestionType = new SimpleCommand(SetQuestionType_Executed);
        SetAnswerType = new SimpleCommand(SetAnswerType_Executed);
        SwitchEmpty = new SimpleCommand(SwitchEmpty_Executed);
        SetAnswerTime = new SimpleCommand(SetAnswerTime_Executed);

        Wrong.CollectionChanged += Wrong_CollectionChanged;

        Parameters.CollectionChanged += Parameters_CollectionChanged;
        Right.CollectionChanged += Right_CollectionChanged;

        foreach (var parameter in Parameters)
        {
            parameter.Value.Model.PropertyChanged += Parameter_PropertyChanged;
        }

        SetAnswerTime.CanBeExecuted = AnswerDuration == null;
    }

    private bool IsMakingUndo => OwnerTheme?.OwnerRound?.OwnerPackage?.Document.OperationsManager.IsMakingUndo == true;

    /// <summary>
    /// Keeps computed properties actual when parameters are changed in any way, including undo and redo.
    /// </summary>
    private void Parameters_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var parameter in e.OldItems?.OfType<StepParameterRecord>() ?? [])
        {
            parameter.Value.Model.PropertyChanged -= Parameter_PropertyChanged;
        }

        foreach (var parameter in e.NewItems?.OfType<StepParameterRecord>() ?? [])
        {
            parameter.Value.Model.PropertyChanged += Parameter_PropertyChanged;
        }

        OnAnswerTypeChanged();
        OnAnswerDurationChanged();
    }

    private void Parameter_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(StepParameter.SimpleValue))
        {
            return;
        }

        if (Parameters.TryGetValue(QuestionParameterNames.AnswerType, out var answerType) && answerType.Model == sender)
        {
            Parameters.OnAnswerTypeChanged();
            OnAnswerTypeChanged();
        }
        else if (Parameters.TryGetValue(QuestionParameterNames.AnswerDuration, out var duration) && duration.Model == sender)
        {
            OnAnswerDurationChanged();
        }
        else if (IsMakingUndo)
        {
            RefreshAnswerEditors();
        }
    }

    private void Right_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (IsMakingUndo)
        {
            RefreshAnswerEditors();
        }
    }

    /// <summary>
    /// Numeric and point editors keep their own values, so they are created again when the answer is changed outside of them.
    /// </summary>
    private void RefreshAnswerEditors()
    {
        if (!IsNumericAnswer && !IsPointAnswer)
        {
            return;
        }

        _pointAnswer?.Dispose();
        _pointAnswer = null;

        OnPropertyChanged(nameof(NumericAnswer));
        OnPropertyChanged(nameof(PointAnswer));
    }

    private void OnAnswerDurationChanged()
    {
        SetAnswerTime.CanBeExecuted = AnswerDuration == null;
        OnPropertyChanged(nameof(AnswerDuration));
    }

    private void Add_Executed(object? arg)
    {
        if (Parameters.TryGetValue(QuestionParameterNames.Question, out var questionParameter))
        {
            questionParameter.ContentValue?.AddText.Execute(arg);
        }
    }

    private void ClearType_Executed(object? arg) => TypeName = QuestionTypes.Default;

    private void SetAnswerTime_Executed(object? arg)
    {
        AnswerDuration ??= DefaultAnswerDurationSeconds;
    }

    private void Wrong_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        AddWrongAnswers.CanBeExecuted = Model.Wrong.Count == 0;

    private void AddComplexAnswer_Executed(object? arg)
    {
        try
        {
            var answer = new StepParameterViewModel(this, new StepParameter
            {
                Type = StepParameterTypes.Content,
                ContentValue = new List<ContentItem>(new[]
                {
                    new ContentItem { Type = ContentTypes.Text, Placement = ContentPlacements.Screen, Value = "" }
                })
            });

            QDocument.ActivatedObject = answer.ContentValue?.FirstOrDefault();
            Parameters.AddAnswer(answer);
        }
        catch (Exception exc)
        {
            PlatformSpecific.PlatformManager.Instance.Inform(exc.GetDescription(), true);
        }
    }

    private void RemoveComplexAnswer_Executed(object? arg) => Parameters.RemoveAnswer();

    private void AddWrongAnswers_Executed(object? arg)
    {
        if (IsManagedByClient)
        {
            return;
        }

        QDocument.ActivatedObject = Wrong;

        try
        {
            Wrong.Add("");
        }
        catch (Exception ex)
        {
            PlatformSpecific.PlatformManager.Instance.Inform(ex.GetDescription(), true);
        }
    }

    private void CloneQuestion_Executed(object? arg)
    {
        if (OwnerTheme == null)
        {
            return;
        }

        var ownerPackage = OwnerTheme.OwnerRound?.OwnerPackage;

        if (ownerPackage == null)
        {
            return;
        }

        var quest = Model.Clone();
        var newQuestionViewModel = new QuestionViewModel(quest);
        OwnerTheme.Questions.Add(newQuestionViewModel);
        ownerPackage.Document.Navigate.Execute(newQuestionViewModel);
    }

    private void RemoveQuestion_Executed(object? arg)
    {
        var ownerTheme = OwnerTheme;

        if (ownerTheme == null)
        {
            return;
        }

        var ownerDocument = ownerTheme.OwnerRound?.OwnerPackage?.Document;

        if (ownerDocument == null)
        {
            return;
        }

        try
        {
            var index = ownerTheme.Questions.IndexOf(this);
            var isActive = ownerDocument.ActiveNode == this;

            using var change = ownerDocument.OperationsManager.BeginComplexChange();
            ownerTheme.Questions.Remove(this);
            change.Commit();

            if (isActive)
            {
                // The previous question is selected after the last one: the next press of Delete must not remove the whole theme
                ownerDocument.Navigate.Execute(ownerTheme.Questions.Count > 0 ? ownerTheme.Questions[Math.Min(index, ownerTheme.Questions.Count - 1)] : ownerTheme);
            }
        }
        catch (Exception exc)
        {
            PlatformSpecific.PlatformManager.Instance.Inform(exc.GetDescription(), true);
        }
    }

    private void SetQuestionType_Executed(object? arg)
    {
        var typeName = (string?)arg ?? "";
        TypeName = typeName == QuestionTypes.Default ? "?" : typeName;
    }

    /// <summary>
    /// Text answers which have been replaced with a value of another answer type.
    /// </summary>
    /// <param name="Replacement">Value of the current answer type set by the editor.</param>
    /// <param name="Option">Text put to the first answer option by the editor.</param>
    private sealed record ReplacedAnswers(string[] Right, string[] Wrong, string[] Replacement, string? Option);

    private ReplacedAnswers? _textAnswers;

    /// <summary>
    /// Returns text answers after a wrong choice of the answer type. If the user has edited the new value, it is not touched.
    /// </summary>
    /// <param name="value">Value of the previous answer type.</param>
    private void RestoreTextAnswers(string[] value)
    {
        if (_textAnswers is not { } answers || !value.SequenceEqual(answers.Replacement))
        {
            return;
        }

        Right.ClearOneByOne();
        Wrong.ClearOneByOne();
        Array.ForEach(answers.Right, Right.Add);
        Array.ForEach(answers.Wrong, Wrong.Add);
    }

    private void SetAnswerType_Executed(object? arg)
    {
        try
        {
            var document = OwnerTheme?.OwnerRound?.OwnerPackage?.Document ?? throw new InvalidOperationException("document is undefined");
            
            if (Parameters == null || arg == null)
            {
                return;
            }

            var answerType = (string)arg;

            if (answerType == Parameters.AnswerType)
            {
                return; // Repeated selection of the options reported an internal error
            }

            var oldType = Parameters.AnswerType;
            var (oldRight, oldWrong) = (Right.ToArray(), Wrong.ToArray());

            if (answerType == StepParameterValues.SetAnswerTypeType_Text)
            {
                // Default value; remove parameter
                using var innerChange = document.OperationsManager.BeginComplexChange();

                // Take right answer from options and put it to the right answer field
                if (Right.Count > 0
                    && Parameters.TryGetValue(QuestionParameterNames.AnswerOptions, out var answerOptions)
                    && answerOptions.GroupValue != null
                    && answerOptions.GroupValue.TryGetValue(Right[0], out var rightAnswer)
                    && rightAnswer.ContentValue != null
                    && rightAnswer.ContentValue.Count > 0
                    && rightAnswer.ContentValue[0].Model.Type == ContentTypes.Text)
                {
                    Right[0] = rightAnswer.ContentValue[0].Model.Value;

                    if (Right[0] == (_textAnswers?.Option ?? "")) // The option has not been edited
                    {
                        RestoreTextAnswers(oldRight);
                    }
                }
                else
                {
                    RestoreTextAnswers(oldRight);
                }

                Parameters.RemoveParameter(QuestionParameterNames.AnswerType);
                Parameters.RemoveParameter(QuestionParameterNames.AnswerOptions);
                Parameters.RemoveParameter(QuestionParameterNames.AnswerDeviation);

                if (Right.Count == 0)
                {
                    Right.Add("");
                }

                innerChange.Commit();
                OnAnswerTypeChanged();
                return;
            }

            using var change = document.OperationsManager.BeginComplexChange();

            if (!Parameters.TryGetValue(QuestionParameterNames.AnswerType, out var answerTypeParameter))
            {
                answerTypeParameter = new StepParameterViewModel(this, new StepParameter
                {
                    Type = StepParameterTypes.Simple,
                    SimpleValue = answerType
                });

                Parameters.AddParameter(QuestionParameterNames.AnswerType, answerTypeParameter);
            }
            else
            {
                answerTypeParameter.Model.SimpleValue = answerType;
            }

            if (answerType == StepParameterValues.SetAnswerTypeType_Number)
            {
                // The previous text would stay in the package unnoticed: the editor shows it as 0
                SetSingleRightAnswer(int.TryParse(Right.FirstOrDefault(), out var number) ? number.ToString(CultureInfo.InvariantCulture) : "0");

                if (Parameters.TryGetValue(QuestionParameterNames.AnswerDeviation, out var oldDeviation) && !int.TryParse(oldDeviation.Model.SimpleValue, out _))
                {
                    oldDeviation.Model.SimpleValue = "0";
                }

                // Add numeric deviation parameter with default value 0
                if (!Parameters.TryGetValue(QuestionParameterNames.AnswerDeviation, out var deviationParameter))
                {
                    deviationParameter = new StepParameterViewModel(this, new StepParameter
                    {
                        Type = StepParameterTypes.Simple,
                        SimpleValue = "0"
                    });

                    Parameters.AddParameter(QuestionParameterNames.AnswerDeviation, deviationParameter);
                }

                // Remove answer options if they exist
                Parameters.RemoveParameter(QuestionParameterNames.AnswerOptions);
            }
            else if (answerType == StepParameterValues.SetAnswerTypeType_Point)
            {
                if (!IsPoint(Right.FirstOrDefault()))
                {
                    SetSingleRightAnswer("");
                }

                if (Parameters.TryGetValue(QuestionParameterNames.AnswerDeviation, out var oldDeviation)
                    && (!double.TryParse(oldDeviation.Model.SimpleValue, CultureInfo.InvariantCulture, out var oldValue) || oldValue is < 0 or > 0.5))
                {
                    oldDeviation.Model.SimpleValue = "0";
                }

                // Add default point deviation parameter
                if (!Parameters.TryGetValue(QuestionParameterNames.AnswerDeviation, out var deviationParameter))
                {
                    deviationParameter = new StepParameterViewModel(this, new StepParameter
                    {
                        Type = StepParameterTypes.Simple,
                        SimpleValue = "0"
                    });

                    Parameters.AddParameter(QuestionParameterNames.AnswerDeviation, deviationParameter);
                }

                // Remove answer options if they exist
                Parameters.RemoveParameter(QuestionParameterNames.AnswerOptions);
            }
            else if (answerType == StepParameterValues.SetAnswerTypeType_Select)
            {
                var options = new StepParameter
                {
                    Type = StepParameterTypes.Group,
                    GroupValue = new StepParameters()
                };

                static StepParameter answerOptionGenerator(string initialValue) => new()
                {
                    Type = StepParameterTypes.Content,
                    ContentValue = new List<ContentItem>
                    {
                        new() { Type = ContentTypes.Text, Value = initialValue },
                    }
                };

                var rightAnswer = Right.FirstOrDefault();

                for (var i = 0; i < AppSettings.Default.SelectOptionCount; i++)
                {
                    var option = answerOptionGenerator(i == 0 && rightAnswer != null ? rightAnswer : "");
                    options.GroupValue.Add(IndexLabelHelper.GetIndexLabel(i), option);
                }

                var optionsViewModel = new StepParameterViewModel(this, options);

                Parameters.AddParameter(QuestionParameterNames.AnswerOptions, optionsViewModel);
                Right.ClearOneByOne();
                Right.Add(IndexLabelHelper.GetIndexLabel(0));
                Wrong.ClearOneByOne();

                // Remove deviation parameter for select type
                Parameters.RemoveParameter(QuestionParameterNames.AnswerDeviation);
            }
            else if (answerType == StepParameterValues.SetAnswerTypeType_ManagedByClient)
            {
                Right.ClearOneByOne();
                Wrong.ClearOneByOne();
                Parameters.RemoveParameter(QuestionParameterNames.AnswerOptions);
                Parameters.RemoveParameter(QuestionParameterNames.AnswerDeviation);
            }
            else
            {
                // For other answer types, remove both options and deviation
                Parameters.RemoveParameter(QuestionParameterNames.AnswerOptions);
                Parameters.RemoveParameter(QuestionParameterNames.AnswerDeviation);
            }

            change.Commit();

            if (oldType == StepParameterValues.SetAnswerTypeType_Text)
            {
                _textAnswers = new ReplacedAnswers(oldRight, oldWrong, [.. Right], oldRight.FirstOrDefault());
            }
            else if (_textAnswers is { } answers && oldRight.SequenceEqual(answers.Replacement))
            {
                _textAnswers = answers with { Replacement = [.. Right], Option = oldRight.FirstOrDefault() };
            }

            OnAnswerTypeChanged();
        }
        catch (Exception exc)
        {
            PlatformSpecific.PlatformManager.Instance.Inform(exc.GetDescription(), true);
        }
    }

    private void SetSingleRightAnswer(string value)
    {
        if (Right.Count == 1 && Right[0] == value)
        {
            return;
        }

        Right.ClearOneByOne();
        Right.Add(value);
    }

    /// <summary>
    /// Checks point answer format: "x,y,aspect".
    /// </summary>
    private static bool IsPoint(string? value) =>
        value?.Split(',') is { Length: 3 } parts && parts.All(part => double.TryParse(part, CultureInfo.InvariantCulture, out _));

    private void OnAnswerTypeChanged()
    {
        OnPropertyChanged(nameof(AnswerOptions));
        OnPropertyChanged(nameof(IsNumericAnswer));
        OnPropertyChanged(nameof(NumericAnswer));
        OnPropertyChanged(nameof(IsPointAnswer));
        OnPropertyChanged(nameof(PointAnswer));
        OnPropertyChanged(nameof(IsManagedByClient));
    }

    private void SwitchEmpty_Executed(object? arg)
    {
        try
        {
            var document = OwnerTheme?.OwnerRound?.OwnerPackage?.Document ?? throw new InvalidOperationException("document is undefined");

            using var change = document.OperationsManager.BeginComplexChange();

            if (Model.Price == Question.InvalidPrice)
            {
                Model.Price = AppSettings.Default.QuestionBase * ((OwnerTheme?.Questions.IndexOf(this) ?? 0) + 1);

                Parameters!.ClearOneByOne();

                Parameters.AddParameter(QuestionParameterNames.Question, new StepParameterViewModel(this, new StepParameter
                {
                    Type = StepParameterTypes.Content,
                    ContentValue = new List<ContentItem>
                        {
                            new() { Type = ContentTypes.Text, Value = "" },
                        }
                }));

                Right.ClearOneByOne();
                Right.Add("");
                Wrong.ClearOneByOne();

                change.Commit();
                return;
            }

            Model.Price = Question.InvalidPrice;

            Parameters?.ClearOneByOne();
            TypeName = QuestionTypes.Default;

            Right.ClearOneByOne();
            Wrong.ClearOneByOne();

            change.Commit();
        }
        catch (Exception exc)
        {
            PlatformSpecific.PlatformManager.Instance.Inform(exc.GetDescription(), true);
        }
    }

    internal IEnumerable<ContentItemViewModel> GetContent() => GetContentFromParameters(Parameters);

    private static IEnumerable<ContentItemViewModel> GetContentFromParameters(StepParametersViewModel parameters)
    {
        foreach (var parameter in parameters)
        {
            if (parameter.Value.ContentValue == null)
            {
                if (parameter.Value.GroupValue != null)
                {
                    foreach (var contentItem in GetContentFromParameters(parameter.Value.GroupValue))
                    {
                        yield return contentItem;
                    }
                }

                continue;
            }

            foreach (var contentItem in parameter.Value.ContentValue)
            {
                yield return contentItem;
            }
        }
    }

    public bool TryAddRightAnswerFromFileName(string fileName)
    {
        // A file name is a text: it cannot be a number, a point or an option label
        if (Parameters.AnswerType != StepParameterValues.SetAnswerTypeType_Text)
        {
            return false;
        }

        if (Right.Count > 0 && Right.Last().Length == 0)
        {
            Right.RemoveAt(Right.Count - 1);
        }

        Right.Add(Path.GetFileNameWithoutExtension(fileName).Normalize(System.Text.NormalizationForm.FormC));
        return true;
    }
}
