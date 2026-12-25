using SkiaSharp;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Draws pictures for tests.
/// </summary>
internal static class TestPictures
{
    /// <summary>
    /// Creates a folder with pictures. Every picture shows its own number and has its own colour.
    /// </summary>
    /// <param name="names">Relative names of files. The extension defines the format.</param>
    /// <param name="width">Picture width.</param>
    /// <param name="height">Picture height.</param>
    /// <returns>Path to the folder.</returns>
    public static string CreateFolder(IEnumerable<string> names, int width = 320, int height = 180)
    {
        var root = TestEnvironment.CreateFolder();

        foreach (var (index, name) in names.Index())
        {
            Create(Path.Combine(root, name), width, height, index);
        }

        return root;
    }

    /// <summary>
    /// Creates a picture.
    /// </summary>
    public static string Create(string path, int width = 320, int height = 180, int seed = 0)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        var canvas = surface.Canvas;
        canvas.Clear(SKColor.FromHsv(seed * 47 % 360, 55, 75));

        using var paint = new SKPaint { Color = SKColor.FromHsv(seed * 47 % 360, 35, 95), IsAntialias = true };
        canvas.DrawCircle(width * (0.25f + seed % 5 * 0.12f), height * 0.45f, height * 0.3f, paint);

        paint.Color = SKColors.White;
        using var font = new SKFont(SKTypeface.Default, height * 0.3f);
        canvas.DrawText(Path.GetFileNameWithoutExtension(path), width * 0.05f, height * 0.92f, font, paint);

        using var image = surface.Snapshot();
        using var data = image.Encode(Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase) ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 90);
        using var stream = File.Create(path);
        data.SaveTo(stream);
        return path;
    }

    /// <summary>
    /// Creates an uncompressed picture: such files must be converted before they are added to a package.
    /// </summary>
    public static string CreateBmp(string path, int width = 40, int height = 20)
    {
        var rowLength = (width * 3 + 3) / 4 * 4;
        var data = new byte[54 + rowLength * height];

        "BM"u8.CopyTo(data);
        BitConverter.TryWriteBytes(data.AsSpan(2), data.Length);
        BitConverter.TryWriteBytes(data.AsSpan(10), 54);
        BitConverter.TryWriteBytes(data.AsSpan(14), 40);
        BitConverter.TryWriteBytes(data.AsSpan(18), width);
        BitConverter.TryWriteBytes(data.AsSpan(22), height);
        BitConverter.TryWriteBytes(data.AsSpan(26), (short)1);
        BitConverter.TryWriteBytes(data.AsSpan(28), (short)24);
        data.AsSpan(54).Fill(0x80);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
        return path;
    }
}
