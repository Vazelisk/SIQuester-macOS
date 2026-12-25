using SkiaSharp;

namespace SIQuester.Mac.Services.Media;

/// <summary>
/// Applies EXIF orientation of photos. Web views (and therefore the game) do it themselves, image decoders do not.
/// </summary>
internal static class ImageOrientation
{
    /// <summary>
    /// Creates a picture as it must be shown.
    /// </summary>
    /// <param name="bitmap">Decoded picture. It is disposed if a new one is created.</param>
    /// <param name="origin">Orientation written in the file.</param>
    public static SKBitmap Apply(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
        {
            return bitmap;
        }

        using (bitmap)
        {
            var (width, height) = (bitmap.Width, bitmap.Height);
            var isRotated = IsRotated(origin);
            var result = new SKBitmap(isRotated ? height : width, isRotated ? width : height, bitmap.ColorType, bitmap.AlphaType);

            var matrix = origin switch
            {
                SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
                SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
                SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
                SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightTop => new SKMatrix(0, -1, height, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, height, -1, 0, width, 0, 0, 1),
                SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1),
                _ => SKMatrix.Identity
            };

            using var canvas = new SKCanvas(result);
            canvas.SetMatrix(matrix);
            canvas.DrawBitmap(bitmap, 0, 0);
            canvas.Flush();
            return result;
        }
    }

    /// <summary>
    /// Does the orientation exchange width and height of the picture.
    /// </summary>
    public static bool IsRotated(SKEncodedOrigin origin) =>
        origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
}
