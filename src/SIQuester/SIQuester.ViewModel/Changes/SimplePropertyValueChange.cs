using SIQuester.ViewModel.Properties;

namespace SIQuester;

internal sealed class SimplePropertyValueChange : IChange
{
    public object Element { get; set; }

    public string PropertyName { get; set; }

    public object? Value { get; set; }

    /// <summary>
    /// Does the change replace the word which a command has written only to show a field for a new comment.
    /// </summary>
    internal bool ReplacesStubOf(SimplePropertyValueChange addition) =>
        ReferenceEquals(Element, addition.Element)
        && PropertyName == addition.PropertyName
        && addition.Value is ""
        && Value is string stub
        && stub == Resources.Comment;

    /// <summary>
    /// Has the property returned to the value which will be set by undo.
    /// </summary>
    internal bool IsUseless => Equals(Element.GetType().GetProperty(PropertyName)?.GetValue(Element), Value);

    public void Undo()
    {
        var type = Element.GetType();
        var property = type.GetProperty(PropertyName);

        var oldValue = property.GetValue(Element, null);
        property.SetValue(Element, Value, null);

        Value = oldValue;
    }

    public void Redo() => Undo();
}
