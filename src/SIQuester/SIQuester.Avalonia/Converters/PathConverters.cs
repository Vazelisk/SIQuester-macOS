using Avalonia.Data.Converters;

namespace SIQuester.Mac.Converters;

/// <summary>
/// Provides converters for file paths.
/// </summary>
public static class PathConverters
{
    /// <summary>
    /// Path to file name.
    /// </summary>
    public static IValueConverter FileName { get; } = new FuncValueConverter<string?, string?>(static path => Path.GetFileName(path));

    /// <summary>
    /// Path to folder name. The user folder is shown as "~".
    /// </summary>
    public static IValueConverter Directory { get; } = new FuncValueConverter<string?, string?>(static path =>
    {
        var folder = Path.GetDirectoryName(path);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        return folder != null && home.Length > 0 && folder.StartsWith(home, StringComparison.Ordinal) ? "~" + folder[home.Length..] : folder;
    });
}
