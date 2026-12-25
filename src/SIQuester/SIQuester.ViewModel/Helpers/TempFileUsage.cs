namespace SIQuester.ViewModel.Helpers;

/// <summary>
/// Counts users of temporary files. Several documents can use the same file, e.g. when it has been moved between tabs:
/// the file must stay until the last of them is closed.
/// </summary>
internal static class TempFileUsage
{
    private static readonly Dictionary<string, int> UsageCounts = [];

    /// <summary>
    /// Registers one more user of the file.
    /// </summary>
    internal static void Add(string path)
    {
        lock (UsageCounts)
        {
            UsageCounts[path] = UsageCounts.GetValueOrDefault(path) + 1;
        }
    }

    /// <summary>
    /// Removes a user of the file.
    /// </summary>
    /// <returns>Is the file not used any more.</returns>
    internal static bool Remove(string path)
    {
        lock (UsageCounts)
        {
            var count = UsageCounts.GetValueOrDefault(path) - 1;

            if (count > 0)
            {
                UsageCounts[path] = count;
                return false;
            }

            UsageCounts.Remove(path);
            return true;
        }
    }
}
