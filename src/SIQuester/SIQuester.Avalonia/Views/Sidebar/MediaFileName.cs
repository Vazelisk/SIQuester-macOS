using SIQuester.Mac.Helpers;
using System.Text;

namespace SIQuester.Mac.Views.Sidebar;

/// <summary>
/// Checks names of media files. A package is a ZIP archive which is unpacked on all platforms, so names must be valid everywhere.
/// </summary>
internal static class MediaFileName
{
    private const string ForbiddenCharacters = "/\\:*?\"<>|%";

    /// <summary>
    /// Maximum length of a file name on macOS and Linux in bytes.
    /// </summary>
    private const int MaxLength = 255;

    /// <summary>
    /// Can the character be used in a file name.
    /// </summary>
    public static bool IsAllowed(char character) => character >= ' ' && !ForbiddenCharacters.Contains(character);

    /// <summary>
    /// Explains which characters are not allowed.
    /// </summary>
    public static string ForbiddenCharactersMessage =>
        $"{Loc.T("В имени файла нельзя использовать символы", "These characters cannot be used in a file name")}: {string.Join(' ', ForbiddenCharacters.AsEnumerable())}";

    /// <summary>
    /// Makes a file name from the text typed by the user. The extension of the file is always kept: it defines the media type.
    /// </summary>
    public static string Create(string text, string currentName)
    {
        var name = text.Trim().Normalize(NormalizationForm.FormC);
        var extension = Path.GetExtension(currentName);
        return name.Length == 0 || name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? name : name + extension;
    }

    /// <summary>
    /// Checks a new name.
    /// </summary>
    /// <param name="name">Name with an extension.</param>
    /// <param name="otherNames">Names of other files of the same storage.</param>
    /// <returns>Explanation or null if the name is valid.</returns>
    public static string? Validate(string name, IEnumerable<string> otherNames)
    {
        if (Path.GetFileNameWithoutExtension(name).Trim().Length == 0)
        {
            return Loc.T("Введите имя файла", "Enter a file name");
        }

        if (!name.All(IsAllowed))
        {
            return ForbiddenCharactersMessage;
        }

        if (Encoding.UTF8.GetByteCount(name) > MaxLength)
        {
            return Loc.T("Слишком длинное имя файла", "The file name is too long");
        }

        // Names which differ only in case overwrite each other when the package is unpacked on macOS or Windows
        return otherNames.Contains(name, StringComparer.OrdinalIgnoreCase)
            ? string.Format(Loc.T("Файл «{0}» уже есть в пакете", "The package already contains the file \"{0}\""), name)
            : null;
    }
}
