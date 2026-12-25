using SIPackages;
using SIPackages.Core;
using SIQuester.Mac.Helpers;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Creates messages for content which the shared view model does not show.
/// </summary>
internal static class SpecialContent
{
    /// <summary>
    /// Shows a step without its missing files. The view model shows nothing if at least one file is missing.
    /// </summary>
    public static IEnumerable<string> GetAvailable(PlayStep step, PlayerMedia media)
    {
        var screen = new List<(string, string)>();

        foreach (var item in step.Items)
        {
            if (item.Type == ContentTypes.Text)
            {
                if (item.Placement == ContentPlacements.Screen)
                {
                    screen.Add((ContentTypes.Text, item.Value));
                }

                continue;
            }

            var path = media.TryGetPath(item);

            if (path == null)
            {
                screen.Add((ContentTypes.Text, $"{Loc.T("Файл не найден", "File not found")}: {item.Value}"));
            }
            else if (item.Placement == ContentPlacements.Background)
            {
                yield return PlayerMessages.Background(path);
            }
            else
            {
                screen.Add((item.Type, path));
            }
        }

        yield return PlayerMessages.Screen(screen);
    }

    /// <summary>
    /// Shows the right point on the image of the question.
    /// </summary>
    /// <param name="point">Right answer: "x,y,ratio".</param>
    /// <param name="deviation">Allowed deviation.</param>
    /// <param name="image">Image on which players select a point.</param>
    /// <param name="media">Files of the question.</param>
    public static IEnumerable<string> GetPoint(string point, double deviation, ContentItem? image, PlayerMedia media)
    {
        var path = image != null ? media.TryGetPath(image) : null;
        var markedImage = path != null ? PointMarker.TryCreate(path, point, deviation) : null;

        yield return PlayerMessages.RightAnswerStart("");
        yield return PlayerMessages.Screen([markedImage != null ? (ContentTypes.Image, markedImage) : (ContentTypes.Text, point)]);
    }
}
