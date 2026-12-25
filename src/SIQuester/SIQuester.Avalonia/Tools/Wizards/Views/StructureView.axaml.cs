using Avalonia.Controls;
using Avalonia.Input;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Edits options of rounds, themes and prices.
/// </summary>
internal sealed partial class StructureView : UserControl
{
    /// <summary>
    /// Name of the source which can contain rounds and themes. It continues the phrase "Take rounds from".
    /// </summary>
    public string Source
    {
        set
        {
            useSourceRounds.Content = $"{Loc.T("Взять раунды из", "Take rounds from")} {value}";
            useSourceThemes.Content = $"{Loc.T("Взять темы из", "Take themes from")} {value}";
        }
    }

    public StructureView()
    {
        InitializeComponent();

        // The list of numbers is read when it is typed completely
        themesPerRound.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
            {
                EditCommands.Flush();
                e.Handled = true;
            }
        };
    }
}
