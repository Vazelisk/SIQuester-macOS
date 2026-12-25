using SIPackages.Models;
using SIQuester.ViewModel;
using System.Text;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Checks names of media files.
/// </summary>
/// <remarks>
/// Packages are played on Windows, macOS and Linux, and the game keeps only a part of the file extension when it unpacks the file.
/// </remarks>
internal static class MediaNames
{
    private const string ForbiddenCharacters = "\\/:*?\"<>|%";

    private const int MaxExtensionLength = 4;

    /// <summary>
    /// Does the name contain nothing that can fail on some platform.
    /// </summary>
    public static bool IsPortable(string name) =>
        name.Length > 0
        && name.IsNormalized(NormalizationForm.FormC)
        && !name.Any(c => char.IsControl(c) || ForbiddenCharacters.Contains(c))
        && name[^1] is not ('.' or ' ');

    /// <summary>
    /// Will the game keep the extension: it cuts long ones and removes everything except latin letters and digits.
    /// </summary>
    public static bool HasSafeExtension(string name)
    {
        var extension = Path.GetExtension(name);
        return extension.Length <= MaxExtensionLength + 1 && extension.Skip(1).All(char.IsAsciiLetterOrDigit);
    }

    /// <summary>
    /// Suggests a correct name or returns null if the extension is unknown.
    /// </summary>
    /// <param name="name">Current name.</param>
    /// <param name="category">Name of the package folder.</param>
    public static string? TryGetPortableName(string name, string category)
    {
        var result = MediaStorageViewModel.GetPortableName(name).Trim().TrimEnd('.', ' ');

        if (!HasSafeExtension(result))
        {
            // Sites add their marks to the extension: "photo.jpg_large", "photo.jpeg@webp"
            var extension = Path.GetExtension(result);

            var knownExtension = Quality.FileExtensions.GetValueOrDefault(category)?
                .Where(known => extension.StartsWith(known, StringComparison.OrdinalIgnoreCase))
                .MaxBy(known => known.Length);

            if (knownExtension == null)
            {
                return null;
            }

            result = Path.ChangeExtension(result, knownExtension);
        }

        return IsPortable(result) && result != name ? result : null;
    }
}
