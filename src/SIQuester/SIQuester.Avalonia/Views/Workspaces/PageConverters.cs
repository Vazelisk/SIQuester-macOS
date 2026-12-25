using Avalonia.Data;
using Avalonia.Data.Converters;
using System.Globalization;

namespace SIQuester.Mac.Views.Workspaces;

/// <summary>
/// Converters used by the pages opened in tabs.
/// </summary>
public static class PageConverters
{
    /// <summary>
    /// Enumeration value to its name and back. Used with <see cref="Controls.OptionPicker" />.
    /// </summary>
    public static IValueConverter EnumName { get; } = new EnumNameConverter();

    /// <summary>
    /// Prevents null from being written to string properties and removes spaces around the text: keys and paths are often pasted with them.
    /// </summary>
    public static IValueConverter TrimmedText { get; } = new TrimmedTextConverter();

    private sealed class EnumNameConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value?.ToString();

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is string name && Enum.TryParse(targetType, name, out var result) ? result : BindingOperations.DoNothing;
    }

    private sealed class TrimmedTextConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value?.ToString()?.Trim() ?? "";
    }
}
