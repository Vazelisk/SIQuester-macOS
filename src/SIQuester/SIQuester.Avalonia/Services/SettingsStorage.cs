using SIQuester.Model;
using System.Text.Json;

namespace SIQuester.Mac.Services;

/// <summary>
/// Loads and saves user settings.
/// </summary>
internal static class SettingsStorage
{
    private const string SettingsFileName = "usersettings.json";
    private const string GptKeyFileName = "gpt.key";

    /// <summary>
    /// Fonts that exist on every Mac and support Cyrillic. "Calibri" (the default of the Windows version) is not shipped with macOS.
    /// </summary>
    internal const string DefaultFontFamily = "Inter";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private static string SettingsFile => Path.Combine(AppEnvironment.DataFolder, SettingsFileName);

    private static string GptKeyFile => Path.Combine(AppEnvironment.DataFolder, GptKeyFileName);

    /// <summary>
    /// Loads settings. At the first launch default values are created.
    /// </summary>
    /// <param name="isSystemDark">Does the user prefer dark applications.</param>
    public static AppSettings Load(bool isSystemDark = false)
    {
        var settings = LoadCore();

        if (settings == null)
        {
            settings = AppSettings.Create();
            settings.FontFamily = DefaultFontFamily;
            settings.Language = "ru-RU";
            settings.Theme = isSystemDark ? ThemeOption.DarkGray : ThemeOption.Light;
        }

        settings.HasChanges = false;
        return settings;
    }

    private static AppSettings? LoadCore()
    {
        try
        {
            if (!File.Exists(SettingsFile))
            {
                return null;
            }

            using var stream = File.OpenRead(SettingsFile);
            var settings = JsonSerializer.Deserialize<AppSettings>(stream);

            if (settings != null && File.Exists(GptKeyFile))
            {
                settings.GPTApiKey = File.ReadAllText(GptKeyFile).Trim();
            }

            return settings;
        }
        catch (Exception exc)
        {
            FileLog.Write("Error", nameof(SettingsStorage), $"Settings load error: {exc}");
            return null;
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(AppEnvironment.DataFolder);

            var tempFile = SettingsFile + ".tmp";
            File.WriteAllText(tempFile, JsonSerializer.Serialize(settings, Options));
            File.Move(tempFile, SettingsFile, true);

            SaveGptKey(settings.GPTApiKey);
            settings.HasChanges = false;
        }
        catch (Exception exc)
        {
            FileLog.Write("Error", nameof(SettingsStorage), $"Settings save error: {exc}");
        }
    }

    private static void SaveGptKey(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            File.Delete(GptKeyFile);
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(GptKeyFile, key);
            return;
        }

        // The key is readable by the current user only
        var options = new FileStreamOptions
        {
            Mode = FileMode.Create,
            Access = FileAccess.Write,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        };

        using var writer = new StreamWriter(GptKeyFile, options);
        writer.Write(key);
    }
}
