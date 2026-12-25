using Avalonia.Controls;
using Avalonia.Threading;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Moves the focus to elements which have been just created by commands.
/// </summary>
/// <remarks>
/// A command stores the created object in <see cref="QDocument.ActivatedObject" />.
/// The editor of this object takes the focus as soon as it is shown.
/// </remarks>
internal static class EditorActivation
{
    /// <summary>
    /// Checks whether editing of the object has been requested. Every request is fulfilled once.
    /// </summary>
    public static bool Take(object data)
    {
        if (!ReferenceEquals(QDocument.ActivatedObject, data))
        {
            return false;
        }

        QDocument.ActivatedObject = null;
        return true;
    }

    /// <summary>
    /// Focuses the control after the layout is updated.
    /// </summary>
    public static void Focus(Control control) => Dispatcher.UIThread.Post(() => control.Focus(), DispatcherPriority.Loaded);
}
