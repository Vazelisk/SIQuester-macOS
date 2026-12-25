using Avalonia.Controls;
using Avalonia.Input;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Spelling;
using Resources = SIQuester.Properties.Resources;

namespace SIQuester.Mac.Views.Spelling;

/// <summary>
/// Context menu of a text field: corrections of an unknown word and usual commands.
/// </summary>
/// <remarks>
/// The standard menu is shared by all fields of the application. It remembers the last field even when it is closed, so the whole page of this field stays in memory.
/// That is why every field gets its own menu, which exists only while it is opened.
/// </remarks>
internal sealed class FieldMenu : MenuFlyout
{
    private readonly TextBox _box;

    /// <summary>
    /// Creates a menu.
    /// </summary>
    /// <param name="box">Field.</param>
    /// <param name="mistake">Unknown word for which the menu is opened.</param>
    /// <param name="service">Dictionaries.</param>
    public FieldMenu(TextBox box, SpellingMistake? mistake, SpellingService? service)
    {
        _box = box;

        if (mistake is { } word && service != null)
        {
            var source = box.Text![word.Start..word.End];

            foreach (var item in SpellingMenu.CreateItems(word.Word, word.Language, service, correction => Replace(word, source, correction)))
            {
                Items.Add(item);
            }

            Items.Add(new Separator());
        }

        Items.Add(CreateCommand(Resources.Cut, TextBox.CutGesture, box.CanCut, box.Cut));
        Items.Add(CreateCommand(Resources.Copy, TextBox.CopyGesture, box.CanCopy, box.Copy));
        Items.Add(CreateCommand(Resources.Paste, TextBox.PasteGesture, box.CanPaste, box.Paste));
    }

    private static MenuItem CreateCommand(string header, KeyGesture? gesture, bool isEnabled, Action execute)
    {
        var item = new MenuItem { Header = header, InputGesture = gesture, IsEnabled = isEnabled };
        item.Click += (_, _) => execute();
        return item;
    }

    protected override void OnClosed()
    {
        base.OnClosed();

        if (_box.ContextFlyout == this)
        {
            _box.ClearValue(Control.ContextFlyoutProperty);
        }
    }

    /// <summary>
    /// Replaces the word. The typed text has been already written when the menu took the focus, so the correction is a separate step of the history.
    /// </summary>
    private void Replace(SpellingMistake mistake, string source, string correction)
    {
        // The document could change the text when it was written
        if (_box.Text is not { } text || mistake.End > text.Length || text[mistake.Start..mistake.End] != source)
        {
            return;
        }

        _box.Focus();
        _box.SelectionStart = mistake.Start;
        _box.SelectionEnd = mistake.End;
        _box.SelectedText = correction;
        EditCommands.Flush();
    }
}
