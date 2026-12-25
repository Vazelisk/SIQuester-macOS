using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.Mac.Services.Spelling;
using SIQuester.Mac.Tools;
using SIQuester.Mac.Views.Spelling;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Edits answers of a question. The editor depends on the answer type: texts, a number, a point on a picture, one of the options.
/// </summary>
public sealed partial class AnswersView : UserControl
{
    /// <summary>
    /// Long answers are wrapped, so they do not take the place of the question. When there is more space, lists are stretched.
    /// </summary>
    private const double MaxAnswerWidth = 400;

    private QuestionViewModel? _question;
    private Button? _typeButton;
    private Button? _filmButton;
    private Panel? _header;
    private TextBlock? _typeName;
    private Control? _editor;
    private string? _shownType;
    private TextListEditor? _wrongAnswers;
    private bool _isShown;
    private bool _isUpdateScheduled;

    /// <summary>
    /// Button which selects the answer type.
    /// </summary>
    internal Button? TypeButton => _typeButton;

    /// <summary>
    /// Button which finds a film and adds its titles to answers.
    /// </summary>
    internal Button? FilmButton => _filmButton;

    /// <summary>
    /// Shown answer type.
    /// </summary>
    internal string? TypeCaption => _typeName?.Text;

    /// <summary>
    /// Editor of the right answer for the current answer type.
    /// </summary>
    internal Control? Editor => _editor;

    /// <summary>
    /// Editor of wrong answers. Null when there are no wrong answers.
    /// </summary>
    internal TextListEditor? WrongAnswers => _wrongAnswers;

    public AnswersView()
    {
        InitializeComponent();

        ItemDrag.SetTarget(this, GetDropPlace);
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragEnterHandler(this, OnFilesDragOver);
        DragDrop.AddDragOverHandler(this, OnFilesDragOver);
        DragDrop.AddDropHandler(this, OnFilesDrop);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        var question = DataContext as QuestionViewModel;

        if (question == _question)
        {
            return;
        }

        Unsubscribe();
        Clear();
        _question = question;

        if (_isShown)
        {
            Subscribe();
            Update();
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

    protected override Size MeasureOverride(Size availableSize) =>
        base.MeasureOverride(availableSize.WithWidth(Math.Min(availableSize.Width, MaxAnswerWidth)));

    private void Subscribe()
    {
        if (_question != null)
        {
            ((INotifyPropertyChanged)_question.Parameters).PropertyChanged += Question_PropertyChanged;
            _question.PropertyChanged += Question_PropertyChanged;
            _question.Model.PropertyChanged += Question_PropertyChanged;
            _question.Wrong.CollectionChanged += Wrong_CollectionChanged;
        }
    }

    private void Unsubscribe()
    {
        if (_question != null)
        {
            ((INotifyPropertyChanged)_question.Parameters).PropertyChanged -= Question_PropertyChanged;
            _question.PropertyChanged -= Question_PropertyChanged;
            _question.Model.PropertyChanged -= Question_PropertyChanged;
            _question.Wrong.CollectionChanged -= Wrong_CollectionChanged;
        }
    }

    private void Question_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(StepParametersViewModel.AnswerType) or nameof(QuestionViewModel.AnswerOptions) or nameof(Question.Price))
        {
            ScheduleUpdate();
        }
    }

    private void Wrong_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScheduleUpdate();

    /// <summary>
    /// A change of the answer type consists of several changes.
    /// </summary>
    private void ScheduleUpdate()
    {
        if (!_isUpdateScheduled)
        {
            _isUpdateScheduled = true;
            Dispatcher.UIThread.Post(Update);
        }
    }

    private void Clear()
    {
        // The text being typed belongs to the previous question
        foreach (var editor in root.Children.OfType<ICommitEditor>().ToArray())
        {
            editor.Commit();
        }

        root.Children.Clear();
        (_editor, _shownType, _wrongAnswers, _header, _typeButton, _filmButton, _typeName) = (null, null, null, null, null, null, null);
    }

