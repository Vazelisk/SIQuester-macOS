using Avalonia.Media.Imaging;
using SkiaSharp;

namespace SIQuester.Mac.Services.Media;

/// <summary>
/// Loads images decoded to the required size and keeps recently used ones.
/// </summary>
/// <remarks>
/// Packages contain hundreds of photos: full-size bitmaps would take gigabytes of memory.
/// </remarks>
internal static class ThumbnailCache
{
    /// <summary>
    /// Maximum memory occupied by cached bitmaps.
    /// </summary>
    private const long MaxSize = 192L * 1024 * 1024;

    /// <summary>
    /// Number of images decoded at the same time.
    /// </summary>
    private static readonly int MaxWorkerCount = Math.Clamp(Environment.ProcessorCount / 2, 2, 6);

    /// <summary>
    /// Number of images downloaded at the same time. A server can be silent for a long time, and images of the package must not wait for it.
    /// </summary>
    private static readonly int MaxDownloadCount = MaxWorkerCount / 2;

    private static readonly System.Threading.Lock Sync = new();
    private static readonly Dictionary<Key, LinkedListNode<Entry>> Entries = [];
    private static readonly LinkedList<Entry> Usage = [];

    /// <summary>
    /// Requests that have not been finished yet.
    /// </summary>
    private static readonly Dictionary<Key, Request> Requests = [];

