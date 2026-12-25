using Avalonia.Threading;
using SIQuester.Mac.Services;
using System.Globalization;
using System.Net;
using System.Text.Json;

namespace SIQuester.Mac.Views.Editors;

/// <summary>
/// Defines states of the player page.
/// </summary>
internal enum MediaPlayerState
{
    /// <summary>
    /// The page is being loaded.
    /// </summary>
    Opening,

    /// <summary>
    /// The file is opened and can be played.
    /// </summary>
    Ready,

    /// <summary>
    /// The file has been played to the end.
    /// </summary>
    Ended,

    /// <summary>
    /// The browser engine cannot play the file.
    /// </summary>
    Failed
}

/// <summary>
/// Publishes a local page which plays a file and tracks its state.
/// </summary>
/// <remarks>
/// The session knows nothing about the control which shows the page, so it can be tested without a browser.
/// The page works offline: the file is provided by the local server.
/// </remarks>
internal sealed class MediaPlayerSession : IDisposable
{
    private readonly LocalContentServer _server;
    private readonly LocalChannel _channel;
    private readonly string _pageName = $"player-{Guid.NewGuid():N}";
    private bool _isDisposed;

    /// <summary>
    /// Address of the page.
    /// </summary>
    public Uri PageUrl { get; }

    /// <summary>
    /// Address of the played file.
    /// </summary>
    public string SourceUrl { get; }

    public MediaPlayerState State { get; private set; }

    /// <summary>
    /// Duration of the file. Zero until it is known.
    /// </summary>
    public TimeSpan Duration { get; private set; }

    /// <summary>
    /// Raised in the UI thread when the state is changed.
    /// </summary>
    public event Action? StateChanged;

    /// <summary>
    /// Raised in the UI thread when Escape is pressed inside the page: a web view does not pass the key to the window.
    /// </summary>
    public event Action? CloseRequested;

    /// <summary>
    /// Creates a page for the file.
    /// </summary>
    /// <param name="source">Local path or web address.</param>
    /// <param name="isVideo">Is it a video.</param>
    /// <param name="server">Server which provides the page.</param>
    public MediaPlayerSession(string source, bool isVideo, LocalContentServer? server = null)
    {
        _server = server ?? LocalContentServer.Instance;
        _channel = _server.CreateChannel();
        _channel.MessageReceived += OnMessage;

        SourceUrl = IsWebAddress(source) ? source : _server.AddFile(source);
        PageUrl = new Uri(_server.AddPage(_pageName, CreatePage(isVideo)));
    }

    private static bool IsWebAddress(string source) =>
        source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || source.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    private string CreatePage(bool isVideo)
    {
        var tag = isVideo ? "video" : "audio";

        // Only the played file and messages to the application are allowed
        var policy = $"default-src 'none'; media-src {new Uri(SourceUrl).GetLeftPart(UriPartial.Authority)}; connect-src {_server.BaseUrl}; style-src 'unsafe-inline'; script-src 'unsafe-inline'";

        return $$"""
            <!DOCTYPE html>
            <html>
            <head>
            <meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="{{policy}}">
            <style>
            html, body { height: 100%; margin: 0; background: #1b1b1b; overflow: hidden; }
            body { display: flex; align-items: center; justify-content: center; }
            video { width: 100%; height: 100%; outline: none; }
            audio { width: 92%; outline: none; }
            </style>
            </head>
            <body>
            <{{tag}} id="media" controls autoplay playsinline src="{{WebUtility.HtmlEncode(SourceUrl)}}"></{{tag}}>
            <script>
            const media = document.getElementById('media');
            const post = message => fetch({{JsonSerializer.Serialize(_channel.PostUrl)}}, { method: 'POST', body: JSON.stringify(message) }).catch(() => { });

            media.addEventListener('loadedmetadata', () => post({ type: 'ready', duration: isFinite(media.duration) ? media.duration : 0 }));
            media.addEventListener('error', () => post({ type: 'error', code: media.error ? media.error.code : 0 }));
            media.addEventListener('ended', () => post({ type: 'ended' }));

            // Starting can be forbidden until the first click, controls are always available
            media.play().catch(() => { });

            document.addEventListener('keydown', e => {
                if (e.key === 'Escape') {
                    post({ type: 'close' });
                } else if (e.key === ' ' && e.target !== media) {
                    e.preventDefault();
                    media.paused ? media.play().catch(() => { }) : media.pause();
                }
            });

            new EventSource({{JsonSerializer.Serialize(_channel.EventsUrl)}}).onmessage = e => {
                if (JSON.parse(e.data).type === 'stop') {
                    media.pause();
                    media.removeAttribute('src');
                    media.load();
                }
            };
            </script>
            </body>
            </html>
            """;
    }

    /// <summary>
    /// Processes a message of the page. Called in a background thread.
    /// </summary>
    private void OnMessage(string message)
    {
        try
        {
            using var json = JsonDocument.Parse(message);
            var root = json.RootElement;

            switch (root.GetProperty("type").GetString())
            {
                case "ready":
                    var duration = TimeSpan.FromSeconds(root.GetProperty("duration").GetDouble());
                    Report(MediaPlayerState.Ready, duration);
                    break;

                case "ended":
                    Report(MediaPlayerState.Ended);
                    break;

                case "error":
                    FileLog.Write("Warning", nameof(MediaPlayerSession), string.Create(CultureInfo.InvariantCulture, $"{Path.GetExtension(SourceUrl)}: {root.GetProperty("code").GetInt32()}"));
                    Report(MediaPlayerState.Failed);
                    break;

                case "close":
                    Dispatcher.UIThread.Post(() => CloseRequested?.Invoke());
                    break;
            }
        }
        catch (Exception exc) when (exc is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {
            FileLog.Write("Warning", nameof(MediaPlayerSession), exc.Message);
        }
    }

    private void Report(MediaPlayerState state, TimeSpan? duration = null) => Dispatcher.UIThread.Post(() =>
    {
        // Clearing of the source when the playback is stopped is reported as an error too
        if (_isDisposed)
        {
            return;
        }

        State = state;
        Duration = duration ?? Duration;
        StateChanged?.Invoke();
    });

    /// <summary>
    /// Marks the file as impossible to play: there is no browser engine or it does not answer.
    /// </summary>
    public void Fail()
    {
        State = MediaPlayerState.Failed;
        StateChanged?.Invoke();
    }

    /// <summary>
    /// Stops the playback and removes the page.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _channel.Send("""{"type":"stop"}""");
        _channel.Dispose();
        _server.RemovePage(_pageName);
    }
}
