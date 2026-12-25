using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using SIQuester.ViewModel.PlatformSpecific;
using VmResources = SIQuester.ViewModel.Properties.Resources;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Saves media files of a package to disk.
/// </summary>
internal static class MediaExporter
{
    /// <summary>
    /// Asks the user for a folder. Replaced in tests.
    /// </summary>
    internal static Func<string, string?> FolderSelector { get; set; } = title => App.Current?.PlatformManager.SelectFolder(title);

    /// <summary>
    /// Can the item be saved to disk. External links are not a part of the package.
    /// </summary>
    public static bool CanExport(ContentItemViewModel item) => ContentOperations.FindMedia(item) is MediaItemViewModel;

    /// <summary>
    /// Asks for a file or a folder and saves media of the items.
    /// </summary>
    /// <param name="items">Items of a single question.</param>
    public static void Export(IEnumerable<ContentItemViewModel> items)
    {
        var files = items.Where(CanExport).DistinctBy(item => (item.Model.Type, item.Model.Value)).ToArray();

        try
        {
            if (files.Length == 1)
            {
                ExportFile(files[0]);
            }
            else if (files.Length > 1)
            {
                ExportFiles(files);
            }
        }
        catch (Exception exc)
        {
            PlatformManager.Instance.ShowExclamationMessage($"{VmResources.ExportMediaError}: {exc.GetDescription()}");
        }
    }

    private static void ExportFile(ContentItemViewModel item)
    {
        string? path = item.Model.Value;

        if (PlatformManager.Instance.ShowSaveUI(VmResources.ExportMedia, Path.GetExtension(path).TrimStart('.'), null, ref path))
        {
            Save(item, path);
        }
    }

    private static void ExportFiles(IReadOnlyList<ContentItemViewModel> items)
    {
        if (FolderSelector(Loc.T("Папка для выгрузки медиа", "Folder for exported media")) is not { } folder)
        {
            return;
        }

        foreach (var item in items)
        {
            Save(item, GetFreePath(folder, item.Model.Value));
        }
    }

    private static void Save(ContentItemViewModel item, string path) =>
        item.Owner!.OwnerDocument!.GetCollectionByMediaType(item.Model.Type).ExportFile(item.Model.Value, path);

    /// <summary>
    /// Existing files are never overwritten without a question.
    /// </summary>
    private static string GetFreePath(string folder, string name)
    {
        // The package could be created by another program and contain names which are not suitable for files
        name = MediaStorageViewModel.GetPortableName(name);
        var path = Path.Combine(folder, name);

        for (var i = 1; File.Exists(path); i++)
        {
            path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
        }

        return path;
    }
}
