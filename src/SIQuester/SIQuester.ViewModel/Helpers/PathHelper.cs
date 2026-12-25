using System.Text;

namespace SIQuester.ViewModel.Helpers;

/// <summary>
/// Provides helper methods for file paths.
/// </summary>
internal static class PathHelper
{
    /// <summary>
    /// Checks if the paths refer to the same file. Letter case and Unicode form of names do not matter on macOS and Windows.
    /// </summary>
    internal static bool IsSameFile(string path1, string path2) =>
        path1.Length > 0
        && path2.Length > 0
        && string.Equals(
            Path.GetFullPath(path1).Normalize(NormalizationForm.FormC),
            Path.GetFullPath(path2).Normalize(NormalizationForm.FormC),
            StringComparison.OrdinalIgnoreCase);
}
