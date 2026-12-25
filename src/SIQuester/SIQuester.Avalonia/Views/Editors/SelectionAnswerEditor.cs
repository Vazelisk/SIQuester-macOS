using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Selects the right option. The options themselves are edited together with other parameters of the question.
/// </summary>
internal sealed class SelectionAnswerEditor : StackPanel
{
    private readonly QuestionViewModel _question;
    private readonly StepParametersViewModel? _options;
    private readonly WrapPanel _buttons = new();
    private readonly TextBlock _text = new() { FontStyle = FontStyle.Italic, TextWrapping = TextWrapping.Wrap, MaxWidth = 380, Margin = new Thickness(3, 0) };
    private ContentItemsViewModel? _shownContent;
    private ContentItemViewModel? _shownItem;
    private bool _isUpdateScheduled;

    /// <summary>
    /// The editor is out of date when the options have been replaced, for example by undo.
    /// </summary>
    public bool IsActual => _options == _question.AnswerOptions?.GroupValue;

    /// <summary>
    /// Button for every option.
    /// </summary>
    public IReadOnlyList<ToggleButton> Buttons => [.. _buttons.Children.OfType<ToggleButton>()];

    /// <summary>
    /// Text of the right option.
    /// </summary>
    public string? RightText => _text.Text;

    public SelectionAnswerEditor(QuestionViewModel question)
    {
        _question = question;
        _options = question.AnswerOptions?.GroupValue;

        Spacing = 2;
        _text.WithResource(TextBlock.ForegroundProperty, "WindowForegroundBrush");

        Children.Add(_buttons);
        Children.Add(new Border { Child = _text, Padding = new Thickness(3), CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left }
            .WithResource(Border.BackgroundProperty, "RightAnswerBrush"));

        Update();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _question.Right.CollectionChanged += OnChanged;

        if (_options != null)
        {
            _options.CollectionChanged += OnChanged;
        }

        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _question.Right.CollectionChanged -= OnChanged;

        if (_options != null)
        {
            _options.CollectionChanged -= OnChanged;
        }

        WatchContent(null);
        base.OnDetachedFromVisualTree(e);
    }

    private void OnChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScheduleUpdate();

    private void Content_PropertyChanged(object? sender, PropertyChangedEventArgs e) => ScheduleUpdate();

    private void ScheduleUpdate()
    {
        if (!_isUpdateScheduled)
        {
            _isUpdateScheduled = true;
            Dispatcher.UIThread.Post(Update);
        }
    }

    /// <summary>
    /// The text of the right option is shown, so it must follow the changes: the item can be edited or replaced by another one.
    /// </summary>
    private void WatchContent(ContentItemsViewModel? content)
    {
        var item = content?.FirstOrDefault();

        if (_shownContent != content)
        {
            if (_shownContent != null)
            {
                _shownContent.CollectionChanged -= OnChanged;
            }

            _shownContent = content;

            if (_shownContent != null)
            {
                _shownContent.CollectionChanged += OnChanged;
            }
        }

        if (_shownItem != item)
        {
            if (_shownItem != null)
            {
                _shownItem.Model.PropertyChanged -= Content_PropertyChanged;
            }

            _shownItem = item;

            if (_shownItem != null)
            {
                _shownItem.Model.PropertyChanged += Content_PropertyChanged;
            }
        }
    }

    private void Update()
    {
        _isUpdateScheduled = false;

        var right = QuestionParameters.GetAnswer(_question);
        var buttons = Buttons;
        var options = _options ?? Enumerable.Empty<StepParameterRecord>();

        if (!buttons.Select(button => (string?)button.Content).SequenceEqual(options.Select(option => option.Key)))
        {
            _buttons.Children.Clear();
            _buttons.Children.AddRange(options.Select(option => CreateButton(option.Key)));
            buttons = Buttons;
        }

        foreach (var button in buttons)
        {
            var key = (string)button.Content!;
            var isRight = key == right;

            button.IsChecked = isRight;
            button.FontWeight = isRight ? FontWeight.Bold : FontWeight.Normal;
            button.WithResource(TemplatedControl.ForegroundProperty, "WindowForegroundBrush");
            ToolTip.SetTip(button, Describe(options.First(option => option.Key == key).Value.ContentValue?.FirstOrDefault()));
        }

        var content = options.FirstOrDefault(option => option.Key == right).Value?.ContentValue;

        _text.Text = buttons.Any(button => button.IsChecked == true)
            ? Describe(content?.FirstOrDefault())
            : Loc.T("Правильный вариант не выбран", "The right option is not selected");

        WatchContent(TopLevel.GetTopLevel(this) == null ? null : content);
    }

    private ToggleButton CreateButton(string key)
    {
        var button = new ToggleButton { Classes = { "tool", "letter" }, Content = key, MinWidth = 28, Padding = new Thickness(6, 3), Margin = new Thickness(0, 0, 3, 0) };

        button.Click += (_, _) =>
        {
            EditorUi.Execute(() =>
            {
                if (_options?.FirstOrDefault(option => option.Key == key) is { Value: not null } option)
                {
                    _options.MakeRight.Execute(option);
                }
            });

            // A click on the right option must not uncheck it
            Update();
        };

        return button;
    }

    private static string Describe(ContentItemViewModel? item) => item == null || string.IsNullOrWhiteSpace(item.Model.Value)
        ? Loc.T("(пустой вариант)", "(empty option)")
        : QuestionParameters.Describe(item.Model);
}
