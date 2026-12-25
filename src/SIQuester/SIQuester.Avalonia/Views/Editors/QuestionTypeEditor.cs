using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.ViewModel;
using System.ComponentModel;
using Strings = SIQuester.Properties.Resources;
using VmResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Selects a question type and explains how questions of this type are played.
/// </summary>
internal sealed class QuestionTypeEditor : Panel, IMultilineEditor
{
    /// <summary>
    /// Type assigned by the "Other" option. The user replaces it with a name of a custom type.
    /// </summary>
    private const string OtherType = "?";

    /// <summary>
    /// When there is less space near the list, the explanation is placed under it.
    /// </summary>
    private const double MinHintWidth = 260;

    private const double HintMargin = 8;

    /// <summary>
    /// All types of the original editor. The empty key is the default type of the round.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> Types = new Dictionary<string, string>(OptionLists.QuestionTypes)
    {
        [OtherType] = VmResources.OtherTypeQuestion
    };

    private readonly QuestionViewModel _question;
    private readonly WrapPanel _fields = new() { ItemSpacing = 4, LineSpacing = 4, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>
    /// List of types with the clearing button. A long name of the type is cut when there is not enough space for both.
    /// </summary>
    private readonly DockPanel _typePlace = new();

    private readonly TextBlock _hint = EditorUi.CreateHint("");
    private Button? _clearButton;
    private CommitTextBox? _nameBox;
    private bool _isUpdating;
    private bool _isHintBelow;

    public OptionPicker Picker { get; }

    /// <summary>
    /// Name of a custom type. Null for well-known types.
    /// </summary>
    public TextBox? NameBox => _nameBox is { Parent: not null } ? _nameBox : null;

    /// <summary>
    /// Button which returns the default type. Null for the default type itself.
    /// </summary>
    public Button? ClearButton => _clearButton is { Parent: not null } ? _clearButton : null;

    /// <summary>
    /// Explanation of the type.
    /// </summary>
    public string? Hint => _hint.Text;

    /// <inheritdoc />
    public double FirstLineHeight => _isHintBelow ? _typePlace.DesiredSize.Height : DesiredSize.Height;

    public QuestionTypeEditor(QuestionViewModel question)
    {
        _question = question;
        Background = Brushes.Transparent;

        Picker = new OptionPicker { Options = Types, MinWidth = 150, MaxWidth = 350, FontSize = 13 }.WithToolTip(Strings.QuestionType);
        Picker.PropertyChanged += Picker_PropertyChanged;

        _hint.TextTrimming = TextTrimming.CharacterEllipsis;

        _typePlace.Children.Add(Picker);
        _fields.Children.Add(_typePlace);

        Children.Add(_fields);
        Children.Add(_hint);
        Update();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _question.PropertyChanged += Question_PropertyChanged;
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _question.PropertyChanged -= Question_PropertyChanged;
        base.OnDetachedFromVisualTree(e);
    }

    #region Layout

    protected override Size MeasureOverride(Size availableSize)
    {
        _fields.Measure(availableSize);
        var fields = _fields.DesiredSize;
        _isHintBelow = availableSize.Width - fields.Width - HintMargin < MinHintWidth;

        if (_isHintBelow)
        {
            // Most questions have the default type, its description is not worth a separate line
            _hint.IsVisible = _question.TypeName.Length > 0;
            _hint.MaxLines = 0;
            _hint.Measure(availableSize);

            return new Size(Math.Max(fields.Width, _hint.DesiredSize.Width), fields.Height + _hint.DesiredSize.Height);
        }

        _hint.IsVisible = true;
        _hint.MaxLines = 1;
        _hint.Measure(availableSize.WithWidth(availableSize.Width - fields.Width - HintMargin));

        return new Size(fields.Width + HintMargin + _hint.DesiredSize.Width, Math.Max(fields.Height, _hint.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var fields = _fields.DesiredSize;

        if (_isHintBelow)
        {
            _fields.Arrange(new Rect(0, 0, finalSize.Width, fields.Height));
            _hint.Arrange(new Rect(0, fields.Height, finalSize.Width, _hint.DesiredSize.Height));
            return finalSize;
        }

        _fields.Arrange(new Rect(0, 0, fields.Width, finalSize.Height));
        _hint.Arrange(new Rect(fields.Width + HintMargin, 0, finalSize.Width - fields.Width - HintMargin, finalSize.Height));
        return finalSize;
    }

    #endregion

    private void Question_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(QuestionViewModel.TypeName))
        {
            Update();
        }
    }

    private void Update()
    {
        var type = _question.TypeName;
        var isCustom = !OptionLists.QuestionTypes.ContainsKey(type);
        _isUpdating = true;

        try
        {
            // The name of a custom type is shown in the text field
            Picker.Value = isCustom ? OtherType : type;
        }
        finally
        {
            _isUpdating = false;
        }

        _hint.Text = GetHint(type);
        ToolTip.SetTip(_hint, _hint.Text);
        ShowHint();

        if (type.Length > 0 && _clearButton == null)
        {
            _clearButton = EditorUi.CreateButton("app_delete", Strings.ClearType, () => _question.ClearType.Execute(null), 8);
            DockPanel.SetDock(_clearButton, Dock.Right);
        }

        if (isCustom && _nameBox == null)
        {
            _nameBox = new CommitTextBox(false) { CommitOnEnter = true, MinWidth = 110, FontSize = 13, PlaceholderText = Loc.T("Имя типа", "Type name"), VerticalAlignment = VerticalAlignment.Center };
            _nameBox.Connect(_question, nameof(QuestionViewModel.TypeName), GetCustomName, SetCustomName);
        }

        EditorUi.SetChildren(_typePlace, type.Length > 0 ? [_clearButton!, Picker] : [Picker]);
        EditorUi.SetChildren(_fields, isCustom ? [_typePlace, _nameBox!] : [_typePlace]);
        InvalidateMeasure();
    }

    /// <summary>
    /// The description of the default type is shown only when the user is interested in it.
    /// </summary>
    private void ShowHint() => _hint.Opacity = _question.TypeName.Length > 0 || IsPointerOver || IsKeyboardFocusWithin ? 1 : 0;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsPointerOverProperty || change.Property == IsKeyboardFocusWithinProperty)
        {
            ShowHint();
        }
    }

    private string GetCustomName() => _question.TypeName == OtherType ? "" : _question.TypeName;

    private void SetCustomName(string name)
    {
        // An empty name means the default type, it is selected in the list
        if (!string.IsNullOrWhiteSpace(name))
        {
            _question.TypeName = name.Trim();
        }
    }

    private void Picker_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != OptionPicker.ValueProperty || _isUpdating || Picker.Value is not { } type)
        {
            return;
        }

        EditorUi.Execute(() => _question.TypeName = type);

        if (type == OtherType && _nameBox != null)
        {
            EditorActivation.Focus(_nameBox);
        }
    }

    /// <summary>
    /// Describes rules of the type.
    /// </summary>
    internal static string GetHint(string type) => type switch
    {
        QuestionTypes.Default => Loc.T(
            "Тип зависит от раунда: в таблице — «С кнопкой», в финале — «Для всех со ставкой»",
            "The type depends on the round: “With button” in a table, “For all with stake” in the final"),
        QuestionTypes.Simple => Strings.QuestionTypeSimpleHint,
        QuestionTypes.Stake => Strings.QuestionTypeStakeHint,
        QuestionTypes.Secret => Strings.QuestionTypeSecretHint,
        QuestionTypes.SecretPublicPrice => Strings.QuestionTypeSecretPublicPriceHint,
        QuestionTypes.SecretNoQuestion => Strings.QuestionTypeSecretNoQuestionHint,
        QuestionTypes.NoRisk => Strings.QuestionTypeNoRiskHint,
        QuestionTypes.ForAll => Strings.QuestionTypeForAllHint,
        QuestionTypes.StakeAll => Strings.QuestionTypeStakeAllHint,
        _ => Loc.T(
            "Особый тип: в игре такой вопрос придётся разыгрывать вручную",
            "Custom type: the showman has to play such a question manually")
    };
}
