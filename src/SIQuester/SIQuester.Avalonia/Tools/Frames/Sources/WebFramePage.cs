using Avalonia.Platform;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SIQuester.Mac.Tools.Frames.Sources;

/// <summary>
/// Time limits of the page which takes frames.
/// </summary>
internal sealed record WebFrameLimits
{
    /// <summary>
    /// Loading of the page. A browser of the user can be started for it.
    /// </summary>
    public TimeSpan Connection { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Opening of a video. The description of a big file can be at its end, and the file can be on a slow disk.
    /// </summary>
    public TimeSpan Opening { get; init; } = TimeSpan.FromSeconds(25);

    /// <summary>
    /// Taking of a frame.
    /// </summary>
    public TimeSpan Capture { get; init; } = TimeSpan.FromSeconds(15);
}

/// <summary>
/// Shows the page which takes frames: a small built-in view or a browser.
/// </summary>
internal interface IWebFrameHost
{
    /// <summary>
    /// Opens the page or loads it again.
    /// </summary>
    /// <returns>False if the page cannot be shown.</returns>
    bool Show(Uri address);

    /// <summary>
    /// The user has clicked the page, so it has got the keyboard focus.
    /// </summary>
    void OnActivated();
}

/// <summary>
/// Local page which opens videos and sends their frames.
/// </summary>
/// <remarks>
/// Video files are available only while the object exists.
/// The page can stop answering: the video is damaged, the browser tab has been closed. Every request has a time limit, so the tool never hangs.
/// </remarks>
internal sealed class WebFramePage : IDisposable
{
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Browsers slow down pages which are not visible, so time limits are longer for them.
    /// </summary>
    private const int HiddenSlowdown = 8;

    private const string ClosedText = "The page has been closed";

    /// <summary>
    /// The server accepts connections in the context in which it has been created. In a background thread it does not depend on the interface.
    /// </summary>
    private readonly LocalContentServer _server = Task.Run(static () => new LocalContentServer()).GetAwaiter().GetResult();

    private readonly LocalChannel _channel;
    private readonly IWebFrameHost _host;
    private readonly WebFrameLimits _limits;
    private readonly ConcurrentDictionary<int, Request> _requests = new();
    private readonly SemaphoreSlim _connecting = new(1, 1);

    private TaskCompletionSource _connection = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile string? _pageId;
    private volatile bool _isHidden;
    private volatile bool _isDisposed;
    private int _lastRequest;
    private int _lastSource;

    /// <summary>
    /// Waiting for an answer. A big picture comes in several parts.
    /// </summary>
    private sealed class Request
    {
        private readonly ConcurrentDictionary<int, string> _parts = new();

        public TaskCompletionSource<WebFrameMessage> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Add(WebFrameMessage message)
        {
            if (message.Type == "frame" && message.Count > 1)
            {
                _parts[message.Part] = message.Data ?? "";

                if (_parts.Count < message.Count)
                {
                    return;
                }

                message = message with { Data = string.Concat(_parts.OrderBy(part => part.Key).Select(part => part.Value)) };
            }

            Completion.TrySetResult(message);
        }
    }

    /// <summary>
    /// Page address.
    /// </summary>
    public Uri Address { get; }

    /// <summary>
    /// Is the page opened and ready for commands.
    /// </summary>
    public bool IsConnected => _pageId != null;

    /// <summary>
    /// Number of loadings of the page. After a new loading all videos must be opened again.
    /// </summary>
    public int Session { get; private set; }

    /// <param name="host">Shows the page.</param>
    /// <param name="limits">Time limits.</param>
    public WebFramePage(IWebFrameHost host, WebFrameLimits? limits = null)
    {
        _host = host;
        _limits = limits ?? new WebFrameLimits();
        _channel = _server.CreateChannel();
        _channel.MessageReceived += OnMessage;
        Address = new Uri(_server.AddPage("frames", CreateHtml()));
    }

