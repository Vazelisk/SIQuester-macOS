using Avalonia.Platform.Storage;

namespace SIQuester.Mac.Services;

/// <summary>
/// Shows system panels which open and save files.
/// </summary>
internal static class FilePanels
{
    private static IDisposable? ShowEditMenu() => OperatingSystem.IsMacOS() ? SystemEditMenu.TryShow() : null;

    /// <summary>
    /// Asks for files to open.
    /// </summary>
    public static async Task<IReadOnlyList<IStorageFile>> SelectFilesAsync(this IStorageProvider provider, FilePickerOpenOptions options)
    {
        using var menu = ShowEditMenu();
        return await provider.OpenFilePickerAsync(options);
    }

    /// <summary>
    /// Asks for a folder. Null if the user has cancelled the selection.
    /// </summary>
    public static async Task<string?> SelectFolderAsync(this IStorageProvider provider, string title)
    {
        using var menu = ShowEditMenu();
        var folders = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    /// <summary>
    /// Asks for a place and a name of a new file. Null if the user has cancelled saving.
    /// </summary>
    public static async Task<IStorageFile?> SelectNewFileAsync(this IStorageProvider provider, FilePickerSaveOptions options)
    {
        using var menu = ShowEditMenu();
        return await provider.SaveFilePickerAsync(options);
    }
}
