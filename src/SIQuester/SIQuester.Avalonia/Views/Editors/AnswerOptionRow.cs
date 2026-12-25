using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Shows an answer option: mark of the right answer, label, content.
/// </summary>
internal sealed class AnswerOptionRow : Border
{
    private readonly AnswerOptionsEditor _editor;
    private readonly Button _rightButton;
    private readonly Button _removeButton;
    private readonly TextBlock _label = new() { FontWeight = FontWeight.Bold, MinWidth = 22, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0) };
    private bool _isRight;
    private bool _canRemove;

    public StepParameterViewModel Option { get; }

    /// <summary>
    /// Editor of the option content.
    /// </summary>
    public ContentItemsView Content { get; }

    public string? Label => _label.Text;

    /// <summary>
    /// Is the option right.
    /// </summary>
    public bool IsRight => _isRight;

    public Button RightButton => _rightButton;

    public Button RemoveButton => _removeButton;

    public AnswerOptionRow(AnswerOptionsEditor editor, StepParameterViewModel option)
    {
        _editor = editor;
        Option = option;

        CornerRadius = new CornerRadius(3);
        Padding = new Thickness(2, 1);
        Background = Brushes.Transparent;

        _label.WithResource(TextBlock.ForegroundProperty, "WindowForegroundBrush");
        _label.Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
        _label.WithToolTip(Loc.T("Перетащите, чтобы изменить порядок", "Drag to change the order"));

        _rightButton = EditorUi.CreateButton("app_answer", Strings.MakeRight, () => _editor.MakeRight(Option), 14);
        _removeButton = EditorUi.CreateButton("app_delete", Loc.T("Удалить вариант ответа", "Remove the option"), () => _editor.Remove(Option), 9);
        _removeButton.Opacity = 0;
        _removeButton.Margin = new Thickness(6, 0);

        Content = new ContentItemsView { DataContext = option.ContentValue, ImageSize = 110, Placeholder = Loc.T("Вариант ответа", "Answer option") };
        Content.EnterPressed += () => _editor.GoToNext(Option);
        Content.EmptyOptionRemoved += () => _editor.RemoveEmpty(Option);
        Content.AddHandler(TextBox.PastingFromClipboardEvent, OnPasting, RoutingStrategies.Bubble);

        Child = new Line(new StackPanel { Orientation = Orientation.Horizontal, Children = { _rightButton, _label } }, Content, _removeButton);
    }

    /// <summary>
    /// Line with a label, a content and a button right after it.
    /// </summary>
    private sealed class Line : FieldPanel
    {
        public Line(Control label, Control content, Button button)
        {
            IsColumn = false;
            HasCloseButton = true;
            SetContent(label, content, button);
        }
    }

    /// <summary>
    /// Updates the state of the option.
    /// </summary>
    public void Show(string label, bool isRight, bool canRemove)
    {
        _label.Text = label;
        _canRemove = canRemove;

        if (isRight != _isRight || _rightButton.Tag == null)
        {
            _isRight = isRight;
            _rightButton.Tag = isRight;
            _rightButton.IsHitTestVisible = !isRight;
            _rightButton.Content = EditorUi.CreateIcon("app_answer", 14, isRight ? "SuccessBrush" : "IconBrush");
            _rightButton.WithToolTip(isRight ? ViewModel.Properties.Resources.RightAnswer : Strings.MakeRight);

            if (isRight)
            {
                this.WithResource(BackgroundProperty, "RightAnswerBrush");
            }
            else
            {
                this.ClearBrush(BackgroundProperty);
            }
        }

        UpdateButtons();
    }

    /// <summary>
    /// Buttons are visible under the pointer or when the option is being edited. The mark of the right option is always visible.
    /// </summary>
    private void UpdateButtons()
    {
        var isActive = IsPointerOver || IsKeyboardFocusWithin;

        _rightButton.Opacity = _isRight ? 1 : isActive ? 0.6 : 0;
        _removeButton.Opacity = isActive && _canRemove ? 1 : 0;
        _removeButton.IsHitTestVisible = _canRemove;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        UpdateButtons();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        UpdateButtons();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsKeyboardFocusWithinProperty)
        {
            UpdateButtons();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _editor.StartDrag(this, _label.Text ?? "", e);
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (!e.Handled && e.Key is Key.Up or Key.Down && e.KeyModifiers == KeyModifiers.Alt)
        {
            EditorUi.Execute(() => _editor.Shift(Option, e.Key == Key.Down));
            e.Handled = true;
        }
    }

    /// <summary>
    /// Several copied lines are pasted as several options.
    /// </summary>
    private async void OnPasting(object? sender, RoutedEventArgs e)
    {
        if (e.Source is not TextBox box || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        // The event is synchronous, so the default processing is always cancelled
        e.Handled = true;

        try
        {
            var text = await clipboard.TryGetTextAsync() ?? "";
            var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (lines.Length > 1)
            {
                EditorUi.Execute(() => _editor.PasteLines(Option, lines));
            }
            else
            {
                box.SelectedText = lines.FirstOrDefault() ?? "";
            }
        }
        catch (Exception exc)
        {
            MainViewModel.ShowError(exc);
        }
    }
}
