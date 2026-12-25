using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views;

/// <summary>
/// Toolbar button of the document page. Does not take the focus from editors and writes the text being typed before its command is executed.
/// </summary>
public sealed class DocumentToolButton : Button
{
    public static readonly StyledProperty<bool> IsEditingProperty =
        AvaloniaProperty.Register<DocumentToolButton, bool>(nameof(IsEditing));

    protected override Type StyleKeyOverride => typeof(Button);

    /// <summary>
    /// The command edits the document without asking the user: all its changes become a single undo step.
    /// </summary>
    public bool IsEditing
    {
        get => GetValue(IsEditingProperty);
        set => SetValue(IsEditingProperty, value);
    }

    public DocumentToolButton()
    {
        Classes.Add("tool");
        Focusable = false;
        ToolTip.SetShowOnDisabled(this, true); // There are no captions, so the user has to know what is disabled
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ToolTip.TipProperty)
        {
            // Buttons have icons only, so the tooltip is also their name for VoiceOver
            AutomationProperties.SetName(this, change.NewValue as string);
        }
    }

    protected override void OnClick()
    {
        // Several pictures of a question can be selected, but the list knows only the current one
        if (DataContext is ContentItemsViewModel content && Command is { } command && ContentItemsView.TryExecuteForSelection(content, command))
        {
            return;
        }

        if (IsEditing && this.FindAncestor<Control>(control => control.DataContext is QDocument)?.DataContext is QDocument document)
        {
            DocumentCommands.Edit(document, base.OnClick);
            return;
        }

        EditCommands.Flush();
        base.OnClick();
    }

    /// <summary>
    /// Does the same as a click. Used by the overflow menu.
    /// </summary>
    internal void Perform() => OnClick();
}
