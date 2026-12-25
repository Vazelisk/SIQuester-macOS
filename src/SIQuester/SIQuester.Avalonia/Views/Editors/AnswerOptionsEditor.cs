using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using System.Collections.Specialized;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Edits answer options: their texts and pictures, order, and which of them is right.
/// </summary>
internal sealed class AnswerOptionsEditor : StackPanel
{
    private readonly QuestionViewModel _question;
    private readonly StepParametersViewModel _options;
    private readonly Dictionary<StepParameterViewModel, AnswerOptionRow> _rows = [];
    private readonly Button _addButton;
    private bool _isUpdateScheduled;

    /// <summary>
    /// Shown options.
    /// </summary>
    public IReadOnlyList<AnswerOptionRow> Rows => [.. Children.OfType<AnswerOptionRow>()];

    public Button AddButton => _addButton;

    public AnswerOptionsEditor(QuestionViewModel question, StepParametersViewModel options)
    {
        _question = question;
        _options = options;

        Spacing = 2;
        Background = Brushes.Transparent;

        _addButton = EditorUi.CreateTextButton(Strings.AddOption, () => AddOption(), "app_add");
        ItemDrag.SetTarget(this, GetDropPlace);
        Update();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _options.CollectionChanged += Options_CollectionChanged;
        _question.Right.CollectionChanged += Options_CollectionChanged;
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _options.CollectionChanged -= Options_CollectionChanged;
        _question.Right.CollectionChanged -= Options_CollectionChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void Options_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // A single command changes several options
        if (!_isUpdateScheduled)
        {
            _isUpdateScheduled = true;
            Dispatcher.UIThread.Post(Update);
        }
    }

    private void Update()
    {
        _isUpdateScheduled = false;

        foreach (var option in _rows.Keys.Except(_options.Select(option => option.Value)).ToArray())
        {
            _rows.Remove(option);
        }

        var right = QuestionParameters.GetAnswer(_question);
        var controls = new List<Control>();

        foreach (var option in _options)
        {
            if (!_rows.TryGetValue(option.Value, out var row))
            {
                row = _rows[option.Value] = new AnswerOptionRow(this, option.Value);
            }

            row.Show(option.Key, option.Key == right, _options.DeleteItem.CanExecute(null));
            controls.Add(row);
        }

        controls.Add(_addButton);
        EditorUi.SetChildren(this, controls);
    }

    private StepParameterRecord GetRecord(StepParameterViewModel option) => _options.First(record => record.Value == option);

    /// <summary>
    /// Adds an empty option and moves the focus to it.
    /// </summary>
    private void AddOption()
    {
        _options.AddItem.Execute(_question);

        if (_options[^1].Value.ContentValue is [var item, ..])
        {
            QDocument.ActivatedObject = item;
        }
    }

    public void Remove(StepParameterViewModel option)
    {
        if (_options.DeleteItem.CanExecute(null))
        {
            _options.DeleteItem.Execute(GetRecord(option));
        }
    }

    /// <summary>
    /// Removes an empty option and moves the focus to the previous one. Enter after the last option adds one more, which is often not needed.
    /// </summary>
    public void RemoveEmpty(StepParameterViewModel option)
    {
        if (_options.IndexOf(GetRecord(option)) is > 0 and var index && _options.DeleteItem.CanExecute(null))
        {
            FocusOption(_options[index - 1].Value);
            Remove(option);
        }
    }

    public void MakeRight(StepParameterViewModel option) => _options.MakeRight.Execute(GetRecord(option));

    /// <summary>
    /// Moves the focus to the next option. A new option is created after the last one if it is not empty.
    /// </summary>
    public void GoToNext(StepParameterViewModel option)
    {
        var index = _options.IndexOf(GetRecord(option));

        if (index + 1 < _options.Count)
        {
            FocusOption(_options[index + 1].Value);
        }
        else if (option.ContentValue is [var item, ..] && !ContentOperations.IsBlank(item))
        {
            EditorUi.Execute(AddOption);
        }
    }

    private void FocusOption(StepParameterViewModel option)
    {
        if (option.ContentValue is [var item, ..] && _rows.TryGetValue(option, out var row))
        {
            row.Content.FocusItem(item);
        }
    }

    /// <summary>
    /// Moves an option to another place. Labels stay on their places, the right option stays right.
    /// </summary>
    /// <param name="from">Option index.</param>
    /// <param name="to">Position in the list before the option is taken out of it.</param>
    public void Move(int from, int to)
    {
        var order = _options.Select(option => option.Value).ToList();
        var moved = order[from];
        var rightOption = _options.FirstOrDefault(option => option.Key == QuestionParameters.GetAnswer(_question)).Value;

        order.Insert(Math.Clamp(to, 0, order.Count), moved);
        order.RemoveAt(from < to ? from : from + 1);

        if (order.SequenceEqual(_options.Select(option => option.Value)))
        {
            return;
        }

        QuestionParameters.Change(_question, () =>
        {
            for (var i = 0; i < order.Count; i++)
            {
                if (_options[i].Value != order[i])
                {
                    _options[i] = new StepParameterRecord(_options[i].Key, order[i]);
                }
            }

            if (rightOption != null)
            {
                QuestionParameters.SetAnswer(_question, _options[order.IndexOf(rightOption)].Key);
            }
        });
    }

    /// <summary>
    /// Moves an option one place up or down.
    /// </summary>
    public void Shift(StepParameterViewModel option, bool down)
    {
        var index = _options.IndexOf(GetRecord(option));
        var target = down ? index + 2 : index - 1;

        if (target >= 0 && target <= _options.Count)
        {
            Move(index, target);
            FocusOption(option);
        }
    }

    /// <summary>
    /// Writes lines to the option and to the following ones. New options are created when it is necessary.
    /// </summary>
    public void PasteLines(StepParameterViewModel option, IReadOnlyList<string> lines) => QuestionParameters.Change(_question, () =>
    {
        var index = _options.IndexOf(GetRecord(option));

        foreach (var line in lines)
        {
            if (index == _options.Count)
            {
                _options.AddItem.Execute(_question);
            }

            if (_options[index++].Value.ContentValue is { } content)
            {
                ContentOperations.Insert(content, 0, [new SIPackages.ContentItem { Type = ContentTypes.Text, Value = line, Placement = ContentPlacements.Screen }]);
            }
        }
    });

    private DropPlace? GetDropPlace(object data, Point point, bool isCopy)
    {
        if (data is not DraggedOption { Options: var options, Option: var option } || options != _options)
        {
            return null;
        }

        var rows = Rows;
        var from = _options.IndexOf(GetRecord(option));
        var to = rows.TakeWhile(row => point.Y > row.Bounds.Center.Y).Count();
        var top = to < rows.Count ? rows[to].Bounds.Top - Spacing : rows[^1].Bounds.Bottom;

        return new DropPlace(new Rect(0, top, Bounds.Width, 2), () => Move(from, to));
    }

    /// <summary>
    /// Data of a dragged option.
    /// </summary>
    internal sealed record DraggedOption(StepParametersViewModel Options, StepParameterViewModel Option);

    /// <summary>
    /// Starts dragging of the option.
    /// </summary>
    public void StartDrag(AnswerOptionRow row, string label, PointerPressedEventArgs e) =>
        ItemDrag.Prepare(row, new DraggedOption(_options, row.Option), $"{Loc.T("Вариант", "Option")} {label}", e);
}
