namespace SIQuester.ViewModel.PlatformSpecific;

/// <summary>
/// Defines application folders. By default everything is located next to the executable (as in the Windows version).
/// </summary>
/// <remarks>
/// macOS port: an application bundle is read-only (writing into it breaks its signature),
/// so user data must be located outside of it.
/// </remarks>
public static class AppFolders
{
    /// <summary>
    /// Folder with read-only application content (help, licenses, demo packages, question player).
    /// </summary>
    public static string ContentFolder { get; set; } = AppDomain.CurrentDomain.BaseDirectory;

    /// <summary>
    /// Folder with user data (package templates).
    /// </summary>
    public static string UserDataFolder { get; set; } = AppDomain.CurrentDomain.BaseDirectory;

    /// <summary>
    /// Folder with application logs.
    /// </summary>
    public static string LogFolder { get; set; } = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "log");
}
