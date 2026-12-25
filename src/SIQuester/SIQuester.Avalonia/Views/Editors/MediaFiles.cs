using Avalonia.Media.Imaging;
using SIPackages;
using SIPackages.Models;
using SIQuester.Model;
using SIQuester.ViewModel;
using SIQuester.ViewModel.Helpers;
using System.Security.Cryptography;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Helps to work with media files which are being added to a package.
/// </summary>
internal static class MediaFiles
{
    /// <summary>
    /// Gets a name of the package storage for the file, or null if the game does not support such files.
    /// </summary>
    public static string? GetStorageName(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        return Quality.FileExtensions.FirstOrDefault(item => item.Value.Contains(extension)).Key;
    }

    /// <summary>
    /// Gets a content type of the file, or null if the game does not support such files.
    /// </summary>
    public static string? GetContentType(string path) => GetStorageName(path) is { } name ? CollectionNames.TryGetContentType(name) : null;

    /// <summary>
    /// Can anything from the list be added to a question: supported files or folders with them.
    /// </summary>
    public static bool HasMedia(IEnumerable<string> paths) => paths.Any(path => GetStorageName(path) != null || Directory.Exists(path));

    /// <summary>
    /// Sorts files by name and replaces folders with the supported files they contain.
    /// </summary>
    public static IReadOnlyList<string> Collect(IEnumerable<string> paths) =>
    [
        .. paths
            .SelectMany(path => Directory.Exists(path) ? Directory.EnumerateFiles(path).Where(file => GetStorageName(file) != null) : [path])
            .OrderBy(path => Path.GetFileName(path), FileNameComparer.Instance)
            .ThenBy(path => path, FileNameComparer.Instance)
    ];

    /// <summary>
    /// Adds the file to the package. A file which is already there is not added twice.
    /// </summary>
    /// <exception cref="Exception">The file cannot be read or is refused by the quality control.</exception>
    public static MediaItemViewModel Add(MediaStorageViewModel storage, string path)
    {
        var name = MediaStorageViewModel.GetPortableName(Path.GetFileName(path));

        return storage.GetLength(name) == GetLength(path) && HasSameContent(storage.Wrap(name).Uri, path)
            ? storage.Files.First(file => file.Model.Name == name)
            : storage.AddFile(path);
    }

    /// <summary>
    /// Saves a picture which has no file: a screenshot from the clipboard, a picture dragged from a browser.
    /// </summary>
    /// <returns>Path to a temporary file.</returns>
    public static string SavePicture(Bitmap picture)
    {
        var folder = Path.Combine(Path.GetTempPath(), AppSettings.ProductName, AppSettings.MediaFolderName);
        Directory.CreateDirectory(folder);

        var path = Path.Combine(folder, $"{Guid.NewGuid()}.png");
        picture.Save(path, PngBitmapEncoderOptions.Default);
        return path;
    }

    /// <summary>
    /// Gets the length of the file. A file which does not exist is reported by the storage.
    /// </summary>
    private static long GetLength(string path) => new FileInfo(path) is { Exists: true } file ? file.Length : long.MinValue;

    private static bool HasSameContent(string firstPath, string secondPath)
    {
        using var first = File.OpenRead(firstPath);
        using var second = File.OpenRead(secondPath);
        return SHA256.HashData(first).AsSpan().SequenceEqual(SHA256.HashData(second));
    }
}
