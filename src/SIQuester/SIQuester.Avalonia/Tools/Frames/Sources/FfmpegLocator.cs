namespace SIQuester.Mac.Tools.Frames.Sources;

/// <summary>
/// Finds the ffmpeg program: it reads formats which are not supported by the system.
/// </summary>
internal static class FfmpegLocator
{
    /// <summary>
    /// Command which installs the program on a Mac with Homebrew.
    /// </summary>
    public const string InstallCommand = "brew install ffmpeg";

    /// <summary>
    /// Folders of package managers. A program started from Finder does not get them in the PATH variable.
    /// </summary>
    private static readonly string[] KnownFolders = ["/opt/homebrew/bin", "/usr/local/bin", "/opt/local/bin"];

    private static string FileName => OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";

    /// <summary>
    /// Finds the program.
    /// </summary>
    /// <param name="selectedPath">Path selected by the user: the program or its folder.</param>
    /// <param name="pathVariable">Value of the PATH variable. By default, the real one is used.</param>
    /// <param name="exists">Checks if a file exists. By default, the file system is used.</param>
    /// <returns>Path to the program or null.</returns>
    public static string? Find(string? selectedPath, string? pathVariable = null, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;

        if (FindSelected(selectedPath, exists) is { } selected)
        {
            return selected;
        }

        var folders = (pathVariable ?? Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return folders.Where(Path.IsPathFullyQualified).Concat(KnownFolders).Select(folder => Path.Combine(folder, FileName)).FirstOrDefault(exists);
    }

    /// <summary>
    /// Finds the program selected by the user.
    /// </summary>
    /// <param name="path">The program itself or its folder.</param>
    /// <param name="exists">Checks if a file exists. By default, the file system is used.</param>
    public static string? FindSelected(string? path, Func<string, bool>? exists = null) =>
        string.IsNullOrWhiteSpace(path) ? null : new[] { path, Path.Combine(path, FileName) }.FirstOrDefault(exists ?? File.Exists);
}
