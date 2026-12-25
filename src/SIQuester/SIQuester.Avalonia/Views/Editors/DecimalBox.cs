using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SIQuester.Mac.Controls;
using System.Globalization;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Text field for numbers with two digits after the separator. The value is written when the field loses the focus or Enter is pressed.
/// </summary>
internal sealed class DecimalBox : TextBox, ICommitEditor
{
    private const double Step = 0.01;

    private double? _value;

    /// <summary>
    /// Raised when the user has entered another value.
    /// </summary>
    public event Action<double>? ValueChanged;

    protected override Type StyleKeyOverride => typeof(TextBox);

    public double Maximum { get; init; } = 1;

    /// <summary>
    /// Shown value or null if it is unknown.
    /// </summary>
    public double? Value
    {
        get => _value;
        set
        {
            _value = value;
            ShowValue();
        }
    }

    public DecimalBox()
    {
        UpdateWidth();
        MinWidth = 40;
        IsUndoEnabled = false;
    }

    /// <summary>
    /// The number "0,46" must be visible with any font size.
    /// </summary>
    private void UpdateWidth() => Width = Math.Max(52, Math.Ceiling(FontSize * 2.4 + 16));

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == FontSizeProperty)
        {
            UpdateWidth();
        }
    }

    private string ValueText => _value is { } value ? PointGeometry.FormatNumber(value) : "";

    private void ShowValue() => Text = ValueText;

    protected override void OnTextInput(TextInputEventArgs e)
    {
        if (e.Text?.Any(c => !char.IsAsciiDigit(c) && c is not (',' or '.')) == true)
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
            case Key.Enter when Text != ValueText:
                Commit();
                e.Handled = true;
                return;

            case Key.Escape when Text != ValueText:
                ShowValue();
                e.Handled = true;
                return;

            case Key.Up or Key.Down:
                Commit();
                Write((_value ?? 0) + (e.Key == Key.Up ? Step : -Step));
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
        // The text is compared, not the value: visiting the field must not change anything
        if ((Text ?? "") == ValueText)
        {
            return;
        }

        if (double.TryParse(Text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            Write(value);
        }
        else
        {
            ShowValue();
        }
    }

    private void Write(double value)
    {
        value = Math.Round(Math.Clamp(value, 0, Maximum), 2);
        var isChanged = value != _value;

        Value = value;

        if (isChanged)
        {
            ValueChanged?.Invoke(value);
        }
    }
}
