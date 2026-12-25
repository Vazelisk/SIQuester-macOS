using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

namespace SIQuester.Mac.Services;

/// <summary>
/// Minimal HTTP server which serves package media and the question player page to an embedded web view or to an external browser.
/// </summary>
/// <remarks>
/// WebKit does not play media from arbitrary local files and requires byte ranges for audio and video, so a loopback server is used.
/// Security:
/// <list type="bullet">
/// <item>the server listens on the loopback interface only;</item>
/// <item>every URL contains a random token, so other local pages cannot guess it;</item>
/// <item>only explicitly registered files and the folders passed to <see cref="AddFolder" /> are available;</item>
/// <item>the Host header is checked, which blocks DNS rebinding.</item>
/// </list>
/// </remarks>
internal sealed class LocalContentServer : IDisposable
{
    private const int MaxHeaderLength = 32 * 1024;
    private const int MaxBodyLength = 1024 * 1024;

    private static readonly Lazy<LocalContentServer> Shared = new(() => new LocalContentServer());

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".htm"] = "text/html; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".txt"] = "text/plain; charset=utf-8",
        [".svg"] = "image/svg+xml",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpe"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".bmp"] = "image/bmp",
        [".webp"] = "image/webp",
        [".avif"] = "image/avif",
        [".ico"] = "image/x-icon",
        [".mp3"] = "audio/mpeg",
        [".m4a"] = "audio/mp4",
        [".aac"] = "audio/aac",
        [".wav"] = "audio/wav",
        [".ogg"] = "audio/ogg",
        [".oga"] = "audio/ogg",
        [".opus"] = "audio/ogg",
        [".flac"] = "audio/flac",
        [".mp4"] = "video/mp4",
        [".m4v"] = "video/mp4",
        [".mov"] = "video/quicktime",
        [".webm"] = "video/webm",
        [".ogv"] = "video/ogg",
        [".avi"] = "video/x-msvideo",
        [".ttf"] = "font/ttf",
        [".woff"] = "font/woff",
        [".woff2"] = "font/woff2",
    };

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly string _token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    private readonly ConcurrentDictionary<string, string> _files = new();
    private readonly ConcurrentDictionary<string, string> _fileIds = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _folders = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _pages = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, LocalChannel> _channels = new(StringComparer.Ordinal);

    /// <summary>
    /// Shared server instance. Started on first use.
    /// </summary>
    public static LocalContentServer Instance => Shared.Value;

    /// <summary>
    /// Stops the shared server if it has been started.
    /// </summary>
    public static void Shutdown()
    {
        if (Shared.IsValueCreated)
        {
            Shared.Value.Dispose();
        }
    }

    public int Port { get; }

    /// <summary>
    /// Base address with the session token. Ends with a slash.
    /// </summary>
    public string BaseUrl { get; }

    public LocalContentServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        BaseUrl = $"http://127.0.0.1:{Port}/{_token}/";
        _ = Task.Run(AcceptAsync); // Must not depend on the thread which creates the server
    }

    /// <summary>
    /// Makes the file available and returns its URL.
    /// </summary>
    public string AddFile(string path)
    {
        var fullPath = Path.GetFullPath(path);

        // The extension is kept: WebKit uses it for formats it cannot detect by content
        var id = _fileIds.GetOrAdd(fullPath, static p => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12)) + Path.GetExtension(p).ToLowerInvariant());
        _files[id] = fullPath;
        return $"{BaseUrl}file/{Uri.EscapeDataString(id)}";
    }

    /// <summary>
    /// Makes the folder available under the provided name and returns its URL with a trailing slash.
    /// </summary>
    public string AddFolder(string name, string path)
    {
        _folders[name] = Path.GetFullPath(path);
        return $"{BaseUrl}{name}/";
    }

    /// <summary>
    /// Publishes an HTML page and returns its URL.
    /// </summary>
    public string AddPage(string name, string html)
    {
        _pages[name] = html;
        return $"{BaseUrl}page/{Uri.EscapeDataString(name)}";
    }

    public void RemovePage(string name) => _pages.TryRemove(name, out _);

    /// <summary>
    /// Creates a two-way message channel: the page listens to <see cref="LocalChannel.EventsUrl" /> (server-sent events)
    /// and posts its messages to <see cref="LocalChannel.PostUrl" />.
    /// </summary>
    public LocalChannel CreateChannel()
    {
        var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
        var channel = new LocalChannel(id, $"{BaseUrl}events/{id}", $"{BaseUrl}post/{id}", c => _channels.TryRemove(c, out _));
        _channels[id] = channel;
        return channel;
    }

    private async Task AcceptAsync()
    {
        while (!_cancellation.IsCancellationRequested)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(_cancellation.Token);
                _ = Task.Run(() => HandleClientAsync(client));
            }
            catch (Exception exc) when (exc is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException exc)
            {
                FileLog.Write("Warning", nameof(LocalContentServer), exc.Message);
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.NoDelay = true;
                await using var stream = client.GetStream();
                var request = await ReadRequestAsync(stream);

                if (request != null)
                {
                    await HandleRequestAsync(stream, request);
                }
            }
            catch (Exception exc) when (exc is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // The browser closed the connection: usual thing when media is sought
            }
            catch (Exception exc)
            {
                FileLog.Write("Error", nameof(LocalContentServer), exc.ToString());
            }
        }
    }

    private sealed record Request(string Method, string Path, Dictionary<string, string> Headers, byte[] Body);

    private async Task<Request?> ReadRequestAsync(NetworkStream stream)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cancellation.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        var buffer = new byte[MaxHeaderLength];
        var length = 0;
        int headerEnd;

        while ((headerEnd = buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8)) == -1)
        {
            if (length == buffer.Length)
            {
                return null;
            }

            var read = await stream.ReadAsync(buffer.AsMemory(length), timeout.Token);

            if (read == 0)
            {
                return null;
            }

            length += read;
        }

        var lines = Encoding.ASCII.GetString(buffer, 0, headerEnd).Split("\r\n");
        var requestLine = lines[0].Split(' ');

        if (requestLine.Length != 3)
        {
            return null;
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in lines.Skip(1))
        {
            var separator = line.IndexOf(':');

            if (separator > 0)
            {
                headers[line[..separator].Trim()] = line[(separator + 1)..].Trim();
            }
        }

        var body = Array.Empty<byte>();

        if (headers.TryGetValue("Content-Length", out var bodyLengthText)
            && int.TryParse(bodyLengthText, CultureInfo.InvariantCulture, out var bodyLength)
            && bodyLength > 0)
        {
            if (bodyLength > MaxBodyLength)
            {
                return null;
            }

            body = new byte[bodyLength];
            var available = Math.Min(length - headerEnd - 4, bodyLength);
            buffer.AsSpan(headerEnd + 4, available).CopyTo(body);
            await stream.ReadExactlyAsync(body.AsMemory(available), timeout.Token);
        }

        return new Request(requestLine[0], requestLine[1], headers, body);
    }

    private async Task HandleRequestAsync(NetworkStream stream, Request request)
    {
        if (!request.Headers.TryGetValue("Host", out var host) || host != $"127.0.0.1:{Port}")
        {
            await SendStatusAsync(stream, 403, "Forbidden");
            return;
        }

        var path = request.Path.Split('?', '#')[0];
        var prefix = $"/{_token}/";

        if (!path.StartsWith(prefix, StringComparison.Ordinal))
        {
            await SendStatusAsync(stream, 404, "Not Found");
            return;
        }

        var segments = path[prefix.Length..].Split('/', 2);

        if (segments.Length != 2)
        {
            await SendStatusAsync(stream, 404, "Not Found");
            return;
        }

        var (area, name) = (segments[0], Uri.UnescapeDataString(segments[1]));

        if (request.Method == "POST")
        {
            if (area == "post" && _channels.TryGetValue(name, out var postChannel))
            {
                postChannel.OnMessage(Encoding.UTF8.GetString(request.Body));
                await SendStatusAsync(stream, 204, "No Content");
            }
            else
            {
                await SendStatusAsync(stream, 404, "Not Found");
            }

            return;
        }

        if (request.Method is not ("GET" or "HEAD"))
        {
            await SendStatusAsync(stream, 405, "Method Not Allowed");
            return;
        }

        switch (area)
        {
            case "file" when _files.TryGetValue(name, out var file):
                await SendFileAsync(stream, request, file);
                return;

            case "page" when _pages.TryGetValue(name, out var html):
                await SendBytesAsync(stream, request, Encoding.UTF8.GetBytes(html), ContentTypes[".html"]);
                return;

            case "events" when _channels.TryGetValue(name, out var channel):
                await SendEventsAsync(stream, channel);
                return;

            default:
                if (_folders.TryGetValue(area, out var folder) && TryGetFolderFile(folder, name, out var folderFile))
                {
                    await SendFileAsync(stream, request, folderFile);
                    return;
                }

                await SendStatusAsync(stream, 404, "Not Found");
                return;
        }
    }

    private static bool TryGetFolderFile(string folder, string name, out string file)
    {
        file = Path.GetFullPath(Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar)));
        return file.StartsWith(folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(file);
    }

    private static async Task SendFileAsync(NetworkStream stream, Request request, string file)
    {
        if (!File.Exists(file))
        {
            await SendStatusAsync(stream, 404, "Not Found");
            return;
        }

        await using var content = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, true);

        if (!ContentTypes.TryGetValue(Path.GetExtension(file), out var contentType))
        {
            contentType = "application/octet-stream";
        }

        var total = content.Length;
        var (start, end) = (0L, total - 1);
        var isPartial = false;

        if (request.Headers.TryGetValue("Range", out var range))
        {
            if (!TryParseRange(range, total, out start, out end))
            {
                await WriteHeadersAsync(stream, 416, "Range Not Satisfiable", contentType, 0, $"Content-Range: bytes */{total}\r\n");
                return;
            }

            isPartial = true;
        }

        var length = total == 0 ? 0 : end - start + 1;

        await WriteHeadersAsync(
            stream,
            isPartial ? 206 : 200,
            isPartial ? "Partial Content" : "OK",
            contentType,
            length,
            "Accept-Ranges: bytes\r\n" + (isPartial ? $"Content-Range: bytes {start}-{end}/{total}\r\n" : ""));

        if (request.Method == "HEAD" || length == 0)
        {
            return;
        }

        content.Position = start;
        var buffer = new byte[64 * 1024];

        while (length > 0)
        {
            var read = await content.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, length)));

            if (read == 0)
            {
                break;
            }

            await stream.WriteAsync(buffer.AsMemory(0, read));
            length -= read;
        }
    }

    /// <summary>
    /// Parses a single range: "bytes=0-99", "bytes=100-", "bytes=-100".
    /// </summary>
    internal static bool TryParseRange(string range, long total, out long start, out long end)
    {
        (start, end) = (0, total - 1);

        if (!range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase) || range.Contains(','))
        {
            return false;
        }

        var parts = range["bytes=".Length..].Split('-');

        if (parts.Length != 2)
        {
            return false;
        }

        var hasStart = long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first);
        var hasEnd = long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var last);

        if (hasStart)
        {
            start = first;
            end = hasEnd ? Math.Min(last, total - 1) : total - 1;
        }
        else if (hasEnd && last > 0)
        {
            start = Math.Max(0, total - last);
        }
        else
        {
            return false;
        }

        return start <= end && start < total;
    }

    private async Task SendEventsAsync(NetworkStream stream, LocalChannel channel)
    {
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream; charset=utf-8\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n: ok\n\n"));

        using var disconnection = CancellationTokenSource.CreateLinkedTokenSource(_cancellation.Token);
        _ = WaitForDisconnectionAsync(stream, disconnection);

        await foreach (var message in channel.ReadAllAsync(disconnection.Token))
        {
            // JSON messages have no line breaks, but the format requires to prefix every line anyway
            var text = "data: " + message.ReplaceLineEndings("\ndata: ") + "\n\n";
            await stream.WriteAsync(Encoding.UTF8.GetBytes(text));
            await stream.FlushAsync();
        }
    }

    /// <summary>
    /// Stops sending events when the page is closed or reloaded: the old connection must not take messages of the new one.
    /// </summary>
    private static async Task WaitForDisconnectionAsync(NetworkStream stream, CancellationTokenSource disconnection)
    {
        try
        {
            // The page sends nothing after its request, so reading ends only together with the connection
            _ = await stream.ReadAsync(new byte[1], disconnection.Token);
            await disconnection.CancelAsync();
        }
        catch (Exception exc) when (exc is IOException or OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    private static async Task SendBytesAsync(NetworkStream stream, Request request, byte[] content, string contentType)
    {
        await WriteHeadersAsync(stream, 200, "OK", contentType, content.Length);

        if (request.Method != "HEAD")
        {
            await stream.WriteAsync(content);
        }
    }

    private static Task SendStatusAsync(NetworkStream stream, int code, string reason) => WriteHeadersAsync(stream, code, reason, "text/plain", 0);

    private static async Task WriteHeadersAsync(NetworkStream stream, int code, string reason, string contentType, long length, string extra = "") =>
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {code} {reason}\r\nContent-Type: {contentType}\r\nContent-Length: {length.ToString(CultureInfo.InvariantCulture)}\r\n" +
            $"Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n{extra}Connection: close\r\n\r\n"));

    public void Dispose()
    {
        _cancellation.Cancel();
        _listener.Dispose();
    }
}

