using SkiaSharp;

namespace SIQuester.Mac.Tests.Helpers;

/// <summary>
/// Draws landscapes for screenshots in the documentation: real packages contain film frames which must not be published.
/// </summary>
internal static class Landscapes
{
    private const int Width = 1280;
    private const int Height = 720;

    /// <summary>
    /// Colours of the sky (top, horizon), the sun and the ground.
    /// </summary>
    private static readonly (string Top, string Horizon, string Sun, string Ground)[] Palettes =
    [
        ("#1B2A6B", "#F59A6C", "#FFE3A3", "#2A1D45"),
        ("#3F8FD8", "#DDF1FF", "#FFFFFF", "#2F6B4F"),
        ("#0B1026", "#3B4A80", "#E8EDFF", "#0E1A2E"),
        ("#7A3B2E", "#E8B07A", "#FFF1D0", "#5B2A1E"),
        ("#4B6E7D", "#D5DED9", "#F7F5E6", "#35503F"),
        ("#5A2A6B", "#FF7E8A", "#FFD9A0", "#251436")
    ];

    /// <summary>
    /// Draws a picture. Equal seeds give equal pictures.
    /// </summary>
    public static string Create(string path, int seed)
    {
        var random = new Random(seed * 7919 + 17);
        var palette = Palettes[seed % Palettes.Length];

        using var surface = SKSurface.Create(new SKImageInfo(Width, Height));
        var canvas = surface.Canvas;
        using var paint = new SKPaint { IsAntialias = true };

        paint.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, Height * 0.75f), [SKColor.Parse(palette.Top), SKColor.Parse(palette.Horizon)], SKShaderTileMode.Clamp);
        canvas.DrawRect(0, 0, Width, Height, paint);
        paint.Shader = null;

        if (seed % Palettes.Length is 0 or 2 or 5)
        {
            DrawStars(canvas, paint, random);
        }

        var sun = new SKPoint(random.Next(150, Width - 150), random.Next(120, 380));
        var radius = random.Next(35, 80);
        paint.Shader = SKShader.CreateRadialGradient(sun, radius * 4, [SKColor.Parse(palette.Sun).WithAlpha(150), SKColor.Parse(palette.Sun).WithAlpha(0)], SKShaderTileMode.Clamp);
        canvas.DrawCircle(sun, radius * 4, paint);
        paint.Shader = null;
        paint.Color = SKColor.Parse(palette.Sun);
        canvas.DrawCircle(sun, radius, paint);

        DrawMountains(canvas, paint, random, SKColor.Parse(palette.Horizon), SKColor.Parse(palette.Ground));

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 88);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = File.Create(path);
        data.SaveTo(stream);
        return path;
    }

    private static void DrawStars(SKCanvas canvas, SKPaint paint, Random random)
    {
        for (var i = 0; i < 90; i++)
        {
            paint.Color = SKColors.White.WithAlpha((byte)random.Next(60, 220));
            canvas.DrawCircle(random.Next(Width), random.Next(Height / 2), random.NextSingle() * 1.8f + 0.4f, paint);
        }
    }

    /// <summary>
    /// Draws several ridges. The nearer one is darker and lower.
    /// </summary>
    private static void DrawMountains(SKCanvas canvas, SKPaint paint, Random random, SKColor far, SKColor near)
    {
        const int LayerCount = 4;

        for (var layer = 0; layer < LayerCount; layer++)
        {
            var share = (layer + 1f) / LayerCount;
            var baseLine = Height * (0.5f + 0.13f * layer);
            var amplitude = 150f - 25 * layer;
            var (phase1, phase2, phase3) = (random.NextSingle() * 6, random.NextSingle() * 6, random.NextSingle() * 6);

            using var path = new SKPath();
            path.MoveTo(0, Height);

            for (var x = 0; x <= Width; x += 8)
            {
                var t = (float)x / Width;

                var height = MathF.Sin(t * 5 + phase1) * 0.5f
                    + MathF.Sin(t * 13 + phase2) * 0.28f
                    + MathF.Sin(t * 37 + phase3) * 0.09f;

                path.LineTo(x, baseLine - amplitude * height);
            }

            path.LineTo(Width, Height);
            path.Close();

            paint.Color = new SKColor(
                (byte)(far.Red + (near.Red - far.Red) * share),
                (byte)(far.Green + (near.Green - far.Green) * share),
                (byte)(far.Blue + (near.Blue - far.Blue) * share));

            canvas.DrawPath(path, paint);
        }
    }
}
