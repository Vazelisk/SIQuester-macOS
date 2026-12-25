using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Media.Imaging;
using NUnit.Framework;
using SIQuester.Mac.Controls;
using SIQuester.Mac.Tests.Helpers;

namespace SIQuester.Mac.Tests;

internal sealed class MediaImageTests
{
    /// <summary>
    /// A laptop with a Retina display is often used together with a usual monitor.
    /// </summary>
    [AvaloniaTest]
    public async Task Pictures_AreDecodedAgain_WhenWindowIsMovedToRetinaDisplay()
    {
        using var host = await AppHost.StartAsync();
        var path = TestPictures.Create(Path.Combine(TestEnvironment.CreateFolder(), "кадр.png"), 1000, 500);
        var image = new MediaImage { Path = path, DecodeWidth = 200, Width = 200 };
        var window = new Window { Content = image, Width = 300, Height = 200 };
        window.Show();
        await host.WaitAsync(() => image.Source is Bitmap);
        Assert.That(((Bitmap)image.Source!).PixelSize.Width, Is.EqualTo(200));

        window.SetRenderScaling(2);
        await host.LayoutAsync(500);
        Assert.That(((Bitmap)image.Source!).PixelSize.Width, Is.EqualTo(400));
        window.Close();
    }
}
