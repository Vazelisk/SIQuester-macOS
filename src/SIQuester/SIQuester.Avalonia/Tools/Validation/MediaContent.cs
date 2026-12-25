using SIPackages.Core;
using SIQuester.Mac.Helpers;
using System.Buffers.Binary;
using System.Text;

namespace SIQuester.Mac.Tools.Validation;

/// <summary>
/// Finds damaged media files and files with a wrong content.
/// </summary>
/// <remarks>
/// Web views (and therefore the game) recognize pictures by their first bytes too, so a picture of an unknown format is not shown.
/// Sound and video have too many formats: only well-known mistakes are detected there.
/// </remarks>
internal static class MediaContent
{
    /// <summary>
    /// Number of bytes which are enough to recognize the format.
    /// </summary>
    private const int SampleLength = 4096;

    /// <summary>
    /// Main types of HEIC files. Web views (and therefore the game) do not support this format.
    /// </summary>
    private static readonly string[] HeicTypes = ["heic", "heix", "heim", "heis", "hevc", "hevx"];

    /// <summary>
    /// C12: the game does not show the file or shows only a part of it.
    /// </summary>
    /// <param name="file">File.</param>
    /// <param name="data">File content. The beginning is enough for everything except images.</param>
    /// <param name="isChanged">Does the content differ from the one which has been written to the archive.</param>
    public static Finding? Check(SnapshotFile file, ReadOnlySpan<byte> data, bool isChanged = false)
    {
        if (GetProblem(data[..Math.Min(data.Length, SampleLength)], file.ContentType) is { } problem)
        {
            return Find(file, Severity.Error, Loc.T($"Игра не откроет файл {file.Name}", $"The game will not open file {file.Name}"), problem);
        }

        return isChanged || file.ContentType == ContentTypes.Image && IsCut(data)
            ? Find(
                file,
                Severity.Warning,
                Loc.T($"Файл {file.Name} повреждён", $"File {file.Name} is damaged"),
                Loc.T("Игра может показать его не полностью. Посмотрите файл и замените его", "The game can show only a part of it. Look at the file and replace it"))
            : null;
    }

    private static Finding Find(SnapshotFile file, Severity severity, string message, string details) => new("C12", severity, message)
    {
        Details = details,
        Area = FindingArea.Media,
        Element = file.Name,
        Target = file
    };

    private static string? GetProblem(ReadOnlySpan<byte> data, string contentType)
    {
        if (data.IsEmpty)
        {
            return Loc.T("Файл пустой", "The file is empty");
        }

        if (contentType != ContentTypes.Html && IsWebPage(data))
        {
            return Loc.T("Вместо медиафайла сохранена веб-страница. Скачайте файл ещё раз", "A web page has been saved instead of the media file. Download the file again");
        }

        if (contentType != ContentTypes.Image || IsImage(data))
        {
            return null;
        }

        return IsHeic(data)
            ? Loc.T("Это фото в формате HEIC. Сохраните его в формате JPEG", "This is a photo in the HEIC format. Save it as JPEG")
            : Loc.T("Это не изображение, или файл повреждён. Замените его", "This is not an image, or the file is damaged. Replace it");
    }

    /// <summary>
    /// Is it a format supported by web views: JPEG, PNG, GIF, WebP, AVIF, BMP, ICO, SVG.
    /// </summary>
    private static bool IsImage(ReadOnlySpan<byte> data) =>
        data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])
        || data.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G'])
        || data.StartsWith("GIF8"u8)
        || data.StartsWith("RIFF"u8) && data.Length >= 12 && data.Slice(8, 4).SequenceEqual("WEBP"u8)
        || data.Length >= 8 && data.Slice(4, 4).SequenceEqual("ftyp"u8) && !IsHeic(data)
        || data.StartsWith("BM"u8)
        || data.StartsWith((ReadOnlySpan<byte>)[0, 0, 1, 0])
        || data.IndexOf("<svg"u8) > -1;

    /// <summary>
    /// Has the end of the picture been lost: the file has not been copied or downloaded completely.
    /// </summary>
    private static bool IsCut(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G']))
        {
            return data.LastIndexOf("IEND"u8) == -1;
        }

        if (!data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]))
        {
            return false;
        }

        var position = 2;

        // Properties of the photo go first. They can contain a small copy of it with its own end
        while (position + 4 <= data.Length && data[position] == 0xFF && data[position + 1] != 0xDA)
        {
            position += data[position + 1] == 0xFF ? 1 : 2 + BinaryPrimitives.ReadUInt16BigEndian(data[(position + 2)..]);
        }

        return position >= data.Length || data[position..].IndexOf((ReadOnlySpan<byte>)[0xFF, 0xD9]) == -1;
    }

    private static bool IsWebPage(ReadOnlySpan<byte> data)
    {
        var text = Encoding.UTF8.GetString(data).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');

        return text.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase) || text.StartsWith("<html", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsHeic(ReadOnlySpan<byte> data) =>
        data.Length >= 12 && data.Slice(4, 4).SequenceEqual("ftyp"u8) && HeicTypes.Contains(Encoding.ASCII.GetString(data.Slice(8, 4)));
}
