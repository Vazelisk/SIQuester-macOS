using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;

namespace SIQuester.Mac.Tools.Wizards.Views;

/// <summary>
/// Defines dialogs used by wizards. Separated from view models because system dialogs are not available in tests.
/// </summary>
internal interface IWizardDialogs
{
    /// <summary>
    /// Asks for a folder. Returns null if the user has cancelled the dialog.
    /// </summary>
    Task<string?> SelectFolderAsync(string title);

    /// <summary>
    /// Asks for files. Returns an empty list if the user has cancelled the dialog.
    /// </summary>
    Task<IReadOnlyList<string>> SelectFilesAsync(string title, bool allowMultiple, params IReadOnlyList<FilePickerFileType> types);

    /// <summary>
    /// Asks where to save a file. Returns null if the user has cancelled the dialog.
    /// </summary>
    string? SelectFileToSave(string title, string name, string extension, string typeName);

    /// <summary>
    /// Gets copied text.
    /// </summary>
    Task<string?> GetClipboardTextAsync();

    /// <summary>
    /// Gets paths to files and folders copied in Finder.
    /// </summary>
    Task<IReadOnlyList<string>> GetClipboardFilesAsync();
}

/// <inheritdoc />
internal sealed class WizardDialogs : IWizardDialogs
{
    /// <summary>
    /// Any file.
    /// </summary>
    public static FilePickerFileType AllFiles => new(SIQuester.Properties.Resources.AllFiles) { Patterns = ["*"], AppleUniformTypeIdentifiers = ["public.data"] };

    /// <summary>
    /// Tables in text formats.
    /// </summary>
    public static FilePickerFileType TextFilter => new(Loc.T("Таблицы и тексты", "Tables and texts"))
    {
        Patterns = ["*.csv", "*.tsv", "*.txt"],
        AppleUniformTypeIdentifiers = ["public.comma-separated-values-text", "public.tab-separated-values-text", "public.plain-text"]
    };

    /// <summary>
    /// Media files of all listed types.
    /// </summary>
    public static FilePickerFileType CreateMediaFilter(params IReadOnlyList<string> contentTypes) =>
        new(Loc.T("Медиафайлы", "Media files")) { Patterns = [.. MediaFormats.GetExtensions(contentTypes).Select(extension => $"*{extension}")] };

    private static TopLevel? Owner => App.Current?.MainWindow;

    public async Task<string?> SelectFolderAsync(string title)
    {
        if (Owner == null)
        {
            return null;
        }

        return await Owner.StorageProvider.SelectFolderAsync(title);
    }

    public async Task<IReadOnlyList<string>> SelectFilesAsync(string title, bool allowMultiple, params IReadOnlyList<FilePickerFileType> types)
    {
        if (Owner == null)
        {
            return [];
        }

        var files = await Owner.StorageProvider.SelectFilesAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = allowMultiple, FileTypeFilter = types });
        return [.. files.Select(file => file.TryGetLocalPath()).OfType<string>()];
    }

    public string? SelectFileToSave(string title, string name, string extension, string typeName)
    {
        string? path = name;
        return App.Current?.PlatformManager.ShowSaveUI(title, extension, new Dictionary<string, string> { [typeName] = extension }, ref path) == true ? path : null;
    }

    public async Task<string?> GetClipboardTextAsync() => Owner?.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null;

    public async Task<IReadOnlyList<string>> GetClipboardFilesAsync()
    {
        var files = Owner?.Clipboard is { } clipboard ? await clipboard.TryGetFilesAsync() : null;
        return [.. files?.Select(file => file.TryGetLocalPath()).OfType<string>() ?? []];
    }
}
