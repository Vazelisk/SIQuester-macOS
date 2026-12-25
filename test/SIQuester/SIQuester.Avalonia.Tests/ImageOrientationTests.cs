using Avalonia.Headless.NUnit;
using NUnit.Framework;
using SIQuester.Mac.Services.Media;
using SIQuester.Mac.Tests.Helpers;
using SkiaSharp;

namespace SIQuester.Mac.Tests;

internal sealed class ImageOrientationTests
{
    /// <summary>
    /// Creates a JPEG 40x20 with a red left half and writes the orientation into its header.
    /// </summary>
    private static string CreatePhoto(byte orientation)
    {
        using var bitmap = new SKBitmap(40, 20);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Blue);
            canvas.DrawRect(0, 0, 20, 20, new SKPaint { Color = SKColors.Red });
        }

        var jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 100).ToArray();

        byte[] exif =
        [
            0xFF, 0xE1, 0, 34, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, // TIFF header
            0, 1, 1, 0x12, 0, 3, 0, 0, 0, 1, 0, orientation, 0, 0, 0, 0, 0, 0 // The only tag: orientation
        ];

        var path = Path.Combine(TestEnvironment.CreateFolder(), $"photo{orientation}.jpg");
        File.WriteAllBytes(path, [.. jpeg[..2], .. exif, .. jpeg[2..]]);
        return path;
    }

    [AvaloniaTheory]
    [TestCase((byte)1, 40, 20)]
    [TestCase((byte)3, 40, 20)]
    [TestCase((byte)6, 20, 40)]
    [TestCase((byte)8, 20, 40)]
    public async Task Photo_IsShownAsInBrowser(byte orientation, int width, int height)
    {
        var bitmap = await ThumbnailCache.GetAsync(CreatePhoto(orientation), 1000);
        Assert.That((bitmap!.PixelSize.Width, bitmap.PixelSize.Height), Is.EqualTo((width, height)));

        var thumbnail = await ThumbnailCache.GetAsync(CreatePhoto(orientation), 10);
        Assert.That(thumbnail!.PixelSize.Width, Is.EqualTo(10));
        Assert.That((double)thumbnail.PixelSize.Height / 10, Is.EqualTo((double)height / width).Within(0.01));
    }

    [TestCase(SKEncodedOrigin.RightTop, 0, 0, true)]
    [TestCase(SKEncodedOrigin.RightTop, 0, 39, false)]
    [TestCase(SKEncodedOrigin.LeftBottom, 0, 39, true)]
    [TestCase(SKEncodedOrigin.BottomRight, 39, 0, true)]
    [TestCase(SKEncodedOrigin.TopRight, 39, 0, true)]
    [TestCase(SKEncodedOrigin.BottomLeft, 0, 19, true)]
    public void Orientation_MovesPixels(SKEncodedOrigin origin, int x, int y, bool isRed)
    {
        var bitmap = new SKBitmap(40, 20);

        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Blue);
            canvas.DrawRect(0, 0, 20, 20, new SKPaint { Color = SKColors.Red });
        }

        using var result = ImageOrientation.Apply(bitmap, origin);
        Assert.That(result.GetPixel(x, y), Is.EqualTo(isRed ? SKColors.Red : SKColors.Blue));
    }
}
