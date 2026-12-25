using Avalonia;
using Avalonia.Input;

namespace SIQuester.Mac.Helpers;

/// <summary>
/// Provides platform-dependent key modifiers: Cmd on macOS, Ctrl on other systems.
/// </summary>
public static class PlatformKeys
{
    public static KeyModifiers CommandModifier =>
        Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers
        ?? (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control);

    /// <summary>
    /// Creates a gesture with the main modifier.
    /// </summary>
    public static KeyGesture Command(Key key, KeyModifiers additional = KeyModifiers.None) => new(key, CommandModifier | additional);

    /// <summary>
    /// Is the main modifier pressed.
    /// </summary>
    public static bool IsCommand(this KeyModifiers modifiers) => (modifiers & CommandModifier) != 0;
}
