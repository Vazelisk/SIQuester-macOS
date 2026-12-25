using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using SIQuester.Mac.Controls;
using SIQuester.ViewModel;
using SIQuester.ViewModel.PlatformSpecific;
using System.ComponentModel;
using Strings = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Row of <see cref="InfoView" />: caption, buttons which appear under the pointer or when the row is being edited, and an editor.
/// </summary>
internal abstract class InfoRow : DockPanel, ICommitEditor
{
    private StackPanel? _buttons;
    private Border? _frame;

    /// <summary>
    /// The row is a part of a form: the caption is placed above the field and the field has a frame.
    /// </summary>
    protected bool IsForm { get; }

    /// <summary>
    /// Buttons of the row. Null until they are needed.
    /// </summary>
    internal StackPanel? Buttons => _buttons is { IsVisible: true } ? _buttons : null;

    protected InfoRow(string caption, bool isForm)
    {
        IsForm = isForm;
        Background = Avalonia.Media.Brushes.Transparent;

        var label = EditorUi.CreateLabel(isForm ? caption.TrimEnd(':') : caption);

        if (isForm)
        {
            Margin = new Thickness(0, 6, 0, 0);
            label.Margin = new Thickness(0, 0, 0, 2);
            SetDock(label, Dock.Top);
        }
        else
        {
            label.Margin = new Thickness(3, 2, 5, 2);
            label.VerticalAlignment = VerticalAlignment.Top;
        }

        Children.Add(label);
    }

    /// <summary>
    /// Adds a frame which makes the field visible while it is empty.
    /// </summary>
    protected Control Wrap(Control editor)
    {
        if (!IsForm)
        {
            return editor;
        }

        _frame = new Border { Child = editor, CornerRadius = new CornerRadius(3), MinHeight = 26 }.WithResource(Border.BackgroundProperty, "InputBackgroundBrush");
        ShowFocus(false);
        return _frame;
    }

    /// <summary>
    /// The frame of the row shows the focus of its only field: a second frame inside it is not needed.
    /// </summary>
    protected void UseFrame(TextBox box)
    {
        if (IsForm)
        {
            box.Classes.Add("framed");
            box.GotFocus += (_, _) => ShowFocus(true);
            box.LostFocus += (_, _) => ShowFocus(false);
        }
    }

    private void ShowFocus(bool isFocused)
    {
        if (_frame != null)
        {
            _frame.WithResource(Border.BorderBrushProperty, isFocused ? "AccentBrush" : "InputBorderBrush");
            (_frame.BorderThickness, _frame.Padding) = isFocused ? (new Thickness(2), default) : (new Thickness(1), new Thickness(1));
        }
    }

    /// <summary>
    /// Moves the focus to the editor if it has been just created by a command.
    /// </summary>
    public abstract void ActivateIfRequested();

    /// <inheritdoc />
    public abstract void Commit();

    /// <summary>
    /// Creates buttons available now.
    /// </summary>
    protected abstract IEnumerable<Button> CreateButtons();

    private void ShowButtons(bool isVisible)
    {
        if (!isVisible)
        {
            if (_buttons != null)
            {
                _buttons.IsVisible = false;
            }

            return;
        }

        if (_buttons == null)
        {
            _buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            SetDock(_buttons, Dock.Right);
            Children.Insert(1, _buttons);
        }

        // Available commands depend on the text
        _buttons.Children.Clear();
        _buttons.Children.AddRange(CreateButtons());
        _buttons.IsVisible = true;
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        ShowButtons(true);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ShowButtons(IsKeyboardFocusWithin);
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        ShowButtons(true);
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);

        // Buttons under the pointer stay the same: one of them can be pressed or can have an opened menu
        if (!IsPointerOver)
        {
            ShowButtons(false);
        }
    }
}
