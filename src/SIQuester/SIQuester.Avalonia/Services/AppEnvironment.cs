using SIQuester.ViewModel.PlatformSpecific;
using System.Text;

namespace SIQuester.Mac.Services;

/// <summary>
/// Prepares application folders. An application bundle is read-only, so everything the editor writes goes to the user library.
/// </summary>
internal static class AppEnvironment
{
    /// <summary>
    /// Environment variable that overrides the user data folder (used by tests and for portable setups).
    /// </summary>
    public const string DataFolderVariable = "SIQUESTER_DATA_DIR";

    private const string ProductFolderName = "SIQuester";

    /// <summary>
    /// Folder with user data: settings, templates, auto-saved documents.
    /// </summary>
    public static string DataFolder { get; private set; } = "";

    /// <summary>
    /// Folder with application logs.
    /// </summary>
    public static string LogFolder { get; private set; } = "";

    /// <summary>
    /// Folder with read-only content shipped with the application.
    /// </summary>
    public static string ContentFolder { get; private set; } = AppContext.BaseDirectory;

    /// <summary>
    /// Initializes folders. Can be called more than once.
    /// </summary>
    public static void Initialize()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        ContentFolder = GetContentFolder();
        (DataFolder, LogFolder) = GetUserFolders();

        var tempFolder = Path.Combine(DataFolder, "Temp");

        Directory.CreateDirectory(DataFolder);
        Directory.CreateDirectory(LogFolder);
        Directory.CreateDirectory(tempFolder);

        // Shared code keeps auto-saved documents and unpacked media in the system temporary folder.
        // macOS cleans that folder up, so a crash recovery could be lost: the folder is moved to the user library.
        foreach (var variable in OperatingSystem.IsWindows() ? new[] { "TMP", "TEMP" } : ["TMPDIR"])
        {
            Environment.SetEnvironmentVariable(variable, tempFolder);
        }

        AppFolders.ContentFolder = ContentFolder;
        AppFolders.UserDataFolder = DataFolder;
        AppFolders.LogFolder = LogFolder;
    }

    private static string GetContentFolder()
    {
        var baseFolder = AppContext.BaseDirectory;

        // SIQuester.app/Contents/MacOS/SIQuester -> SIQuester.app/Contents/Resources
        var resourcesFolder = Path.GetFullPath(Path.Combine(baseFolder, "..", "Resources"));
        return File.Exists(Path.Combine(resourcesFolder, "appsettings.json")) ? resourcesFolder : baseFolder;
    }

    private static (string data, string logs) GetUserFolders()
    {
        var customFolder = Environment.GetEnvironmentVariable(DataFolderVariable);

        if (!string.IsNullOrWhiteSpace(customFolder))
        {
            var folder = Path.GetFullPath(customFolder);
            return (folder, Path.Combine(folder, "Logs"));
        }

        if (OperatingSystem.IsMacOS())
        {
            var library = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library");
            return (Path.Combine(library, "Application Support", ProductFolderName), Path.Combine(library, "Logs", ProductFolderName));
        }

        // Development runs. The folder differs from the one of the original Windows application
        var localData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SIQuester.Avalonia");
        return (localData, Path.Combine(localData, "Logs"));
    }
}
