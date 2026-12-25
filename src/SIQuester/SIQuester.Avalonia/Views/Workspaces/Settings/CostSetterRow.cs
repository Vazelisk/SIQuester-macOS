using SIQuester.Model;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Workspaces.Settings;

/// <summary>
/// Edits a rule of the "Set prices" command. The model itself does not report about its changes.
/// </summary>
public sealed class CostSetterRow(CostSetter model) : ModelViewBase
{
    /// <summary>
    /// Number of prices shown as an example.
    /// </summary>
    private const int ExampleLength = 5;

    public CostSetter Model { get; } = model;

    public int BaseValue
    {
        get => Model.BaseValue;
        set
        {
            if (Model.BaseValue != value)
            {
                Model.BaseValue = value;
                OnPropertyChanged();
                OnChanged();
            }
        }
    }

    public int Increment
    {
        get => Model.Increment;
        set
        {
            if (Model.Increment != value)
            {
                Model.Increment = value;
                OnPropertyChanged();
                OnChanged();
            }
        }
    }

    /// <summary>
    /// Prices of a theme set by this rule.
    /// </summary>
    public string Example => string.Join(", ", Enumerable.Range(0, ExampleLength).Select(index => (long)Model.BaseValue + (long)Model.Increment * index));

    private void OnChanged()
    {
        OnPropertyChanged(nameof(Example));
        AppSettings.Default.HasChanges = true;
    }
}