    private void Update()
    {
        _isUpdateScheduled = false;

        if (_question is not { } question || !_isShown)
        {
            return;
        }

        if (question.Model.Price == Question.InvalidPrice)
        {
            // There is nothing to answer
            Clear();
            return;
        }

        var type = question.Parameters.AnswerType;

        if (_editor == null || type != _shownType || (_editor as SelectionAnswerEditor)?.IsActual == false)
        {
            _shownType = type;
            _editor = CreateEditor(question, type);

            // The toolbar must not offer commands for the list which is not shown any more
            if (_editor is not TextListEditor && question.Right.OwnerDocument is { } document && document.ActiveItem == question.Right)
            {
                document.ActiveItem = null;
            }
        }

        _header ??= CreateHeader();
        _typeName!.Text = GetTypeCaption(type);
        _filmButton!.IsVisible = PackageTools.CanFindFilm(question);

        var controls = new List<Control> { _header, _editor };

        // Other answer types do not use wrong answers
        if (question.Wrong.Count > 0 && !question.IsManagedByClient)
        {
            if (_wrongAnswers == null)
            {
                _wrongAnswers = CreateList(question.Wrong, "WrongAnswerBrush", Loc.T("Неправильный ответ", "Wrong answer"), Strings.WrongAnswers);
                EditorUi.RemoveLastByBackspace(_wrongAnswers, question.Wrong, () => (_editor as TextListEditor)?.FocusItem(question.Right.Count - 1, true));
            }

            controls.Add(_wrongAnswers);
        }
        else
        {
            _wrongAnswers = null;
        }

        EditorUi.SetChildren(root, controls);

        if (_wrongAnswers != null && EditorActivation.Take(question.Wrong))
        {
            _wrongAnswers.FocusItem(question.Wrong.Count - 1);
        }
    }

    private static Control CreateEditor(QuestionViewModel question, string type) => type switch
    {
        StepParameterValues.SetAnswerTypeType_Number => new NumericAnswerEditor(question),
        StepParameterValues.SetAnswerTypeType_Point => new PointAnswerEditor(question),
        StepParameterValues.SetAnswerTypeType_Select => new SelectionAnswerEditor(question),
        StepParameterValues.SetAnswerTypeType_ManagedByClient => CreateClientMessage(question),
        _ => CreateList(question.Right, "RightAnswerBrush", Loc.T("Правильный ответ", "Right answer"), ViewModel.Properties.Resources.RightAnswer)
    };

    private static TextListEditor CreateList(AnswersViewModel answers, string brush, string placeholder, string toolTip)
    {
        var editor = new TextListEditor { FontStyle = FontStyle.Italic, Placeholder = placeholder, Padding = new Thickness(3), MinWidth = 75, Items = answers }
            .WithResource(BackgroundProperty, brush);

        EditScope.SetItem(editor, answers);
        SpellCheck.SetKind(editor, SpellingKind.Title);
        Avalonia.Automation.AutomationProperties.SetName(editor, toolTip);
        return editor;
    }

