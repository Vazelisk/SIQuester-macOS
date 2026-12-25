using SIPackages;
using SIPackages.Core;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Calculates how long question parts are shown in the game with default settings.
/// </summary>
internal static class PlayTimes
{
    /// <summary>
    /// Text reading speed, characters per second.
    /// </summary>
    private const double ReadingSpeed = 20;

    /// <summary>
    /// Too short steps cannot be noticed.
    /// </summary>
    private static readonly TimeSpan Minimum = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan Image = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ButtonPressing = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SoloAnswering = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan HiddenAnswering = TimeSpan.FromSeconds(45);

    /// <summary>
    /// Pause after a text: players need time to think about it.
    /// </summary>
    internal static readonly TimeSpan Reflection = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Announcement of a special question type.
    /// </summary>
    internal static readonly TimeSpan Announcement = TimeSpan.FromSeconds(2.2);

    /// <summary>
    /// Explanation shown instead of a question.
    /// </summary>
    internal static readonly TimeSpan Note = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Longer audio and video are interrupted by the game when their duration is not set explicitly.
    /// </summary>
    internal static readonly TimeSpan MediaLimit = TimeSpan.FromSeconds(120);

    /// <summary>
    /// Gets the time of answering.
    /// </summary>
    /// <param name="hasButton">Players compete for the right to answer.</param>
    /// <param name="isSingle">Only one player answers.</param>
    /// <param name="seconds">Time set in the question or zero.</param>
    public static TimeSpan GetAnswering(bool hasButton, bool isSingle, int seconds) => seconds > 0
        ? TimeSpan.FromSeconds(seconds)
        : hasButton ? ButtonPressing : isSingle ? SoloAnswering : HiddenAnswering;

    /// <summary>
    /// Gets the time of a content portion. Items with the same placement are shown one after another, placements are shown together.
    /// </summary>
    /// <param name="content">Content shown at once.</param>
    /// <param name="isAnswer">Is it a part of the right answer.</param>
    /// <param name="isLast">Is it the last portion of the question or of the answer.</param>
    /// <returns>Known time and a flag telling that the time also depends on the length of audio or video.</returns>
    public static (TimeSpan duration, bool hasOpenMedia) GetContent(IEnumerable<ContentItem> content, bool isAnswer, bool isLast)
    {
        var hasOpenMedia = false;
        var result = TimeSpan.Zero;

        foreach (var group in content.GroupBy(item => item.Placement))
        {
            var time = TimeSpan.Zero;

            foreach (var item in group)
            {
                var hasDuration = item.Duration > TimeSpan.Zero;

                if (hasDuration)
                {
                    time += item.Duration;
                }
                else if (item.Type is ContentTypes.Audio or ContentTypes.Video)
                {
                    hasOpenMedia = true;
                }
                else if (item.Type == ContentTypes.Text)
                {
                    time += TimeSpan.FromSeconds(item.Value.Length / ReadingSpeed);
                }
                else
                {
                    time += Image;
                }

                if (item.Type == ContentTypes.Text && (isAnswer || !isLast && !hasDuration))
                {
                    time += Reflection;
                }
            }

            result = time > result ? time : result;
        }

        return (result > Minimum ? result : Minimum, hasOpenMedia);
    }
}
