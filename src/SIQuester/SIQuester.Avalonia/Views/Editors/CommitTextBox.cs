using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SIQuester.Mac.Controls;
using System.ComponentModel;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Text field which writes the typed text when it loses the focus and before any command is executed.
/// </summary>
internal sealed class CommitTextBox : TextBox, ICommitEditor
{
    private INotifyPropertyChanged? _source;
    private string? _propertyName;
    private Func<string?>? _read;
    private Action<string>? _write;

    /// <summary>
    /// Last known value of the source.
    /// </summary>
    private string _value = "";

    protected override Type StyleKeyOverride => typeof(TextBox);

    /// <summary>
    /// Enter finishes editing. Used by single-line fields.
    /// </summary>
    public bool CommitOnEnter { get; init; }

    /// <summary>
    /// Creates a field.
    /// </summary>
    /// <param name="isInline">The field looks like a usual text until it gets the focus.</param>
    public CommitTextBox(bool isInline = true)
    {
        if (isInline)
        {
            Classes.Add("inline");
        }

        TextWrapping = TextWrapping.Wrap;

        // The document history is used instead
        IsUndoEnabled = false;
    }

    /// <summary>
    /// Connects the field to a property. The typed text is written to the previous source first.
    /// </summary>
    /// <param name="source">Object which owns the property.</param>
    /// <param name="propertyName">Property name.</param>
    /// <param name="read">Gets the property value.</param>
    /// <param name="write">Sets the property value. Called only when the text has been changed by the user.</param>
    public void Connect(INotifyPropertyChanged source, string propertyName, Func<string?> read, Action<string> write)
    {
        Commit();
        Unsubscribe();

        (_source, _propertyName, _read, _write) = (source, propertyName, read, write);

        if (TopLevel.GetTopLevel(this) != null)
        {
            source.PropertyChanged += Source_PropertyChanged;
        }

        _value = read() ?? "";
        Text = _value;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        if (_source != null)
        {
            Unsubscribe();
            _source.PropertyChanged += Source_PropertyChanged;
            Refresh();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // The editor can disappear together with its question while the text is being typed
        Commit();
        Unsubscribe();
        base.OnDetachedFromVisualTree(e);
    }

    private void Unsubscribe()
    {
        if (_source != null)
        {
            _source.PropertyChanged -= Source_PropertyChanged;
        }
    }

    private void Source_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == _propertyName)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        var value = _read?.Invoke() ?? "";

        if (value != _value)
        {
            _value = value;
            Text = value;
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        Commit();
        base.OnLostFocus(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (CommitOnEnter && e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None })
        {
            Commit();
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    /// <inheritdoc />
    public void Commit()
    {
        var text = Text ?? "";

        if (_write == null || text == _value)
        {
            return;
        }

        _value = text;
        _write(text);

        // The source could refuse or change the value
        Refresh();
    }
}
