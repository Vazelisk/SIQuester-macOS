using Avalonia.Data.Converters;
using SIPackages.Core;
using SIQuester.Properties;
using System.Globalization;

namespace SIQuester.Mac.Views.Tree;

/// <summary>
/// Provides converters for tree rows.
/// </summary>
public static class TreeConverters
{
    /// <summary>
    /// Multiplies a number by the parameter: names of packages, rounds and themes are larger than the document text.
    /// </summary>
    public static IValueConverter Scale { get; } = new FuncValueConverter<double, string, double>(static (value, factor) =>
        value * double.Parse(factor ?? "1", CultureInfo.InvariantCulture));

    /// <summary>
    /// Round type to the description of its rules. Null for unknown types.
    /// </summary>
    public static IValueConverter RoundTypeHint { get; } = new FuncValueConverter<string?, string?>(static type => type switch
    {
        RoundTypes.Standart => Resources.RoundTypeStandardHint,
        RoundTypes.Final => Resources.RoundTypeFinalHint,
        _ => null
    });

    /// <summary>
    /// Number of percents to text. Nothing is shown when there is no data.
    /// </summary>
    public static IValueConverter Percent { get; } = new FuncValueConverter<int?, string?>(static value => value.HasValue ? $"{value}%" : null);
}
