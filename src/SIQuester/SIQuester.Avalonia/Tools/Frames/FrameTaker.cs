using SIQuester.Mac.Tools.Frames.Sources;
using SkiaSharp;

namespace SIQuester.Mac.Tools.Frames;

/// <summary>
/// Picture taken from a film.
/// </summary>
/// <param name="Time">Time of the frame.</param>
/// <param name="Path">Path to the JPEG file.</param>
/// <param name="Length">File size in bytes.</param>
/// <param name="Width">Width in pixels.</param>
/// <param name="Height">Height in pixels.</param>
/// <param name="Look">Reduced copy which is used to compare pictures.</param>
internal sealed record TakenFrame(TimeSpan Time, string Path, long Length, int Width, int Height, FrameLook Look);

/// <summary>
/// Takes frames of one film: selects moments, skips empty and repeated pictures, cuts black bars.
/// </summary>
/// <param name="storage">Place for pictures.</param>
/// <param name="random">Random numbers.</param>
internal sealed class FrameTaker(FrameStorage storage, Random random)
{
    /// <summary>
    /// Number of attempts to find a better frame nearby.
    /// </summary>
    private const int NeighbourCount = 5;

    /// <summary>
    /// Bars are looked for in reduced frames.
    /// </summary>
    private const int BarFrameSize = 960;

    /// <summary>
    /// Places of frames in which bars are looked for.
    /// </summary>
    private static readonly double[] BarPlaces = [0.24, 0.51, 0.77];

    private readonly Lock _lock = new();
    private readonly List<TimeSpan> _shown = [];
    private readonly SemaphoreSlim _barSearch = new(1, 1);
    private int _selectionCount;
    private bool _areBarsKnown;
    private SKRect? _area;

    /// <summary>
    /// Takes frames from the whole film.
    /// </summary>
    /// <param name="source">Film.</param>
    /// <param name="settings">Settings.</param>
    /// <param name="onTaken">Receives the index of a frame and the frame. Called from background threads.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of frames that could not be taken: a part of the file is damaged.</returns>
    /// <exception cref="FrameSourceException">There are no frames at all.</exception>
    public async Task<int> SelectAsync(IFrameSource source, FrameSettings settings, Action<int, TakenFrame> onTaken, CancellationToken cancellationToken)
    {
        var range = GetRange(source, settings);
        IReadOnlyList<TimeSpan> positions;

        lock (_lock)
        {
            positions = FramePositions.Select(range, settings.Count, settings.Distribution, random, _selectionCount++);
        }

        var looks = new FrameLook?[positions.Count];
        FrameSourceException? problem = null;

        await Parallel.ForEachAsync(
            positions.Index(),
            new ParallelOptions { MaxDegreeOfParallelism = source.Parallelism, CancellationToken = cancellationToken },
            async (item, token) =>
            {
                try
                {
                    var frame = await TakeSuitableAsync(source, item.Item, range, settings, () => looks.OfType<FrameLook>(), token);
                    looks[item.Index] = frame.Look;
                    onTaken(item.Index, frame);
                }
                catch (FrameSourceException exc) when (exc.Problem == FrameSourceProblem.Broken)
                {
                    problem = exc;
                }
            });

        var lostCount = looks.Count(look => look == null);
        return lostCount < looks.Length ? lostCount : throw problem!;
    }

    /// <summary>
    /// Takes another frame instead of the one which the user does not like.
    /// </summary>
    /// <param name="source">Film.</param>
    /// <param name="settings">Settings.</param>
    /// <param name="position">Moment of the replaced frame.</param>
    /// <param name="others">All current frames of the film.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task<TakenFrame> TakeAnotherAsync(IFrameSource source, FrameSettings settings, TimeSpan position, IReadOnlyCollection<TakenFrame> others, CancellationToken cancellationToken)
    {
        var range = GetRange(source, settings);
        TimeSpan another;

        lock (_lock)
        {
            another = FramePositions.SelectAnother(position, [.. _shown, .. others.Select(frame => frame.Time)], range, settings.Count, random);
        }

        return TakeSuitableAsync(source, another, range, settings, () => others.Select(frame => frame.Look), cancellationToken);
    }

    /// <summary>
    /// Takes the frame selected by the user.
    /// </summary>
    public async Task<TakenFrame> TakeAsync(IFrameSource source, FrameSettings settings, TimeSpan position, CancellationToken cancellationToken)
    {
        await FindBarsAsync(source, settings, cancellationToken);
        return Save(await TakeCoreAsync(source, position, settings.CutBars, settings.Format, cancellationToken));
    }

    /// <summary>
    /// Takes small pictures for the user to choose from. Empty frames are skipped.
    /// </summary>
    /// <param name="source">Film.</param>
    /// <param name="settings">Settings.</param>
    /// <param name="count">Number of pictures.</param>
    /// <param name="distribution">Distribution of moments.</param>
    /// <param name="format">Format of pictures.</param>
    /// <param name="onTaken">Receives pictures. Called from background threads.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task SelectSmallAsync(
        IFrameSource source,
        FrameSettings settings,
        int count,
        FrameDistribution distribution,
        FrameFormat format,
        Action<TakenFrame> onTaken,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<TimeSpan> positions;

