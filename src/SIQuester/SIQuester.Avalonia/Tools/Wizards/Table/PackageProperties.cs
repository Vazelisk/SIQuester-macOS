using SIPackages;
using SIQuester.Mac.Helpers;
using System.Globalization;

namespace SIQuester.Mac.Tools.Wizards.Table;

/// <summary>
/// Reads and writes properties of the package itself.
/// </summary>
/// <remarks>
/// They are listed in the column with other parameters of the first row, one property per line: "Имя пакета=Угадай фильм".
/// The identifier is not written: a package created from a table is another package.
/// </remarks>
internal static class PackageProperties
{
    private static readonly string[] YesNames = ["да", "yes", "true", "1", "+"];

    /// <summary>
    /// Gets values by names of properties. Values are ready to be written in one line, default ones are empty.
    /// </summary>
    public static IReadOnlyDictionary<string, string> GetValues(Package package) => new Dictionary<string, string>
    {
        [nameof(Package.Name)] = package.Name,
        [nameof(Package.Tags)] = string.Join("; ", CellFormats.NormalizeList(package.Tags.Select(tag => tag.Replace(';', ',')))),
        [nameof(Package.Date)] = package.Date,
        [nameof(Package.Publisher)] = package.Publisher,
        [nameof(Package.Restriction)] = package.Restriction,
        [nameof(Package.Difficulty)] = package.Difficulty == new Package().Difficulty ? "" : package.Difficulty.ToString(CultureInfo.InvariantCulture),
        [nameof(Package.ContactUri)] = package.ContactUri,
        [nameof(Package.Language)] = package.Language,
        [nameof(Package.HasQualityControl)] = package.HasQualityControl ? Loc.T("да", "yes") : Loc.T("нет", "no"),
        [nameof(Package.Logo)] = package.LogoItem?.Value ?? "",
    }.ToDictionary(property => property.Key, property => CellFormats.NormalizeName(property.Value));

    /// <summary>
    /// Writes properties which differ from properties of an empty package.
    /// </summary>
    public static string Write(Package package) => string.Join('\n', GetValues(package)
        .Where(property => property.Value.Length > 0)
        .Select(property => $"{NamedValues.PackageProperties.GetName(property.Key)}={property.Value}"));

    /// <summary>
    /// Reads one property. The logo is returned as it is written: its file must be found by the caller.
    /// </summary>
    /// <returns>Is the property known and is its value correct.</returns>
    public static bool TryRead(Package package, string name, string value)
    {
        switch (NamedValues.PackageProperties.TryGetKey(name))
        {
            case nameof(Package.Name):
                package.Name = value;
                return true;

            case nameof(Package.Tags):
                package.Tags.AddRange(CellFormats.ParseList(value));
                return true;

            case nameof(Package.Date):
                package.Date = value;
                return true;

            case nameof(Package.Publisher):
                package.Publisher = value;
                return true;

            case nameof(Package.Restriction):
                package.Restriction = value;
                return true;

            case nameof(Package.Difficulty):
                var defaultValue = new Package().Difficulty;
                var isNumber = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var difficulty);
                package.Difficulty = isNumber ? difficulty : defaultValue;
                return isNumber || value.Length == 0;

            case nameof(Package.ContactUri):
                package.ContactUri = value;
                return true;

            case nameof(Package.Language):
                package.Language = value;
                return true;

            case nameof(Package.HasQualityControl):
                package.HasQualityControl = YesNames.Contains(value, StringComparer.OrdinalIgnoreCase);
                return true;

            case nameof(Package.Logo):
                package.Logo = value;
                return true;

            default:
                return false;
        }
    }
}
