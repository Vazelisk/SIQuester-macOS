using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Shows a duration in seconds and turns into a text field when it is clicked.
/// </summary>
/// <remarks>
/// A question can contain many timed items. A text field is created only for the edited one.
/// </remarks>
internal sealed class DurationBadge : Border, ICommitEditor
{
    private readonly TextBlock _text = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _panel;
    private TextBox? _box;
    private TimeSpan? _value;

    /// <summary>
    /// Raised when the user has entered another duration.
    /// </summary>
    public event Action<TimeSpan>? ValueChanged;

    /// <summary>
    /// Raised when editing is finished from the keyboard. The focus must be returned to the owner of the badge.
    /// </summary>
    public event Action? Completed;

    /// <summary>
    /// Shown duration. Null means that it is different for several items.
    /// </summary>
    public TimeSpan? Value
    {
        get => _value;
        set
        {
            if (_value != value)
            {
                _value = value;
                ShowValue();
            }
        }
    }

    /// <summary>
    /// Is the text field opened.
    /// </summary>
    public bool IsEditing => _box != null;

    public DurationBadge(string? toolTip = null)
    {
        _panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 3,
            Children = { EditorUi.CreateIcon("app_time", 11), _text }
        };

        Child = _panel;
        Padding = new Thickness(5, 1);
        MinHeight = 20;
        CornerRadius = new CornerRadius(3);
        VerticalAlignment = VerticalAlignment.Center;
        Cursor = new Cursor(StandardCursorType.Hand);

        this.WithResource(BackgroundProperty, "ContentItemDurationBrush");
        this.WithToolTip($"{toolTip ?? Strings.Duration} ({Loc.T("секунды; «авто» — выбирает игра", "seconds; “auto” is selected by the game")})");
        ShowValue();
    }

    private void ShowValue() => _text.Text = _value switch
    {
        null => Loc.T("разная", "mixed"),
        { Ticks: 0 } => Loc.T("авто", "auto"),
        { } value => DurationText.FormatWithUnits(value)
    };

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (!IsEditing && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginEdit();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Opens the text field.
    /// </summary>
    /// <param name="text">Initial text. By default the current value is selected.</param>
    public void BeginEdit(string? text = null)
    {
        if (_box != null)
        {
            return;
        }

        var box = _box = new TextBox
        {
            Classes = { "inline" },
            FontSize = 12,
            MinWidth = 34,
            MaxLength = 8,
            Text = text ?? (_value is { Ticks: > 0 } value ? DurationText.Format(value) : ""),
            VerticalAlignment = VerticalAlignment.Center
        };

        if (text == null)
        {
            box.SelectAll();
        }
        else
        {
            box.CaretIndex = text.Length;
        }

        box.AttachedToVisualTree += (_, _) => EditorActivation.Focus(box);
        box.LostFocus += (_, _) => EndEdit(true);
        box.AddHandler(KeyDownEvent, OnBoxKeyDown, RoutingStrategies.Tunnel);
        box.AddHandler(TextInputEvent, OnBoxTextInput, RoutingStrategies.Tunnel);

        _text.Text = Loc.T("с", "s");
        _panel.Children.Insert(1, box);
    }

    private static void OnBoxTextInput(object? sender, TextInputEventArgs e) =>
        e.Handled = e.Text?.Any(c => !char.IsAsciiDigit(c) && c is not (',' or '.' or ':')) == true;

    private void OnBoxKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                Finish(true);
                break;

            case Key.Escape:
                Finish(false);
                break;

            case Key.Up:
            case Key.Down:
                if (DurationText.TryParse(_box?.Text, out var duration))
                {
                    var changed = duration + TimeSpan.FromSeconds(e.Key == Key.Up ? 1 : -1);
                    _box!.Text = DurationText.Format(changed < TimeSpan.Zero ? TimeSpan.Zero : changed);
                    _box.SelectAll();
                }

                break;

            default:
                return;
        }

        e.Handled = true;
    }

    private void Finish(bool save)
    {
        EndEdit(save);
        Completed?.Invoke();
    }

    private void EndEdit(bool save)
    {
        if (_box is not { } box)
        {
            return;
        }

        if (save)
        {
            Commit();
        }

        _box = null;
        _panel.Children.Remove(box);
        ShowValue();
    }

    /// <inheritdoc />
    public void Commit()
    {
        // The text is compared, not the value: visiting the field must not change anything
        if (_box is not { } box
            || (box.Text ?? "") == (_value is { Ticks: > 0 } value ? DurationText.Format(value) : "")
            || !DurationText.TryParse(box.Text, out var duration)
            || duration == _value)
        {
            return;
        }

        _value = duration;
        ValueChanged?.Invoke(duration);
    }
}
