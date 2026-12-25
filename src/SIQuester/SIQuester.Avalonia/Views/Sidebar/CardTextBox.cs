using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using SIQuester.Mac.Controls;

namespace SIQuester.Mac.Views.Sidebar;

/// <summary>
/// Text field of an author or a source. The text is written when the field loses the focus or Enter is pressed, and only if it has been changed.
/// </summary>
/// <remarks>
/// Fields of authors and sources can be null. A usual binding would replace null with an empty string when the user just visits the field,
/// which is an undo step and a change of the package.
/// </remarks>
public sealed class CardTextBox : TextBox, ICommitEditor
{
    public static readonly StyledProperty<string?> ValueProperty =
        AvaloniaProperty.Register<CardTextBox, string?>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    private string _writtenText = "";

    protected override Type StyleKeyOverride => typeof(TextBox);

    public string? Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ValueProperty)
        {
            ShowValue();
        }
    }

    private void ShowValue() => Text = _writtenText = Value ?? "";

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                Commit();
                e.Handled = true;
                return;

            case Key.Escape when Text != _writtenText:
                ShowValue();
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
        var text = Text ?? "";

        if (text != _writtenText)
        {
            SetCurrentValue(ValueProperty, text);
        }
    }
}