/// <summary>
/// Two-way message channel between the application and a page.
/// </summary>
internal sealed class LocalChannel : IDisposable
{
    private readonly Channel<string> _outgoing = Channel.CreateUnbounded<string>();
    private readonly string _id;
    private readonly Action<string> _onDispose;

    /// <summary>
    /// Server-sent events address.
    /// </summary>
    public string EventsUrl { get; }

    /// <summary>
    /// Address for page messages.
    /// </summary>
    public string PostUrl { get; }

    /// <summary>
    /// Raised in a background thread when the page posts a message.
    /// </summary>
    public event Action<string>? MessageReceived;

    internal LocalChannel(string id, string eventsUrl, string postUrl, Action<string> onDispose)
    {
        _id = id;
        EventsUrl = eventsUrl;
        PostUrl = postUrl;
        _onDispose = onDispose;
    }

    /// <summary>
    /// Sends the message to the page. Messages sent before the page is connected are delivered after the connection.
    /// </summary>
    public void Send(string json) => _outgoing.Writer.TryWrite(json);

    internal IAsyncEnumerable<string> ReadAllAsync(CancellationToken cancellationToken) => _outgoing.Reader.ReadAllAsync(cancellationToken);

    internal void OnMessage(string message) => MessageReceived?.Invoke(message);

    public void Dispose()
    {
        _outgoing.Writer.TryComplete();
        _onDispose(_id);
    }
}
