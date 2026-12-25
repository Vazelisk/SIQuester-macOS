namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Defines how moments of a film are selected.
/// </summary>
internal enum FrameDistribution
{
    /// <summary>
    /// At equal distances from each other.
    /// </summary>
    Even,

    /// <summary>
    /// At random places. Every part of the film still gives one frame.
    /// </summary>
    Random,
}

/// <summary>
/// Part of a film from which frames are taken: titles at the beginning and at the end are skipped.
/// </summary>
internal readonly record struct FrameRange(TimeSpan Start, TimeSpan End)
{
    /// <summary>
    /// The last moment of a file often has no picture.
    /// </summary>
    private static readonly TimeSpan EndGap = TimeSpan.FromMilliseconds(100);

    public TimeSpan Length => End - Start;

    /// <summary>
    /// Creates a range.
    /// </summary>
    /// <param name="duration">Film duration.</param>
    /// <param name="skipStart">Skipped part at the beginning in percents.</param>
    /// <param name="skipEnd">Skipped part at the end in percents.</param>
    public static FrameRange Create(TimeSpan duration, int skipStart, int skipEnd)
    {
        var start = duration * (Math.Clamp(skipStart, 0, 100) / 100.0);
        var end = duration * (1 - Math.Clamp(skipEnd, 0, 100) / 100.0);
        var last = duration > EndGap ? duration - EndGap : TimeSpan.Zero;

        // Everything has been skipped by mistake: the whole film is used
        return start < end ? new FrameRange(start, end < last ? end : last) : new FrameRange(TimeSpan.Zero, last);
    }

    /// <summary>
    /// Returns the closest moment inside the range.
    /// </summary>
    public TimeSpan Clamp(TimeSpan position) => position < Start ? Start : position > End ? End : position;
}

/// <summary>
/// Selects moments of a film.
/// </summary>
internal static class FramePositions
{
    /// <summary>
    /// Random moments of neighbour parts keep this distance from the border between them.
    /// </summary>
    private const double PartMargin = 0.1;

    /// <summary>
    /// Multiples of this number are distributed evenly: every next place is far from the previous ones.
    /// </summary>
    private const double GoldenRatio = 0.618;

    /// <summary>
    /// Number of random moments from which the most distant one is selected.
    /// </summary>
    private const int CandidateCount = 16;

    /// <summary>
    /// Scenes and transitions between them rarely last longer.
    /// </summary>
    private static readonly TimeSpan MaxNeighbourStep = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Selects moments: the range is divided into equal parts and every part gives one of them.
    /// </summary>
    /// <param name="range">Allowed moments.</param>
    /// <param name="count">Number of moments.</param>
    /// <param name="distribution">Distribution of moments.</param>
    /// <param name="random">Random numbers.</param>
    /// <param name="attempt">Number of previous selections: the user does not want to see the same frames again.</param>
    public static IReadOnlyList<TimeSpan> Select(FrameRange range, int count, FrameDistribution distribution, Random random, int attempt = 0)
    {
        // The middle of every part goes first, next times all moments are shifted equally, so distances between them are still equal
        var common = attempt == 0 ? 0.5 : GetPlace((0.5 + attempt * GoldenRatio) % 1);

        return
        [
            .. Enumerable.Range(0, count).Select(index =>
            {
                var place = distribution == FrameDistribution.Even ? common : GetPlace(random.NextDouble());
                return range.Start + range.Length * ((index + place) / count);
            })
        ];
    }

    private static double GetPlace(double value) => PartMargin + value * (1 - 2 * PartMargin);

    /// <summary>
    /// Gets moments near the given one: they are used when the frame turned out to be black or of a single colour.
    /// </summary>
    /// <param name="position">Original moment.</param>
    /// <param name="range">Allowed moments.</param>
    /// <param name="partCount">Number of frames taken from the film. Neighbours do not leave their part.</param>
    /// <param name="count">Maximum number of neighbours.</param>
    public static IEnumerable<TimeSpan> GetNeighbours(TimeSpan position, FrameRange range, int partCount, int count)
    {
        var step = range.Length / Math.Max(1, partCount) / (count + 1);
        step = step < MaxNeighbourStep ? step : MaxNeighbourStep;

        // +1, -1, +2, -2...
        return Enumerable.Range(1, count)
            .Select(index => range.Clamp(position + step * ((index + 1) / 2) * (index % 2 == 1 ? 1 : -1)))
            .Where(neighbour => neighbour != position)
            .Distinct();
    }

    /// <summary>
    /// Selects another moment instead of a frame which the user does not like.
    /// </summary>
    /// <param name="position">Moment of the frame.</param>
    /// <param name="used">Moments of all frames that have been already shown to the user.</param>
    /// <param name="range">Allowed moments.</param>
    /// <param name="partCount">Number of frames taken from the film. The new moment belongs to the same part, so the order of frames is kept.</param>
    /// <param name="random">Random numbers.</param>
    public static TimeSpan SelectAnother(TimeSpan position, IReadOnlyCollection<TimeSpan> used, FrameRange range, int partCount, Random random)
    {
        var part = range.Length / Math.Max(1, partCount);
        var center = range.Clamp(position);
        var (start, end) = (range.Clamp(center - part / 2), range.Clamp(center + part / 2));

        return Enumerable.Range(0, CandidateCount)
            .Select(_ => start + (end - start) * random.NextDouble())
            .MaxBy(candidate => used.Append(position).Min(moment => (moment - candidate).Duration()));
    }
}
