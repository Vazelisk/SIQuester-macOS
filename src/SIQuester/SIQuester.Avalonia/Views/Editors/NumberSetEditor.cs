using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Model;
using System.ComponentModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Edits a set of numbers: a price which is selected by a player who has got a secret question.
/// </summary>
internal sealed class NumberSetEditor : WrapPanel, IMultilineEditor
{
    private const int MaxValue = 100_000;

    private const double Spacing = 5;

    /// <summary>
    /// Number of prices which are offered when the range is selected.
    /// </summary>
    private const int MaxStepCount = 4;

    private readonly QuestionViewModel _question;
    private readonly NumberSetEditorNewViewModel _numbers;
    private readonly OptionPicker _mode;
    private readonly Dictionary<string, StackPanel> _fields = [];
    private Control? _warning;
    private bool _isUpdating;

    /// <summary>
    /// List of modes.
    /// </summary>
    public OptionPicker Mode => _mode;

    /// <summary>
    /// Fields used in the current mode: minimum, maximum, step.
    /// </summary>
    public IReadOnlyList<NumberBox> Boxes => [.. Children.OfType<StackPanel>().Select(panel => panel.Children.OfType<NumberBox>().Single())];

    /// <summary>
    /// Shown when the first number is greater than the second one.
    /// </summary>
    public Control? Warning => _warning is { Parent: not null } ? _warning : null;

    /// <inheritdoc />
    public double FirstLineHeight => _mode.DesiredSize.Height;

    public NumberSetEditor(QuestionViewModel question, NumberSetEditorNewViewModel numbers)
    {
        _question = question;
        _numbers = numbers;

        ItemSpacing = Spacing;
        LineSpacing = Spacing;

        _mode = new OptionPicker { Options = OptionLists.NumberSetModes, MinWidth = 150, FontSize = 13 };
        _mode.PropertyChanged += Mode_PropertyChanged;

        Update();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _numbers.PropertyChanged += Numbers_PropertyChanged;
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _numbers.PropertyChanged -= Numbers_PropertyChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void Numbers_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Update();

    private void Update()
    {
        _isUpdating = true;

        try
        {
            _mode.Value = _numbers.Mode.ToString();

            var controls = new List<Control> { _mode };

            var minimum = (nameof(_numbers.Minimum), _numbers.Minimum, (Action<int>)(value => _numbers.Minimum = value));
            var maximum = (nameof(_numbers.Maximum), _numbers.Maximum, (Action<int>)(value => _numbers.Maximum = value));
            var step = (nameof(_numbers.Step), _numbers.Step, (Action<int>)(value => _numbers.Step = value));

            controls.AddRange(_numbers.Mode switch
            {
                NumberSetMode.FixedValue => [GetField("", minimum)],
                NumberSetMode.Range => [GetField("", minimum), GetField(Strings.Or, maximum)],
                NumberSetMode.RangeWithStep => [GetField(Strings.From, minimum), GetField(Strings.To, maximum), GetField(Strings.WithStep, step)],
                _ => Array.Empty<Control>()
            });

            if (_numbers.Mode is NumberSetMode.Range or NumberSetMode.RangeWithStep && _numbers.Minimum > _numbers.Maximum)
            {
                controls.Add(_warning ??= EditorUi.CreateIcon("app_warning", 15, "WarningBrush")
                    .WithToolTip(Loc.T("Первое число больше второго: игра изменит этот интервал", "The first number is greater than the second one: the game will change this range")));
            }

            EditorUi.SetChildren(this, controls);
        }
        finally
        {
            _isUpdating = false;
        }
    }

    /// <summary>
    /// Gets a text field with its caption. They always stay in the same line.
    /// </summary>
    private StackPanel GetField(string caption, (string name, int value, Action<int> write) property)
    {
        if (!_fields.TryGetValue(property.name, out var field))
        {
            var box = new NumberBox { Minimum = 1, Maximum = MaxValue, Width = 70, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };

            box.PropertyChanged += (_, e) =>
            {
                // The fixed price consists of two equal numbers, but it is a single change for the user
                if (e.Property == NumberBox.ValueProperty && !_isUpdating)
                {
                    Record(() => property.write(box.Value));
                }
            };

            field = _fields[property.name] = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Spacing, Children = { EditorUi.CreateLabel(""), box } };
        }

        var label = (TextBlock)field.Children[0];
        label.Text = caption;
        label.IsVisible = caption.Length > 0;
        ((NumberBox)field.Children[1]).Value = property.value;
        return field;
    }

    private void Mode_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != OptionPicker.ValueProperty || _isUpdating || !Enum.TryParse<NumberSetMode>(_mode.Value, out var mode))
        {
            return;
        }

        EditorUi.Execute(() => Record(() =>
        {
            _numbers.Mode = mode;

            // Zero means "minimum or maximum in the round", so real prices are offered at once
            if (mode != NumberSetMode.MinimumOrMaximumInRound && _numbers.Minimum == 0)
            {
                _numbers.Minimum = Math.Clamp(_question.Model.Price, 1, MaxValue / MaxStepCount);
            }

            if (mode is NumberSetMode.Range or NumberSetMode.RangeWithStep && _numbers.Maximum <= _numbers.Minimum)
            {
                _numbers.Maximum = _numbers.Minimum * (mode == NumberSetMode.Range ? 2 : MaxStepCount);
            }

            if (mode == NumberSetMode.RangeWithStep && _numbers.Step == 0)
            {
                _numbers.Step = _numbers.Minimum;
            }
        }));
    }

    private void Record(Action change)
    {
        if (_question.OwnerTheme?.OwnerRound?.OwnerPackage?.Document is { } document)
        {
            document.OperationsManager.RecordComplexChange(change);
        }
        else
        {
            change();
        }
    }
}
