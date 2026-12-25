using Avalonia.Data.Converters;
using SIPackages;
using System.Globalization;

namespace SIQuester.Mac.Views.Flat;

/// <summary>
/// Provides converters for editors of the tiles view.
/// </summary>
public static class FlatConverters
{
    /// <summary>
    /// Text of the model. Null is never written to the package.
    /// </summary>
    public static IValueConverter Text { get; } = new TextConverter();

    /// <summary>
    /// Does the price belong to a usual question.
    /// </summary>
    public static IValueConverter IsUsualPrice { get; } = new FuncValueConverter<int, bool>(price => price != Question.InvalidPrice);

    /// <summary>
    /// Does the price belong to an empty question.
    /// </summary>
    public static IValueConverter IsEmptyPrice { get; } = new FuncValueConverter<int, bool>(price => price == Question.InvalidPrice);

    private sealed class TextConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value ?? "";

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value ?? "";
    }
}
