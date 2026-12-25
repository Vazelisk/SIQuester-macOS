using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using SIQuester.Mac.Services;
using SIQuester.Model;

namespace SIQuester.Mac.Styles;

/// <summary>
/// Applies user theme and document font.
/// </summary>
public static class ThemeManager
{
    /// <summary>
    /// "Dark gray" theme of the original editor: a softer variant of the dark theme.
    /// </summary>
    public static ThemeVariant DarkGray { get; } = new("DarkGray", ThemeVariant.Dark);

    public const string DocumentFontFamilyKey = "DocumentFontFamily";
    public const string DocumentFontSizeKey = "DocumentFontSize";

    internal static void Apply(Application application, AppSettings settings)
    {
        application.RequestedThemeVariant = settings.Theme switch
        {
            ThemeOption.Dark => ThemeVariant.Dark,
            ThemeOption.DarkGray => DarkGray,
            _ => ThemeVariant.Light
        };

        application.Resources[DocumentFontFamilyKey] = GetFontFamily(settings.FontFamily);
        application.Resources[DocumentFontSizeKey] = (double)Math.Clamp(settings.FontSize, 8, 48);
    }

    private static FontFamily GetFontFamily(string name)
    {
        const string embeddedFont = "fonts:Inter#Inter";

        return string.IsNullOrWhiteSpace(name) || name == SettingsStorage.DefaultFontFamily
            ? new FontFamily(embeddedFont)
            : new FontFamily($"{name}, {embeddedFont}");
    }
}
