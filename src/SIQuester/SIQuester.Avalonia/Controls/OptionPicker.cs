using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel.PlatformSpecific;

namespace SIQuester.Mac.Controls;

/// <summary>
/// Describes an option.
/// </summary>
/// <param name="Key">Value stored in the package.</param>
/// <param name="Title">Value shown to the user.</param>
public sealed record OptionItem(string Key, string Title)
{
    public override string ToString() => Title;
}

/// <summary>
/// Combo box for package values that are stored as strings: question types, round types, languages, modes.
/// </summary>
/// <remarks>
/// A usual combo box loses values that are not in its list: packages can contain types and languages unknown to the editor.
/// This control shows them as is and writes to <see cref="Value" /> only when the user selects an option.
/// </remarks>
public class OptionPicker : ComboBox
{
    public static readonly StyledProperty<string?> ValueProperty =
        AvaloniaProperty.Register<OptionPicker, string?>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<IEnumerable<KeyValuePair<string, string>>?> OptionsProperty =
        AvaloniaProperty.Register<OptionPicker, IEnumerable<KeyValuePair<string, string>>?>(nameof(Options));

    private bool _isUpdating;

    /// <summary>
    /// Option which allows to enter a value absent in the list.
    /// </summary>
    private OptionItem? _ownOption;

    protected override Type StyleKeyOverride => typeof(ComboBox);

    /// <summary>
    /// Selected key.
    /// </summary>
    public string? Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>
    /// Available options: key and title.
    /// </summary>
    public IEnumerable<KeyValuePair<string, string>>? Options
    {
        get => GetValue(OptionsProperty);
        set => SetValue(OptionsProperty, value);
    }

    /// <summary>
    /// Question which is asked when the user wants to enter an own value. Without it only values of the list can be selected.
    /// </summary>
    public string? OwnValueTitle
    {
        get;
        set
        {
            field = value;
            _ownOption = string.IsNullOrEmpty(value) ? null : new OptionItem("", Loc.T("Другой…", "Other…"));
            UpdateItems();
        }
    }

    public OptionPicker()
    {
        ItemTemplate = new FuncDataTemplate<OptionItem>((item, _) => new TextBlock { Text = item?.Title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        SelectionChanged += OnSelectionChanged;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ValueProperty || change.Property == OptionsProperty)
        {
            UpdateItems();
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        // The wheel scrolls the document: a focused list must not change the package under the pointer unnoticed
        if (IsDropDownOpen)
        {
            base.OnPointerWheelChanged(e);
        }
    }

    private void UpdateItems()
    {
        if (_isUpdating)
        {
            return;
        }

        _isUpdating = true;

        try
        {
            var value = Value;
            var items = (Options ?? []).Select(option => new OptionItem(option.Key, option.Value)).ToList();
            var selected = items.FirstOrDefault(item => item.Key == value);

            if (selected == null && !string.IsNullOrEmpty(value))
            {
                selected = new OptionItem(value, value);
                items.Add(selected);
            }

            if (_ownOption != null)
            {
                items.Add(_ownOption);
            }

            ItemsSource = items;
            SelectedItem = selected;
        }
        finally
        {
            _isUpdating = false;
        }
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdating || SelectedItem is not OptionItem item)
        {
            return;
        }

        if (item == _ownOption)
        {
            var isChosen = IsDropDownOpen; // Arrow keys change the value of a closed list, but they must not open a window

            Dispatcher.UIThread.Post(() =>
            {
                UpdateItems(); // The current value is still selected

                if (isChosen)
                {
                    AskOwnValue();
                }
            });

            return;
        }

        if (item.Key == Value)
        {
            return;
        }

        SetCurrentValue(ValueProperty, item.Key);
    }

    private void AskOwnValue()
    {
        if (OwnValueTitle != null && PlatformManager.Instance.AskText(OwnValueTitle)?.Trim() is { Length: > 0 } value)
        {
            SetCurrentValue(ValueProperty, value);
        }
    }
}
