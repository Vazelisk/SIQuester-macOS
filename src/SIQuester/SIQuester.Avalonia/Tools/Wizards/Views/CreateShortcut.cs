using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Cmd+Enter finishes the wizard from any field.
/// </summary>
internal static class CreateShortcut
{
    /// <param name="page">Page of the wizard. Its data context is a <see cref="WizardViewModel" />.</param>
    public static void Attach(Control page) => page.AddHandler(
        InputElement.KeyDownEvent,
        (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers.IsCommand() && page.DataContext is WizardViewModel viewModel)
            {
                e.Handled = true;
                EditCommands.Flush(); // The text being typed must be taken into account
                viewModel.Create.Execute(null);
            }
        },
        RoutingStrategies.Tunnel); // Fields with several lines process Enter themselves
}
