using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Views.Editors;
using SIQuester.Mac.Views.Flat;
using SIQuester.Mac.Views.Tree;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views;

/// <summary>
/// Processes files dropped from Finder on the document when nothing under the pointer accepts them itself.
/// </summary>
/// <remarks>
/// Rows of the tree, tiles and lists of content have their own targets. This one is used by other editors of a question or a theme.
/// Text files are imported, packages are opened by the main window.
/// </remarks>
internal static class DocumentFileDrop
{
    /// <summary>
    /// Gets paths of dragged files and folders. The list is empty when there are packages among them.
    /// </summary>
    public static IReadOnlyList<string> GetFiles(DragEventArgs e)
    {
        string[] files = [.. (e.DataTransfer.TryGetFiles() ?? []).Select(file => file.TryGetLocalPath()).OfType<string>()];
        return files.Any(file => HasExtension(file, ".siq")) ? [] : files;
    }

    /// <summary>
    /// Gets an action which processes the files or null if they cannot be dropped here.
    /// </summary>
    public static Action? GetTarget(DragEventArgs e)
    {
        var source = e.Source as Visual;

        // Gaps between fields of the edit panel belong to its node too
        var node = source.FindAncestor<Control>(control => EditScope.GetNode(control) != null) is { } control
            ? EditScope.GetNode(control)
            : source.FindAncestor<NodeEditPanel>()?.Node;

        return GetTarget(GetFiles(e), node);
    }

    /// <inheritdoc cref="GetTarget(DragEventArgs)" />
    /// <param name="files">Dropped files.</param>
    /// <param name="node">Node under the pointer.</param>
    internal static Action? GetTarget(IReadOnlyList<string> files, IItemViewModel? node)
    {
        if (files.Count == 0)
        {
            return null;
        }

        if (files.All(file => HasExtension(file, ".txt")))
        {
            return () => EditorUi.Execute(() =>
            {
                foreach (var file in files)
                {
                    App.Current?.MainViewModel.ImportTxt.Execute(file);
                }
            });
        }

        var canContainMedia = node is ThemeViewModel || (node is QuestionViewModel question && NodeCommands.GetBody(question) != null);
        return canContainMedia && MediaFiles.HasMedia(files) ? () => EditorUi.Execute(() => ContentCommands.Import(files, node!)) : null;
    }

    private static bool HasExtension(string file, string extension) => Path.GetExtension(file).Equals(extension, StringComparison.OrdinalIgnoreCase);
}
