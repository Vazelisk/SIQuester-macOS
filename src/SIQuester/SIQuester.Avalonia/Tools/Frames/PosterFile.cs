using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services.Media;
using SIQuester.Mac.Tools.Wizards;
using SkiaSharp;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Prepares posters for a package: pictures from the internet can be huge or have a format unknown to the game.
/// </summary>
internal static class PosterFile
{
    /// <summary>
    /// Creates a file for the package.
    /// </summary>
    /// <param name="path">Picture selected by the user.</param>
    /// <param name="folder">Folder for the new file.</param>
    /// <param name="format">Format of pictures which must be reduced.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="InvalidDataException">The picture cannot be read.</exception>
    public static async Task<string> PrepareAsync(string path, string folder, FrameFormat format, CancellationToken cancellationToken)
    {
        try
        {
            var source = PictureConverter.IsConvertible(Path.GetExtension(path).ToLowerInvariant())
                ? await PictureConverter.ConvertAsync(path, folder, cancellationToken)
                : path;

            return IsSuitable(source, format) ? source == path ? Copy(path, folder) : source : Reduce(source, folder, format);
        }
        catch (InvalidDataException exc)
        {
            throw new InvalidDataException($"{Loc.T("Постер не читается, выберите другую картинку", "The poster cannot be read, select another picture")}: {Path.GetFileName(path)}", exc);
        }
    }

    /// <summary>
    /// Copies the file under a unique name.
    /// </summary>
    public static string Copy(string path, string folder)
    {
        var target = CreatePath(folder, Path.GetExtension(path).ToLowerInvariant());
        File.Copy(path, target);
        return target;
    }

    private static string CreatePath(string folder, string extension) => Path.Combine(folder, Guid.NewGuid().ToString("N") + extension);

    private static bool IsSuitable(string path, FrameFormat format)
    {
        using var codec = SKCodec.Create(path) ?? throw new InvalidDataException(path);

        return Math.Max(codec.Info.Width, codec.Info.Height) <= format.MaxSize
            && new FileInfo(path).Length <= MediaFormats.GetRecommendedLength(ContentTypes.Image)
            && MediaFormats.IsRecommended(path, ContentTypes.Image);
    }

    private static string Reduce(string path, string folder, FrameFormat format)
    {
        using var codec = SKCodec.Create(path);
        var decoded = SKBitmap.Decode(codec) ?? throw new InvalidDataException(path);

        // Orientation is not kept in the new file
        using var picture = ImageOrientation.Apply(decoded, codec.EncodedOrigin);
        var target = CreatePath(folder, ".jpg");
        File.WriteAllBytes(target, FrameEncoder.Encode(picture, null, format).Data);
        return target;
    }
}