    private string CreateHtml()
    {
        var closedHint = Loc.T("Окно «Кадры из видео» закрыто в SIQuester. Эту вкладку можно закрыть", "The \"Frames from video\" window has been closed in SIQuester. This tab can be closed");
        var options = JsonSerializer.Serialize(new { eventsUrl = _channel.EventsUrl, postUrl = _channel.PostUrl, closedHint });

        return ReadAsset("frames.html")
            .Replace("{{language}}", Loc.T("ru", "en"))
            .Replace("{{nonce}}", Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)))
            .Replace("{{title}}", WebUtility.HtmlEncode(Loc.T("Кадры для SIQuester", "Frames for SIQuester")))
            .Replace("{{hint}}", WebUtility.HtmlEncode(Loc.T(
                "SIQuester берёт кадры из видео на этой странице. Не закрывайте вкладку, пока работаете с фильмами, и вернитесь в окно SIQuester",
                "SIQuester takes frames from the video on this page. Do not close the tab while you are working with films and return to the SIQuester window")))
            .Replace("{{script}}", ReadAsset("frames.js").Replace("/*options*/", options));
    }

    private static string ReadAsset(string name)
    {
        using var reader = new StreamReader(AssetLoader.Open(new Uri($"avares://SIQuester/Assets/Player/{name}")), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Processes a message of the page. Called in a background thread.
    /// </summary>
    private void OnMessage(string text)
    {
        WebFrameMessage? message;

        try
        {
            message = WebFrameMessage.Parse(text);
        }
        catch (JsonException exc)
        {
            FileLog.Write("Warning", nameof(WebFramePage), exc.Message);
            return;
        }

        switch (message?.Type)
        {
            case "ready":
                // Videos opened by the previous page do not exist any more
                FailRequests();
                FileLog.Write("Information", nameof(WebFramePage), message.UserAgent ?? "");
                Session++;
                _isHidden = message.IsHidden;
                _pageId = message.Page ?? "";
                _connection.TrySetResult();
                break;

            case "visibility":
                _isHidden = message.IsHidden;
                break;

            case "closed" when message.Page == _pageId:
                Disconnect();
                break;

            case "activated":
                _host.OnActivated();
                break;

            case "opened" or "frame" or "failed" when _requests.TryGetValue(message.Request, out var request):
                request.Add(message);
                break;
        }
    }

    /// <summary>
    /// Forgets the current page. It will be opened again when it is necessary.
    /// </summary>
    public void Disconnect()
    {
        _pageId = null;
        _connection = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        FailRequests();
    }

    private void FailRequests()
    {
        foreach (var request in _requests.Values)
        {
            request.Completion.TrySetException(new FrameSourceException(FrameSourceProblem.NoAnswer, ClosedText));
        }
    }

    /// <summary>
    /// Waits for the page. Opens it if it is not opened yet.
    /// </summary>
    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        await _connecting.WaitAsync(cancellationToken);

        try
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            if (IsConnected)
            {
                return;
            }

            var connection = _connection.Task;

            if (!_host.Show(Address))
            {
                throw new FrameSourceException(FrameSourceProblem.NoEngine, "There is no web view");
            }

            try
            {
                await WaitAsync(connection, _limits.Connection, cancellationToken);
            }
            catch (TimeoutException exc)
            {
                throw new FrameSourceException(FrameSourceProblem.NoEngine, "The page does not answer", exc);
            }
        }
        finally
        {
            _connecting.Release();
        }
    }

    /// <summary>
    /// Opens the video in the page.
    /// </summary>
    /// <returns>Identifier of the video and its description.</returns>
    public async Task<(int Source, WebFrameMessage Answer)> OpenAsync(string path, CancellationToken cancellationToken)
    {
        var source = Interlocked.Increment(ref _lastSource);

        try
        {
            return (source, await SendAsync(new WebFrameCommand("open", source) { Url = _server.AddFile(path) }, _limits.Opening, cancellationToken));
        }
        catch
        {
            Close(source);
            throw;
        }
    }

    /// <summary>
    /// Takes a frame.
    /// </summary>
    public Task<WebFrameMessage> CaptureAsync(int source, TimeSpan position, int maxSize, double quality, CancellationToken cancellationToken) =>
        SendAsync(new WebFrameCommand("capture", source) { Time = position.TotalSeconds, MaxSize = maxSize, Quality = quality }, _limits.Capture, cancellationToken);

    /// <summary>
    /// Closes the video.
    /// </summary>
    public void Close(int source)
    {
        if (!_isDisposed && _pageId is { } page)
        {
            _channel.Send(WebFrameMessage.Serialize(new WebFrameCommand("close", source) { Page = page }));
        }
    }

    private async Task<WebFrameMessage> SendAsync(WebFrameCommand command, TimeSpan timeLimit, CancellationToken cancellationToken)
    {
        var id = Interlocked.Increment(ref _lastRequest);
        var request = _requests[id] = new Request();

        try
        {
            var page = _pageId ?? throw new FrameSourceException(FrameSourceProblem.NoAnswer, ClosedText);
            _channel.Send(WebFrameMessage.Serialize(command with { Request = id, Page = page }));
            await WaitAsync(request.Completion.Task, timeLimit, cancellationToken);
        }
        catch (TimeoutException exc)
        {
            // The page is probably stuck, so it is loaded again before the next command
            Disconnect();
            throw new FrameSourceException(FrameSourceProblem.NoAnswer, $"The page has not answered in {timeLimit}", exc);
        }
        finally
        {
            _requests.TryRemove(id, out _);
        }

        var answer = await request.Completion.Task;

        if (answer.Type == "failed")
        {
            // Code 4 of a media element means that the format is not supported, 3 - decoding error, 2 - reading error
            throw new FrameSourceException(answer.Code == 4 ? FrameSourceProblem.UnknownFormat : FrameSourceProblem.Broken, answer.Message ?? "");
        }

        return answer;
    }

    private async Task WaitAsync(Task task, TimeSpan timeLimit, CancellationToken cancellationToken)
    {
        var rest = timeLimit;

        while (!task.IsCompleted)
        {
            if (rest <= TimeSpan.Zero)
            {
                throw new TimeoutException();
            }

            var isHidden = _isHidden;
            await Task.WhenAny(task, Task.Delay(rest < Tick ? rest : Tick, cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            rest -= isHidden ? Tick / HiddenSlowdown : Tick;
        }

        await task;
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _channel.MessageReceived -= OnMessage;
        FailRequests();
        _channel.Dispose();
        _server.Dispose();
    }
}
