using SIPackages.Core;
using SIQuester.ViewModel;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Playing time of question content.
/// </summary>
/// <param name="Value">Known part of the time.</param>
/// <param name="IsApproximate">Some items have no duration, the game selects it itself.</param>
/// <param name="HasOpenEnd">There is audio, video or HTML which is played till its end.</param>
internal readonly record struct ContentTime(TimeSpan Value, bool IsApproximate, bool HasOpenEnd)
{
    /// <summary>
    /// The game shows an image without a duration for this time.
    /// </summary>
    private static readonly TimeSpan DefaultImageTime = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Default reading speed of the game: characters per second.
    /// </summary>
    private const int ReadingSpeed = 20;

    /// <summary>
    /// Calculates the time. The game shows joined items at once, but adds up times of those which have the same placement:
    /// six joined pictures of 5 seconds stay on the screen for 30 seconds. A replic and a background sound go on together with the screen,
    /// so only the longest placement matters. See GameController.OnComplexContent in the sources of the game.
    /// </summary>
    public static ContentTime Calculate(IEnumerable<ContentItemViewModel> items)
    {
        var total = TimeSpan.Zero;
        var group = new Dictionary<string, TimeSpan>();
        var (isApproximate, hasOpenEnd) = (false, false);

        foreach (var item in items)
        {
            var duration = item.Model.Duration;

            if (duration <= TimeSpan.Zero)
            {
                duration = item.Model.Type switch
                {
                    ContentTypes.Image => DefaultImageTime,
                    ContentTypes.Text => TimeSpan.FromSeconds(Math.Ceiling((double)item.Model.Value.Length / ReadingSpeed)),
                    _ => TimeSpan.Zero
                };

                isApproximate = true;
                hasOpenEnd |= item.Model.Type is not (ContentTypes.Image or ContentTypes.Text);
            }

            group[item.Model.Placement] = group.GetValueOrDefault(item.Model.Placement) + duration;

            if (item.Model.WaitForFinish)
            {
                total += group.Values.Max();
                group.Clear();
            }
        }

        return new ContentTime(total + group.Values.DefaultIfEmpty().Max(), isApproximate, hasOpenEnd);
    }
}