    /// <summary>
    /// Mini-games check answers themselves.
    /// </summary>
    private static Control CreateClientMessage(QuestionViewModel question)
    {
        var hasPage = QuestionParameters.Find(question, QuestionParameterNames.Question)?.ContentValue?.Any(item => item.Model.Type == ContentTypes.Html) == true;

        var hint = EditorUi.CreateHint(hasPage
            ? Loc.T("Ответ проверяет HTML-страница из содержимого вопроса", "The answer is checked by the HTML page of the question")
            : Loc.T("Добавьте в вопрос HTML-страницу: она должна проверять ответ", "Add an HTML page to the question: it must check the answer"));

        hint.MaxWidth = 260;

        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(3),
            Children = { EditorUi.CreateIcon("app_managed_answer", 18, hasPage ? "IconBrush" : "WarningBrush").WithToolTip(Strings.SetAnswerTypeType_ManagedByClient), hint }
        };
    }

    #region Answer type

    /// <summary>
    /// Gets a caption of the answer: "Ответ: текст".
    /// </summary>
    private static string GetTypeCaption(string type)
    {
        var name = OptionLists.GetName(OptionLists.AnswerTypes, type);
        return name.Length == 0 ? Strings.Answer : $"{Strings.Answer}: {char.ToLower(name[0], CultureInfo.CurrentUICulture)}{name[1..]}";
    }

    private Panel CreateHeader()
    {
        _typeButton = CreateTypeButton();
        _filmButton = EditorUi.CreateButton("mac_film", Loc.T("Найти фильм и добавить другие его названия (⌘L)", "Find a film and add its other titles (⌘L)"), FindFilm, 14);
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _typeButton, _filmButton } };
    }

    private void FindFilm()
    {
        if (_question is { Right.OwnerDocument: { } document } question)
        {
            PackageTools.FindFilm(document, question);
        }
    }

    private Button CreateTypeButton()
    {
        _typeName = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };

        var button = new Button
        {
            Classes = { "tool" },
            Focusable = false,
            Padding = new Thickness(4, 1),
            HorizontalAlignment = HorizontalAlignment.Left,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { _typeName, EditorUi.CreateIcon("mac_chevron", 8) } }
        }.WithToolTip(Strings.AnswerType);

        button.Click += (_, _) => CreateTypeMenu().ShowAt(button);
        return button;
    }

    /// <summary>
    /// Creates a menu with answer types.
    /// </summary>
    internal MenuFlyout CreateTypeMenu()
    {
        var menu = new MenuFlyout();

        if (_question is not { } question)
        {
            return menu;
        }

        foreach (var (type, name) in OptionLists.AnswerTypes)
        {
            var item = EditorUi.CreateMenuItem(name, () => question.SetAnswerType.Execute(type));
            item.ToggleType = MenuItemToggleType.Radio;
            item.IsChecked = type == question.Parameters.AnswerType;
            menu.Items.Add(item);
        }

        return menu;
    }

    #endregion

    #region Drag and drop

    /// <summary>
    /// Media dropped on a text answer become a complex answer of the question.
    /// </summary>
    private DropPlace? GetDropPlace(object data, Point point, bool isCopy)
    {
        if (!IsEffectivelyEnabled || _question is not { } question || question.IsManagedByClient)
        {
            return null;
        }

        return data is MediaItemViewModel media && CollectionNames.TryGetContentType(media.Type) is { } contentType && !question.Parameters.HasComplexAnswer
            ? new DropPlace(new Rect(Bounds.Size), () => ContentCommands.UseFile(question.Right.OwnerDocument!, media, file => MediaPicker.AddPackageFiles(question.Right, [file], contentType)), true)
            : null;
    }

    private string[] GetFiles(DragEventArgs e)
    {
        if (!IsEffectivelyEnabled || _question is not { IsManagedByClient: false })
        {
            return [];
        }

        return [.. e.DataTransfer.TryGetFiles()?.Select(file => file.TryGetLocalPath()).OfType<string>().Where(file => MediaFiles.GetStorageName(file) != null) ?? []];
    }

    private void OnFilesDragOver(object? sender, DragEventArgs e)
    {
        if (GetFiles(e).Length > 0)
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void OnFilesDrop(object? sender, DragEventArgs e)
    {
        if (_question is not { } question || GetFiles(e) is not { Length: > 0 } files)
        {
            return;
        }

        e.Handled = true;

        // Posted: the drag operation must be finished before a message can be shown
        Dispatcher.UIThread.Post(() => EditorUi.Execute(() => question.Right.TryPasteMedia(MediaFiles.Collect(files))));
    }

    #endregion
}
