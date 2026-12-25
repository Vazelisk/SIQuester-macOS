using Avalonia.Controls;
using SIQuester.Mac.Views;
using System.Windows.Input;

namespace SIQuester.Mac.Helpers;

/// <summary>
/// Executes document commands from toolbars and menus.
/// </summary>
public static class EditCommands
{
    /// <summary>
    /// Writes the text being typed to the package. Must be called before any command that reads or changes the package.
    /// </summary>
    public static void Flush() => App.Current?.MainWindow?.FlushEditing();

    /// <summary>
    /// Writes the text being typed and executes the command.
    /// </summary>
    public static void Execute(ICommand? command, object? parameter = null)
    {
        Flush();

        if (command?.CanExecute(parameter) == true)
        {
            command.Execute(parameter);
        }
    }

    /// <summary>
    /// Main window of the application.
    /// </summary>
    internal static Window? MainWindow => App.Current?.MainWindow;
}
