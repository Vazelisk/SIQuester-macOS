using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Views.Spelling;
using SIQuester.ViewModel;
using System.ComponentModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Shows a question parameter: a caption and an editor which depends on the name and the type of the parameter.
/// </summary>
internal sealed class ParameterRow : FieldPanel
{
    /// <summary>
    /// Width of captions in the wide mode. Editors of all parameters begin at the same place.
    /// </summary>
    private const double CommonCaptionWidth = 148;

    private readonly QuestionViewModel _question;
    private readonly StepParameterViewModel _parameter;

    /// <summary>
    /// Parameter name.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// Editor of the value.
    /// </summary>
    public Control Editor { get; }

    /// <summary>
    /// Button which removes an optional parameter.
    /// </summary>
    public Button? RemoveButton { get; }

    public ParameterRow(QuestionViewModel question, StepParameterRecord parameter, double imageSize)
    {
        _question = question;
        (Key, _parameter) = parameter;

        Editor = CreateEditor(imageSize);

        if (Editor is ContentItemsView or AnswerOptionsEditor)
        {
            IsColumn = true; // They need the whole width
        }
        else
        {
            CaptionWidth = CommonCaptionWidth;
        }

        // The body of the question needs no explanations
        if (Key == QuestionParameterNames.Question)
        {
            SetContent(null, Editor, null);
            return;
        }

        if (GetRemoveAction() is { } action)
        {
            HasCloseButton = true;
            RemoveButton = EditorUi.CreateButton("app_delete", Key == QuestionParameterNames.Answer ? Strings.RemoveComplexAnswer : Strings.RemoveParameter, action, 8);
        }

        SetContent(CreateCaption(OptionLists.GetName(OptionLists.ParameterNames, Key)), Editor, RemoveButton);
    }

    /// <summary>
    /// Creates a name of a parameter.
    /// </summary>
    internal static TextBlock CreateCaption(string name) => new TextBlock
    {
        Text = name,
        FontWeight = FontWeight.SemiBold,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
        Margin = new Thickness(3, 2, 8, 2)
    }.WithResource(TextBlock.ForegroundProperty, "WindowForegroundBrush");

    /// <summary>
    /// Parameters required by the question type are removed only together with the type.
    /// </summary>
    private Action? GetRemoveAction() => Key switch
    {
        QuestionParameterNames.Theme or QuestionParameterNames.Price or QuestionParameterNames.SelectionMode when IsSecret => null,
        QuestionParameterNames.AnswerOptions => null,
        _ => () => QuestionParameters.Remove(_question, Key)
    };

    private bool IsSecret => _question.TypeName is QuestionTypes.Secret or QuestionTypes.SecretPublicPrice or QuestionTypes.SecretNoQuestion;

    private Control CreateEditor(double imageSize) => (Key, _parameter) switch
    {
        (QuestionParameterNames.Question, { ContentValue: { } content }) => new ContentItemsView
        {
            DataContext = content,
            ImageSize = imageSize,
            Placeholder = Loc.T("Текст вопроса. Сюда можно перетащить картинки, аудио и видео", "Question text. Images, audio and video can be dropped here")
        },

        (QuestionParameterNames.Answer, { ContentValue: { } content }) => new ContentItemsView
        {
            DataContext = content,
            ImageSize = imageSize,
            Placeholder = Loc.T("Ответ, который увидят игроки: текст, картинка, аудио или видео", "Answer shown to players: text, image, audio or video")
        },

        (QuestionParameterNames.AnswerOptions, { GroupValue: { } options }) => new AnswerOptionsEditor(_question, options),
        (QuestionParameterNames.Theme, _) when IsSimple => CreateTextEditor(Loc.T("как у темы на табло", "the same as on the board")),
        (QuestionParameterNames.SelectionMode, _) when IsSimple => CreatePicker(OptionLists.SelectionModes),
        (QuestionParameterNames.CompletionMode, _) when IsSimple => CreatePicker(CompletionModes),

        // Parameters of other programs and newer versions of the game are edited according to their types, as in the original editor
        (_, { ContentValue: { } content }) => new ContentItemsView { DataContext = content, ImageSize = imageSize },
        (_, { NumberSetValue: { } numbers }) => new NumberSetEditor(_question, numbers),
        _ when IsSimple => CreateTextEditor(""),
        _ => new UnknownParameterView(_parameter)
    };

    private bool IsSimple => _parameter.Model.Type == StepParameterTypes.Simple;

    private static IReadOnlyDictionary<string, string> CompletionModes { get; } = new Dictionary<string, string>
    {
        [""] = Loc.T("Отвечают все", "Everybody answers"),
        [StepParameterValues.AskAnswerCompletionMode_FirstCorrect] = Loc.T("До первого правильного ответа", "Till the first right answer")
    };

    private CommitTextBox CreateTextEditor(string placeholder)
    {
        var box = new CommitTextBox
        {
            CommitOnEnter = true,
            PlaceholderText = placeholder,
            VerticalAlignment = VerticalAlignment.Center
        };

        SpellCheck.SetKind(box, SpellingKind.Title);
        box.Connect(_parameter.Model, nameof(_parameter.Model.SimpleValue), () => _parameter.Model.SimpleValue, value => _parameter.Model.SimpleValue = value);
        return box;
    }

    private Control CreatePicker(IReadOnlyDictionary<string, string> options) => new SimpleValuePicker(_parameter, options);

    public void SetImageSize(double size)
    {
        if (Editor is ContentItemsView content)
        {
            content.ImageSize = size;
        }
    }
}

/// <summary>
/// Selects a value of a simple parameter.
/// </summary>
internal sealed class SimpleValuePicker : OptionPicker
{
    private readonly StepParameterViewModel _parameter;
    private bool _isUpdating;

    public SimpleValuePicker(StepParameterViewModel parameter, IReadOnlyDictionary<string, string> options)
    {
        _parameter = parameter;
        MinWidth = 200;
        FontSize = 13;
        HorizontalAlignment = HorizontalAlignment.Left;
        Options = options;
        Show();
    }

    private void Show()
    {
        _isUpdating = true;
        Value = _parameter.Model.SimpleValue;
        _isUpdating = false;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _parameter.Model.PropertyChanged += Model_PropertyChanged;
        Show();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _parameter.Model.PropertyChanged -= Model_PropertyChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void Model_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Show();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ValueProperty && !_isUpdating && Value is { } value)
        {
            EditorUi.Execute(() => _parameter.Model.SimpleValue = value);
        }
    }
}

/// <summary>
/// Shows a group of parameters unknown to the editor. It can be created by other programs and newer versions of the game.
/// </summary>
internal sealed class UnknownParameterView : SelectableTextBlock
{
    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    public UnknownParameterView(StepParameterViewModel parameter)
    {
        Text = QuestionParameters.Describe(parameter.Model);
        TextWrapping = TextWrapping.Wrap;
        VerticalAlignment = VerticalAlignment.Center;

        this.WithResource(ForegroundProperty, "SecondaryForegroundBrush");
        this.WithToolTip(Loc.T("Параметр неизвестен редактору, он сохранится без изменений", "The parameter is unknown to the editor, it will be saved without changes"));
    }
}