        lock (_lock)
        {
            positions = FramePositions.Select(GetRange(source, settings), count, distribution, random);
        }

        await FindBarsAsync(source, settings, cancellationToken);

        await Parallel.ForEachAsync(
            positions,
            new ParallelOptions { MaxDegreeOfParallelism = source.Parallelism, CancellationToken = cancellationToken },
            async (position, token) =>
            {
                try
                {
                    var frame = await TakeCoreAsync(source, position, settings.CutBars, format, token);

                    if (!frame.Picture.Look.IsBlank)
                    {
                        onTaken(CreateFile(frame));
                    }
                }
                catch (FrameSourceException exc) when (exc.Problem == FrameSourceProblem.Broken)
                {
                    // Other parts of the film can be undamaged
                }
            });
    }

    private static FrameRange GetRange(IFrameSource source, FrameSettings settings) => FrameRange.Create(source.Info.Duration, settings.SkipStart, settings.SkipEnd);

    /// <summary>
    /// Takes a frame with a content which differs from other frames. If there is no such frame nearby, the best of them is used.
    /// </summary>
    private async Task<TakenFrame> TakeSuitableAsync(
        IFrameSource source,
        TimeSpan position,
        FrameRange range,
        FrameSettings settings,
        Func<IEnumerable<FrameLook>> getOthers,
        CancellationToken cancellationToken)
    {
        await FindBarsAsync(source, settings, cancellationToken);

        (TimeSpan Time, EncodedFrame Picture)? best = null;
        FrameSourceException? problem = null;

        foreach (var moment in FramePositions.GetNeighbours(position, range, settings.Count, NeighbourCount).Prepend(position))
        {
            try
            {
                var frame = await TakeCoreAsync(source, moment, settings.CutBars, settings.Format, cancellationToken);

                if (!frame.Picture.Look.IsBlank && !getOthers().Any(frame.Picture.Look.IsSimilar))
                {
                    return Save(frame);
                }

                if (best == null || frame.Picture.Look.Contrast > best.Value.Picture.Look.Contrast)
                {
                    best = frame;
                }
            }
            catch (FrameSourceException exc) when (exc.Problem == FrameSourceProblem.Broken)
            {
                problem = exc;
            }
        }

        return best is { } result ? Save(result) : throw problem!;
    }

    private async Task<(TimeSpan Time, EncodedFrame Picture)> TakeCoreAsync(IFrameSource source, TimeSpan position, bool cutBars, FrameFormat format, CancellationToken cancellationToken)
    {
        var picture = await source.CaptureAsync(position, format.MaxSize, cancellationToken);

        return (picture.Time, await Task.Run(
            () =>
            {
                try
                {
                    using var bitmap = FrameEncoder.Decode(picture.Data);
                    return FrameEncoder.Encode(bitmap, cutBars ? _area : null, format);
                }
                catch (InvalidDataException exc)
                {
                    throw new FrameSourceException(FrameSourceProblem.Broken, exc.Message, exc);
                }
            },
            cancellationToken));
    }

    private TakenFrame Save((TimeSpan Time, EncodedFrame Picture) frame)
    {
        lock (_lock)
        {
            _shown.Add(frame.Time);
        }

        return CreateFile(frame);
    }

    private TakenFrame CreateFile((TimeSpan Time, EncodedFrame Picture) frame) =>
        new(frame.Time, storage.Save(frame.Picture.Data), frame.Picture.Data.Length, frame.Picture.Width, frame.Picture.Height, frame.Picture.Look);

    /// <summary>
    /// Finds black bars. All frames of a film are cut in the same way.
    /// </summary>
    private async Task FindBarsAsync(IFrameSource source, FrameSettings settings, CancellationToken cancellationToken)
    {
        if (!settings.CutBars || _areBarsKnown)
        {
            return;
        }

        await _barSearch.WaitAsync(cancellationToken);

        try
        {
            if (_areBarsKnown)
            {
                return;
            }

            var range = GetRange(source, settings);
            var frames = new List<FramePicture>();

            foreach (var place in BarPlaces)
            {
                try
                {
                    frames.Add(await source.CaptureAsync(range.Start + range.Length * place, BarFrameSize, cancellationToken));
                }
                catch (FrameSourceException exc) when (exc.Problem == FrameSourceProblem.Broken)
                {
                    // Other parts of the film can be undamaged
                }
            }

            _area = await Task.Run(() => FindBars(frames), cancellationToken);
            _areBarsKnown = true;
        }
        finally
        {
            _barSearch.Release();
        }
    }

    private static SKRect? FindBars(IEnumerable<FramePicture> frames)
    {
        var bitmaps = new List<SKBitmap>();

        try
        {
            bitmaps.AddRange(frames.Select(frame => FrameEncoder.Decode(frame.Data)));
            return BlackBars.Find(bitmaps);
        }
        catch (InvalidDataException)
        {
            return null;
        }
        finally
        {
            bitmaps.ForEach(bitmap => bitmap.Dispose());
        }
    }
}
