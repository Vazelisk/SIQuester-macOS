using System.Globalization;

namespace SIQuester.ViewModel.Helpers;

/// <summary>
/// Compares file names in the order used by file managers: numbers inside names are compared as numbers ("frame 2" goes before "frame 10").
/// </summary>
public sealed class FileNameComparer : IComparer<string>
{
    /// <summary>
    /// Single comparer instance.
    /// </summary>
    public static readonly FileNameComparer Instance = new();

    private static readonly CompareInfo Culture = CultureInfo.InvariantCulture.CompareInfo;

    private FileNameComparer() { }

    /// <inheritdoc />
    public int Compare(string? x, string? y)
    {
        if (x == null || y == null)
        {
            return string.CompareOrdinal(x, y);
        }

        var result = Culture.Compare(x, y, CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);

        // Different names must never be equal
        return result == 0 ? string.CompareOrdinal(x, y) : result;
    }
}
