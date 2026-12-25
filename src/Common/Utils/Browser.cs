using System.Diagnostics;

namespace Utils;

/// <summary>
/// Provides helper method for opening links in browser.
/// </summary>
public static class Browser
{
    /// <summary>
    /// Opens link, file or folder. It can be replaced in tests: they must not start other programs.
    /// </summary>
    public static Action<string> Opener { get; set; } = OpenWithSystem;

    /// <summary>
    /// Opens link, file or folder with the default system application.
    /// </summary>
    /// <param name="uri">Link to open.</param>
    public static void Open(string uri) => Opener(uri);

    private static void OpenWithSystem(string uri)
    {
        // macOS port: "cmd /c start" exists only on Windows
        if (OperatingSystem.IsMacOS())
        {
            using var process = Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { uri }, UseShellExecute = false });
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            using var process = Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { uri }, UseShellExecute = false });
            return;
        }

        Process.Start(new ProcessStartInfo("cmd", $"/c start {uri.Replace("&", "^&")}") { CreateNoWindow = true });
    }
}
