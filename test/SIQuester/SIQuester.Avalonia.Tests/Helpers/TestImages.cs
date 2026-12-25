using SIPackages;
using SIPackages.Core;
using SkiaSharp;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Creates images for tests.
/// </summary>
internal static class TestImages
{
    /// <summary>
    /// Creates an image with a red corner, many small details and noise, so it is compressed like a photo.
    /// </summary>
    public static byte[] Create(int width, int height, SKEncodedImageFormat format, int quality = 100, bool isTransparent = false, int seed = 1)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, isTransparent ? SKAlphaType.Premul : SKAlphaType.Opaque);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(isTransparent ? SKColors.Transparent : SKColors.SteelBlue);

        // The corner is used to check the orientation
        using var paint = new SKPaint { Color = SKColors.Red };
        canvas.DrawRect(0, 0, width / 2f, height / 2f, paint);
        var random = new Random(seed);

        for (var i = 0; i < 400; i++)
        {
            paint.Color = new SKColor(0, (byte)random.Next(256), (byte)random.Next(256));
            canvas.DrawCircle(random.Next(width / 2, width), random.Next(height), random.Next(2, 1 + width / 20), paint);
        }

        canvas.Flush();
        AddNoise(bitmap, random);

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, quality);
        return data.ToArray();
    }

    private static void AddNoise(SKBitmap bitmap, Random random)
    {
        var pixels = bitmap.GetPixelSpan();

        for (var i = 0; i < pixels.Length; i += 4)
        {
            var isDetailed = i % bitmap.RowBytes >= bitmap.RowBytes / 2 && pixels[i + 3] == byte.MaxValue;

            if (isDetailed)
            {
                pixels[i + 1] = (byte)Math.Clamp(pixels[i + 1] + random.Next(-12, 12), 0, 255);
                pixels[i + 2] = (byte)Math.Clamp(pixels[i + 2] + random.Next(-12, 12), 0, 255);
            }
        }
    }

    /// <summary>
    /// Adds an EXIF segment with the orientation tag to a JPEG file.
    /// </summary>
    public static byte[] SetOrientation(byte[] jpeg, byte orientation) =>
    [
        .. jpeg[..2],
        0xFF, 0xE1, 0, 34, // The segment and its length
        (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
        (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0, // TIFF header
        1, 0, // Number of tags
        0x12, 0x01, 3, 0, 1, 0, 0, 0, orientation, 0, 0, 0,
        0, 0, 0, 0,
        .. jpeg[2..]
    ];

    public static string Save(string name, byte[] data)
    {
        var path = Path.Combine(TestEnvironment.CreateFolder(), name);
        File.WriteAllBytes(path, data);
        return path;
    }

    /// <summary>
    /// Creates a package with files. Every file is used by its own question unless its name starts with "unused".
    /// </summary>
    public static async Task<string> CreatePackageAsync(params (string Name, byte[] Data)[] files)
    {
        var path = TestPackages.CreateSimple(1, 1, 0);

        using var document = SIDocument.Load(File.Open(path, FileMode.Open, FileAccess.ReadWrite), false);

        foreach (var (name, data) in files)
        {
            await document.Images.AddFileAsync(name, new MemoryStream(data));

            if (name.StartsWith("unused", StringComparison.Ordinal))
            {
                continue;
            }

            var question = TestPackages.CreateQuestion(100, "", name);

            question.Parameters[QuestionParameterNames.Question].ContentValue![0] = new ContentItem
            {
                Type = ContentTypes.Image,
                IsRef = true,
                Value = name,
                Duration = TimeSpan.FromSeconds(5)
            };

            document.Package.Rounds[0].Themes[0].Questions.Add(question);
        }

        document.Save();
        return path;
    }
}
