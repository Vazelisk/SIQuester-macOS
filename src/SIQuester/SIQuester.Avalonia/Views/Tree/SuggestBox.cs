using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Threading;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Text field with suggestions. Any text can be entered. It is written when the field loses the focus, Enter is pressed or a suggestion is selected.
/// </summary>
public sealed class SuggestBox : AutoCompleteBox, ICommitEditor
{
    public static readonly StyledProperty<string?> ValueProperty =
        AvaloniaProperty.Register<SuggestBox, string?>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    private bool _isUpdating;
    private bool _isEdited;

    /// <summary>
    /// The user has asked for the list, but it is still being loaded.
    /// </summary>
    private bool _isListRequested;

    protected override Type StyleKeyOverride => typeof(AutoCompleteBox);

    /// <summary>
    /// Written text.
    /// </summary>
    public string? Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public SuggestBox()
    {
        MinimumPrefixLength = 0; // The Down key shows the whole list
        FilterMode = AutoCompleteFilterMode.Contains;
        IsTextCompletionEnabled = false;
        InnerRightContent = EditorUi.CreateButton("mac_chevron", Loc.T("Показать список (нужен интернет)", "Show the list (requires the internet)"), ToggleList, 8);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        // A list which is wider than the field would be centred under it and would cover the captions at the left
        if (e.NameScope.Find<Popup>("PART_Popup") is { } popup)
        {
            popup.Placement = PlacementMode.BottomEdgeAlignedLeft;
        }
    }

    private void ToggleList()
    {
        if (IsDropDownOpen)
        {
            IsDropDownOpen = false;
            return;
        }

        Focus(); // The list can be loaded at this moment
        _isListRequested = true;
        ShowList();
    }

    /// <summary>
    /// Shows all suggestions, not only those which contain the text of the field.
    /// </summary>
    private void ShowList()
    {
        if (_isListRequested && ItemsSource?.Cast<object>().Any() == true)
        {
            _isListRequested = false;
            FilterMode = AutoCompleteFilterMode.None;
            IsDropDownOpen = true;
        }
    }

    protected override void OnDropDownClosed(EventArgs e)
    {
        base.OnDropDownClosed(e);
        FilterMode = AutoCompleteFilterMode.Contains;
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
        else if (change.Property == ItemsSourceProperty)
        {
            Dispatcher.UIThread.Post(ShowList); // The control itself processes new items after this method
        }
    }

    private void ShowValue()
    {
        _isUpdating = true;

        try
        {
            Text = Value ?? "";
            _isEdited = false;
        }
        finally
        {
            _isUpdating = false;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var isOpened = IsDropDownOpen;
        base.OnKeyDown(e);

        if (e.Key == Key.Enter)
        {
            Commit();
        }
        else if (e.Key == Key.Escape && !isOpened)
        {
            ShowValue();
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _isListRequested = false;
        Commit();
    }

    /// <inheritdoc />
    public void Commit()
    {
        if (!_isEdited)
        {
            return;
        }

        _isEdited = false;
        SetCurrentValue(ValueProperty, Text ?? "");
    }
}
