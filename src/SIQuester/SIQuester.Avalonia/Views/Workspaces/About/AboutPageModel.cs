using Avalonia;
using SIQuester.Mac.Helpers;
using SIQuester.ViewModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Views.Workspaces.About;

/// <summary>
/// Licence of a library or a work used in the application.
/// </summary>
/// <param name="Title">Library name.</param>
/// <param name="Text">Licence text.</param>
public sealed record LicenseItem(string Title, string Text);

/// <summary>
/// Library without its own licence file in the application folder.
/// </summary>
/// <param name="Name">Library name.</param>
/// <param name="License">Licence name.</param>
/// <param name="Address">Project address.</param>
public sealed record ComponentItem(string Name, string License, string Address);

/// <summary>
/// Prepares information about the application.
/// </summary>
public sealed partial class AboutPageModel : ModelViewBase
{
    /// <summary>
    /// Repository of the original editor.
    /// </summary>
    public const string RepositoryAddress = "https://github.com/VladimirKhil/SI";

    /// <summary>
    /// Repository of this application.
    /// </summary>
    public const string AppAddress = "https://github.com/Vazelisk/SIQuester-macOS";

    /// <summary>
    /// Page of the original editor.
    /// </summary>
    public const string SiteAddress = "https://vladimirkhil.com/si/siquester";

    private const string ApplicationLicenseTitle = "SIQuester";

    /// <summary>
    /// Libraries of the Windows version. Their licences are stored in the shared folder, but the libraries are not used here.
    /// </summary>
    private static readonly string[] UnusedLibraries = ["MahApps.Metro", "WindowsAPICodePack", "Ben.Demystifier"];

    internal AboutPageModel(AboutViewModel source)
    {
        Source = source;

        Licenses =
        [
            .. source.Licenses
                .Select(license => new LicenseItem(GetTitle(license.Key), license.Value.Trim()))
                .Where(license => !UnusedLibraries.Contains(license.Title))
                .OrderByDescending(license => license.Title == ApplicationLicenseTitle)
                .ThenBy(license => license.Title, StringComparer.OrdinalIgnoreCase)
        ];
    }

    /// <summary>
    /// View model of the original page.
    /// </summary>
    public AboutViewModel Source { get; }

    /// <summary>
    /// Version of this application.
    /// </summary>
    public string Version { get; } = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    public string VersionText => $"{SIQuester.Properties.Resources.Version} {Version}";

    public string Origin => string.Format(
        Loc.T(
            "Неофициальная версия редактора пакетов SIGame для macOS. Сделана на основе SIQuester {0}, автор которого — Владимир Хиль (© 2005–2026)",
            "Unofficial macOS version of the SIGame package editor. It is based on SIQuester {0} by Vladimir Khil (© 2005–2026)"),
        Source.Version);

    public IReadOnlyList<LicenseItem> Licenses { get; }

    public bool HasLicenses => Licenses.Count > 0;

    /// <summary>
    /// Libraries which are not mentioned in <see cref="Licenses" />.
    /// </summary>
    public IReadOnlyList<ComponentItem> Components { get; } =
    [
        new("Ensure.That", "MIT", "https://github.com/danielwertheim/Ensure.That"),
        new("MicroCom", "MIT", "https://github.com/kekekeks/MicroCom"),
        new("Microsoft.CodeAnalysis", "MIT", "https://github.com/dotnet/roslyn"),
        new("Tmds.DBus", "MIT", "https://github.com/tmds/Tmds.DBus"),
    ];

    /// <summary>
    /// Versions of the system and of the main libraries: they are useful in error reports.
    /// </summary>
    public string SystemInfo { get; } = string.Join(", ",
        GetSystemName(),
        RuntimeInformation.ProcessArchitecture,
        RuntimeInformation.FrameworkDescription,
        $"Avalonia {typeof(Application).Assembly.GetName().Version?.ToString(3)}");

    /// <summary>
    /// Text for an error report.
    /// </summary>
    public string Report => $"SIQuester for macOS {Version} (SIQuester {Source.Version}), {SystemInfo}";

    private static string GetSystemName() =>
        OperatingSystem.IsMacOS() ? $"macOS {Environment.OSVersion.Version.ToString(2)}" : RuntimeInformation.OSDescription.Trim();

    /// <summary>
    /// Gets the library name from the name of its licence file: "Polly.LICENSE.txt".
    /// </summary>
    private static string GetTitle(string fileName) => LicenseSuffix().Replace(fileName, "");

    [GeneratedRegex(@"\.license\+?(\.txt|\.md)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LicenseSuffix();
}
