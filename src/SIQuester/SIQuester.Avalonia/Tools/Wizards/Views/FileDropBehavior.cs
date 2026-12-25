using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Accepts files and folders dropped from Finder. Packages are left to the main window.
/// </summary>
internal static class FileDropBehavior
{
    private const string PackageExtension = ".siq";
    private const string OverClass = "over";

    /// <summary>
    /// Makes the control a drop target.
    /// </summary>
    /// <param name="area">Control which is highlighted while files are over it.</param>
    /// <param name="drop">Receives local paths.</param>
    public static void Attach(Control area, Action<IReadOnlyList<string>> drop)
    {
        DragDrop.SetAllowDrop(area, true);

        area.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            var isAccepted = GetPaths(e).Length > 0;
            area.Classes.Set(OverClass, isAccepted);

            if (isAccepted)
            {
                e.DragEffects = DragDropEffects.Copy;
                e.Handled = true;
            }
        });

        area.AddHandler(DragDrop.DragLeaveEvent, (_, _) => area.Classes.Set(OverClass, false));

        area.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            area.Classes.Set(OverClass, false);
            var paths = GetPaths(e);

            if (paths.Length > 0)
            {
                e.Handled = true;

                // Posted: the drag operation must be finished before a long work or a dialog starts
                Dispatcher.UIThread.Post(() => drop(paths));
            }
        });
    }

    private static string[] GetPaths(DragEventArgs e) =>
    [
        .. (e.DataTransfer.TryGetFiles() ?? [])
            .Select(file => file.TryGetLocalPath())
            .OfType<string>()
            .Where(path => !Path.GetExtension(path).Equals(PackageExtension, StringComparison.OrdinalIgnoreCase))
    ];
}
