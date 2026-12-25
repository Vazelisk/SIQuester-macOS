using SkiaSharp;
using System.Diagnostics;

namespace SIQuester.Mac.Tools.Wizards;

/// <summary>
/// Converts pictures which cannot be shown by the game to JPEG: photos from iPhone (HEIC), TIFF, BMP.
/// </summary>
internal static class PictureConverter
{
    /// <summary>
    /// Extension of converted pictures.
    /// </summary>
    public const string TargetExtension = ".jpg";

    private const int JpegQuality = 92;

    /// <summary>
    /// Image converter which is a part of macOS.
    /// </summary>
    private const string SystemConverter = "/usr/bin/sips";

    private static bool HasSystemConverter { get; } = OperatingSystem.IsMacOS() && File.Exists(SystemConverter);

    /// <summary>
    /// Extensions of pictures that must be converted.
    /// </summary>
    public static IReadOnlyList<string> Extensions { get; } = [".bmp", ".jfif", ".heic", ".heif", ".tif", ".tiff"];

    /// <summary>
    /// Must pictures of this type be converted before they are added to a package.
    /// </summary>
    public static bool IsConvertible(string extension) => Extensions.Contains(extension);

    /// <summary>
    /// Can pictures of this type be converted on this computer.
    /// </summary>
    public static bool CanConvert(string extension) => extension is ".bmp" or ".jfif" || IsConvertible(extension) && HasSystemConverter;

    /// <summary>
    /// Converts the picture and returns a path to the new file.
    /// </summary>
    /// <exception cref="InvalidDataException">The picture cannot be read.</exception>
    public static async Task<string> ConvertAsync(string path, string targetFolder, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(targetFolder);
        var target = Path.Combine(targetFolder, Path.GetFileNameWithoutExtension(path) + TargetExtension);

        if (!TryConvert(path, target) && !(HasSystemConverter && await ConvertBySystemAsync(path, target, cancellationToken)))
        {
            throw new InvalidDataException(Path.GetFileName(path));
        }

        return target;
    }

    private static bool TryConvert(string path, string target)
    {
        using var codec = SKCodec.Create(path);

        if (codec?.EncodedFormat == SKEncodedImageFormat.Jpeg)
        {
            File.Copy(path, target, true); // Only the extension is wrong
            return true;
        }

        using var bitmap = codec == null ? null : SKBitmap.Decode(codec);

        if (bitmap == null)
        {
            return false;
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, JpegQuality);
        using var stream = File.Create(target);
        data.SaveTo(stream);
        return true;
    }

    private static async Task<bool> ConvertBySystemAsync(string path, string target, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(SystemConverter)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var argument in new[] { "-s", "format", "jpeg", "-s", "formatOptions", $"{JpegQuality}", path, "--out", target })
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo);

        if (process == null)
        {
            return false;
        }

        try
        {
            // Output is read to the end, otherwise the process could stop waiting for free space in the pipe
            await Task.WhenAll(
                process.StandardOutput.ReadToEndAsync(cancellationToken),
                process.StandardError.ReadToEndAsync(cancellationToken));

            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            process.Kill();
            throw;
        }

        return process.ExitCode == 0 && File.Exists(target);
    }
}
