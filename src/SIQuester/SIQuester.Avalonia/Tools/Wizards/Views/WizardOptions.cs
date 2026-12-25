using SIQuester.ViewModel;
using System.Runtime.CompilerServices;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Base class of view models with options of a wizard.
/// </summary>
internal abstract class WizardOptions : ModelViewBase
{
    /// <summary>
    /// Raised when an option has been changed and the preview must be updated.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Sets a property which does not affect the result.
    /// </summary>
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>
    /// Sets an option and asks to update the preview.
    /// </summary>
    protected bool SetOption<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (!Set(ref field, value, propertyName))
        {
            return false;
        }

        OnChanged();
        return true;
    }

    protected void OnChanged() => Changed?.Invoke();
}
