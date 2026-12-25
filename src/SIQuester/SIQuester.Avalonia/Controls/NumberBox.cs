using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using System.Globalization;

namespace SIQuester.Mac.Controls;

/// <summary>
/// Text box for integers. The value is written when the box loses the focus or Enter is pressed, and only if the text has been changed.
/// </summary>
public class NumberBox : TextBox, ICommitEditor
{
    public static readonly StyledProperty<int> ValueProperty =
        AvaloniaProperty.Register<NumberBox, int>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<int> MinimumProperty = AvaloniaProperty.Register<NumberBox, int>(nameof(Minimum));

    public static readonly StyledProperty<int> MaximumProperty = AvaloniaProperty.Register<NumberBox, int>(nameof(Maximum), int.MaxValue);

    public static readonly StyledProperty<int> StepProperty = AvaloniaProperty.Register<NumberBox, int>(nameof(Step), 1);

    private bool _isEdited;
    private bool _isUpdating;

    protected override Type StyleKeyOverride => typeof(TextBox);

    public int Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>
    /// Minimum value. Negative numbers can be typed only when it is negative.
    /// </summary>
    public int Minimum
    {
        get => GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public int Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>
    /// Value change for Up and Down keys.
    /// </summary>
    public int Step
    {
        get => GetValue(StepProperty);
        set => SetValue(StepProperty, value);
    }

    public NumberBox()
    {
        MinWidth = 40;
        ShowValue();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ValueProperty)
        {
            ShowValue();
        }
        else if (change.Property == TextProperty && !_isUpdating)
        {
            _isEdited = true;
        }
    }

    private void ShowValue()
    {
        _isUpdating = true;

        try
        {
            Text = Value.ToString(CultureInfo.InvariantCulture);
            _isEdited = false;
        }
        finally
        {
            _isUpdating = false;
        }
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        var text = e.Text ?? "";

        if (text.Any(c => !char.IsAsciiDigit(c) && !(c == '-' && Minimum < 0)))
        {
            e.Handled = true;
            return;
        }

        base.OnTextInput(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                Commit();
                e.Handled = true;
                return;

            case Key.Escape when _isEdited:
                ShowValue();
                e.Handled = true;
                return;

            case Key.Up:
            case Key.Down:
                Commit();
                SetCurrentValue(ValueProperty, Clamp((long)Value + (e.Key == Key.Up ? Step : -Step)));
                SelectAll();
                e.Handled = true;
                return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        Commit();
        base.OnLostFocus(e);
    }

    /// <inheritdoc />
    public void Commit()
    {
        if (!_isEdited)
        {
            return;
        }

        var text = Text?.Trim() ?? "";

        var value = long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? Clamp(number)
            : text.Length == 0 ? Clamp(0) : Value;

        SetCurrentValue(ValueProperty, value);
        ShowValue();
    }

    private int Clamp(long value) => (int)Math.Clamp(value, Minimum, Math.Max(Minimum, Maximum));
}