    /// <summary>
    /// Requests that have not been started yet. Cancelled ones are removed: after fast scrolling, visible images do not wait for those that have left the screen.
    /// </summary>
    private static readonly LinkedList<Request> Queue = [];

    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(20) };

    private static long _size;
    private static int _workerCount;
    private static int _downloadCount;

    private readonly record struct Key(string Path, long Length, DateTime Time, int Width)
    {
        /// <summary>
        /// Is the image located in the network.
        /// </summary>
        public bool IsLink => Length == 0;
    }

    private sealed record Entry(Key Key, Bitmap Bitmap, long Size);

    private sealed class Request(Key key)
    {
        public Key Key { get; } = key;

        public TaskCompletionSource<Bitmap?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// Number of controls that wait for the image.
        /// </summary>
        public int WaiterCount { get; set; }
    }

    /// <summary>
    /// Gets an image from a local file or from the network.
    /// </summary>
    /// <param name="uri">Local path or HTTP address.</param>
    /// <param name="width">Maximum image width in pixels. Smaller images are not enlarged.</param>
    /// <returns>Image or null if it cannot be loaded.</returns>
    public static async Task<Bitmap?> GetAsync(string uri, int width, CancellationToken cancellationToken = default)
    {
        if (!TryGetKey(uri, width, out var key))
        {
            return null;
        }

        if (TryGetCached(key) is { } cached)
        {
            return cached;
        }

        var request = AddRequest(key);

        try
        {
            return await request.Completion.Task.WaitAsync(cancellationToken);
        }
        finally
        {
            RemoveWaiter(request);
        }
    }

    private static Request AddRequest(Key key)
    {
        lock (Sync)
        {
            if (!Requests.TryGetValue(key, out var request))
            {
                Requests[key] = request = new Request(key);
                Queue.AddLast(request);
            }

            request.WaiterCount++;

            if (_workerCount < MaxWorkerCount)
            {
                _workerCount++;
                _ = Task.Run(ProcessQueueAsync);
            }

            return request;
        }
    }

    /// <summary>
    /// A request that nobody needs any more is not executed.
    /// </summary>
    private static void RemoveWaiter(Request request)
    {
        lock (Sync)
        {
            if (--request.WaiterCount == 0 && Queue.Remove(request))
            {
                Requests.Remove(request.Key);
            }
        }
    }

    private static async Task ProcessQueueAsync()
    {
        while (true)
        {
            Request request;

            lock (Sync)
            {
                var node = Queue.First;

                while (node is { Value.Key.IsLink: true } && _downloadCount == MaxDownloadCount)
                {
                    node = node.Next;
                }

                if (node == null)
                {
                    _workerCount--; // Remaining links are processed by the workers which are downloading now
                    return;
                }

                request = node.Value;
                Queue.Remove(node);
                _downloadCount += request.Key.IsLink ? 1 : 0;
            }

            var bitmap = await LoadAsync(request.Key).ConfigureAwait(false);

            lock (Sync)
            {
                Requests.Remove(request.Key);
                _downloadCount -= request.Key.IsLink ? 1 : 0;
            }

            request.Completion.SetResult(bitmap);
        }
    }

    private static bool TryGetKey(string uri, int width, out Key key)
    {
        if (uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            key = new Key(uri, 0, default, width);
            return true;
        }

        try
        {
            var file = new FileInfo(uri);

            if (file is { Exists: true, Length: > 0 })
            {
                key = new Key(uri, file.Length, file.LastWriteTimeUtc, width);
                return true;
            }
        }
        catch (Exception exc) when (exc is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
        }

        key = default;
        return false;
    }

    private static Bitmap? TryGetCached(Key key)
    {
        lock (Sync)
        {
            if (!Entries.TryGetValue(key, out var node))
            {
                return null;
            }

            Usage.Remove(node);
            Usage.AddFirst(node);
            return node.Value.Bitmap;
        }
    }

    private static async Task<Bitmap?> LoadAsync(Key key)
    {
        try
        {
            var bitmap = await DecodeAsync(key).ConfigureAwait(false);

            if (bitmap != null)
            {
                AddToCache(key, bitmap);
            }

            return bitmap;
        }
        catch (Exception exc)
        {
            FileLog.Write("Warning", nameof(ThumbnailCache), $"{Path.GetFileName(key.Path)}: {exc.Message}");
            return null;
        }
    }

    private static async Task<Bitmap?> DecodeAsync(Key key)
    {
        // The file is read completely and released at once, so it can be replaced or removed while it is shown
        var data = key.IsLink
            ? await HttpClient.GetByteArrayAsync(key.Path).ConfigureAwait(false)
            : await File.ReadAllBytesAsync(key.Path).ConfigureAwait(false);

        using var stream = new MemoryStream(data, false);
        using var codec = SKCodec.Create(stream);

        if (codec == null)
        {
            return null;
        }

        if (codec.EncodedOrigin is not (SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default))
        {
            return DecodeRotated(codec, key.Width);
        }

        return codec.Info.Width > key.Width
            ? Bitmap.DecodeToWidth(new MemoryStream(data, false), key.Width, BitmapInterpolationMode.HighQuality)
            : new Bitmap(new MemoryStream(data, false));
    }

    /// <summary>
    /// Decodes a photo made with a turned camera.
    /// </summary>
    private static Bitmap? DecodeRotated(SKCodec codec, int width)
    {
        var (sourceWidth, sourceHeight) = ImageOrientation.IsRotated(codec.EncodedOrigin)
            ? (codec.Info.Height, codec.Info.Width)
            : (codec.Info.Width, codec.Info.Height);

        var decoded = SKBitmap.Decode(codec);

        if (decoded == null)
        {
            return null;
        }

        using var bitmap = ImageOrientation.Apply(decoded, codec.EncodedOrigin);
        var targetWidth = Math.Min(sourceWidth, width);
        var targetHeight = Math.Max(1, (int)Math.Round((double)sourceHeight * targetWidth / sourceWidth));

        using var resized = bitmap.Resize(
            new SKImageInfo(targetWidth, targetHeight, bitmap.ColorType, bitmap.AlphaType),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

        using var data = resized?.Encode(SKEncodedImageFormat.Png, 100);
        return data == null ? null : new Bitmap(data.AsStream());
    }

    private static void AddToCache(Key key, Bitmap bitmap)
    {
        lock (Sync)
        {
            if (Entries.ContainsKey(key))
            {
                return;
            }

            var entry = new Entry(key, bitmap, 4L * bitmap.PixelSize.Width * bitmap.PixelSize.Height);
            Entries[key] = Usage.AddFirst(entry);
            _size += entry.Size;

            // Bitmaps are not disposed here: they can be still shown. The garbage collector releases them
            while (_size > MaxSize && Usage.Last is { } last && last.Value != entry)
            {
                Usage.RemoveLast();
                Entries.Remove(last.Value.Key);
                _size -= last.Value.Size;
            }
        }
    }

    /// <summary>
    /// Removes all images from the cache.
    /// </summary>
    public static void Clear()
    {
        lock (Sync)
        {
            Entries.Clear();
            Usage.Clear();
            _size = 0;
        }
    }
}
