using System.Security.Cryptography;

namespace SIQuester.Mac.Tools.MediaOptimizer;

/// <summary>
/// Compares contents of media files.
/// </summary>
internal static class FileComparer
{
    /// <summary>
    /// Finds files with equal content.
    /// </summary>
    /// <typeparam name="T">Type which describes a file.</typeparam>
    /// <param name="files">Files.</param>
    /// <param name="getKey">Gets the category and the size of the file. Only files of the same category and size are read.</param>
    /// <param name="open">Opens the file.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Groups of two and more files.</returns>
    public static IReadOnlyList<IReadOnlyList<T>> FindEqual<T>(
        IEnumerable<T> files,
        Func<T, (string Category, long Length)> getKey,
        Func<T, Stream?> open,
        CancellationToken cancellationToken = default)
    {
        var result = new List<IReadOnlyList<T>>();

        foreach (var candidates in files.Where(file => getKey(file).Length > 0).GroupBy(getKey).Where(group => group.Skip(1).Any()))
        {
            cancellationToken.ThrowIfCancellationRequested();

            result.AddRange(candidates
                .GroupBy(file => GetHash(open, file))
                .Where(group => group.Key != null && group.Skip(1).Any())
                .Select(group => group.ToArray()));
        }

        return result;
    }

    private static string? GetHash<T>(Func<T, Stream?> open, T file)
    {
        try
        {
            using var stream = open(file);
            return stream == null ? null : Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (Exception exc) when (exc is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null; // The file is damaged
        }
    }
}
