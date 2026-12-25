using SIQuester.Mac.Services;
using SIQuester.Mac.Services.Media;
using SkiaSharp;

namespace SIQuester.Mac.Tools.MediaOptimizer;

/// <summary>
/// Defines how images are optimized.
/// </summary>
/// <param name="MaxSize">Maximum length of the larger side in pixels. Smaller images are never enlarged.</param>
/// <param name="Quality">JPEG and WebP quality.</param>
/// <param name="ConvertToJpeg">Convert images of other formats without transparent parts to JPEG.</param>
internal sealed record ImageOptimizerOptions(int MaxSize = 1920, int Quality = 85, bool ConvertToJpeg = true);

/// <summary>
/// Defines results of image optimization.
/// </summary>
internal enum ImageResultStatus
{
    /// <summary>
    /// A smaller file has been created.
    /// </summary>
    Reduced,

    /// <summary>
    /// The new file would be larger or almost the same, so the original must be kept.
    /// </summary>
    NotSmaller,

    /// <summary>
    /// Only the first frame of an animation would survive.
    /// </summary>
    Animation,

    /// <summary>
    /// The format cannot be decoded.
    /// </summary>
    NotSupported
}

/// <summary>
/// Describes an optimized image.
/// </summary>
internal sealed record ImageResult(ImageResultStatus Status)
{
    /// <summary>
    /// Size of the original as it is shown to players.
    /// </summary>
    public SKSizeI Size { get; init; }

    public SKSizeI NewSize { get; init; }

    public long NewLength { get; init; }

    /// <summary>
    /// Path to the new file or null if the original must be kept.
    /// </summary>
    public string? NewPath { get; init; }

    /// <summary>
    /// Has the image been converted to JPEG from another format, so its name needs another extension.
    /// </summary>
    public bool IsConverted { get; init; }
}

/// <summary>
/// Reduces image files.
/// </summary>
internal static class ImageOptimizer
{
    /// <summary>
    /// Encoding with losses is repeated only when it is worth it: the file must become smaller at least by 10%.
    /// </summary>
    private const double RequiredGain = 0.9;

    private const string JpegExtension = ".jpg";

    /// <summary>
    /// Creates reduced copies of images. Works in background and leaves a part of processor cores to the user interface.
    /// </summary>
    /// <param name="files">Images.</param>
    /// <param name="options">Options.</param>
    /// <param name="folder">Folder for results.</param>
    /// <param name="onCompleted">Called from background threads for every processed image.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public static Task OptimizeAsync(
        IEnumerable<MediaFile> files,
        ImageOptimizerOptions options,
        string folder,
        Action<MediaFile, ImageResult> onCompleted,
        CancellationToken cancellationToken)
    {
        var parallelOptions = new ParallelOptions
        {
            // Every decoded photo takes tens of megabytes of memory
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6),
            CancellationToken = cancellationToken
        };

        return Task.Run(
            () => Parallel.ForEach(files, parallelOptions, file =>
            {
                ImageResult result;

                try
                {
                    result = file.Path == null ? new ImageResult(ImageResultStatus.NotSupported) : Optimize(file.Path, options, folder);
                }
                catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    FileLog.Write("Warning", nameof(ImageOptimizer), $"{file.Name}: {exc.Message}");
                    result = new ImageResult(ImageResultStatus.NotSupported);
                }

                onCompleted(file, result);
            }),
            cancellationToken);
    }

    /// <summary>
    /// Creates a reduced copy of the image.
    /// </summary>
    /// <param name="path">Path to the original.</param>
    /// <param name="options">Options.</param>
    /// <param name="folder">Folder for the result.</param>
    public static ImageResult Optimize(string path, ImageOptimizerOptions options, string folder)
    {
        using var source = SKData.Create(path);
        using var codec = source == null ? null : SKCodec.Create(source);

        if (source == null || codec == null)
        {
            return new ImageResult(ImageResultStatus.NotSupported);
        }

        var size = ImageOrientation.IsRotated(codec.EncodedOrigin) ? new SKSizeI(codec.Info.Height, codec.Info.Width) : codec.Info.Size;

        if (codec.EncodedFormat == SKEncodedImageFormat.Gif || codec.FrameCount > 1)
        {
            return new ImageResult(ImageResultStatus.Animation) { Size = size };
        }

        using var bitmap = Decode(codec);

        if (bitmap == null)
        {
            return new ImageResult(ImageResultStatus.NotSupported) { Size = size };
        }

        // Transparency is kept, so transparent images stay in their format
        var format = codec.EncodedFormat != SKEncodedImageFormat.Jpeg && (HasTransparency(bitmap) || !options.ConvertToJpeg)
            ? codec.EncodedFormat == SKEncodedImageFormat.Webp ? SKEncodedImageFormat.Webp : SKEncodedImageFormat.Png
            : SKEncodedImageFormat.Jpeg;

        var scale = Math.Min(1, (double)options.MaxSize / Math.Max(size.Width, size.Height));
        var newSize = new SKSizeI(Math.Max(1, (int)Math.Round(size.Width * scale)), Math.Max(1, (int)Math.Round(size.Height * scale)));

        using var resized = newSize == size ? null : bitmap.Resize(bitmap.Info.WithSize(newSize), new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var image = SKImage.FromBitmap(resized ?? bitmap);
        using var data = image.Encode(format, options.Quality);

        var isConverted = format != codec.EncodedFormat;
        var requiredLength = isConverted || newSize != size ? source.Size : (long)(source.Size * RequiredGain);

        if (data == null || data.Size >= requiredLength)
        {
            return new ImageResult(ImageResultStatus.NotSmaller) { Size = size, NewSize = newSize, NewLength = data?.Size ?? 0 };
        }

        // Some programs save files of one format with the extension of another one: such names are left as is
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var hasOtherExtension = format == SKEncodedImageFormat.Jpeg && extension is not (JpegExtension or ".jpeg" or ".jpe");

        Directory.CreateDirectory(folder);
        var newPath = Path.Combine(folder, $"{Guid.NewGuid():N}{(hasOtherExtension ? JpegExtension : extension)}");

        using (var stream = File.Create(newPath))
        {
            data.SaveTo(stream);
        }

        return new ImageResult(ImageResultStatus.Reduced)
        {
            Size = size,
            NewSize = newSize,
            NewLength = data.Size,
            NewPath = newPath,
            IsConverted = hasOtherExtension
        };
    }

    /// <summary>
    /// Gets the name of a converted file.
    /// </summary>
    public static string GetConvertedName(string fileName) => Path.ChangeExtension(fileName, JpegExtension);

    /// <summary>
    /// Decodes the image and turns it according to its EXIF orientation. Colours are converted to sRGB: the profile and the orientation are lost after encoding.
    /// </summary>
    private static SKBitmap? Decode(SKCodec codec)
    {
        var alphaType = codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul;
        using var colorSpace = SKColorSpace.CreateSrgb();

        var bitmap = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, alphaType, colorSpace));
        var result = codec.GetPixels(bitmap.Info, bitmap.GetPixels());

        if (result is SKCodecResult.Success or SKCodecResult.IncompleteInput)
        {
            return ImageOrientation.Apply(bitmap, codec.EncodedOrigin);
        }

        bitmap.Dispose();
        return null;
    }

    private static bool HasTransparency(SKBitmap bitmap)
    {
        if (bitmap.AlphaType == SKAlphaType.Opaque)
        {
            return false;
        }

        var pixels = bitmap.GetPixelSpan();

        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != byte.MaxValue)
            {
                return true;
            }
        }

        return false;
    }
}
