using SIQuester.Mac.Tests.Helpers;
using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Behaves like the player page in a browser: loads the page, listens to messages and sends answers.
/// </summary>
internal sealed partial class PlayerPageClient : IDisposable
{
    private readonly CancellationTokenSource _cancellation = new();
    private readonly ConcurrentQueue<JsonNode> _messages = new();
    private readonly AppHost _host;
    private readonly string _eventsUrl;
    private readonly string _postUrl;
    private readonly int _version;

    public HttpClient Http { get; } = new();

    /// <summary>
    /// Page text.
    /// </summary>
    public string Html { get; }

    /// <summary>
    /// The event stream has been closed by the server.
    /// </summary>
    public bool IsClosed { get; private set; }

    private PlayerPageClient(AppHost host, string html)
    {
        _host = host;
        Html = html;

        var options = JsonNode.Parse(OptionsRegex().Match(html).Groups[1].Value)!;
        _eventsUrl = (string)options["eventsUrl"]!;
        _postUrl = (string)options["postUrl"]!;
        _version = (int)options["version"]!;
    }

    [GeneratedRegex(@"\}\)\((\{.*\})\);\s*</script>", RegexOptions.Singleline)]
    private static partial Regex OptionsRegex();

    /// <summary>
    /// Loads the page and waits until it is ready.
    /// </summary>
    public static async Task<PlayerPageClient> OpenAsync(AppHost host, string address)
    {
        var client = await LoadAsync(host, address);
        await client.ConnectAsync();
        return client;
    }

    /// <summary>
    /// Only loads the page.
    /// </summary>
    public static async Task<PlayerPageClient> LoadAsync(AppHost host, string address)
    {
        using var http = new HttpClient();
        return new PlayerPageClient(host, await http.GetStringAsync(address));
    }

    /// <summary>
    /// Opens the event stream and tells that the page is ready.
    /// </summary>
    public async Task ConnectAsync()
    {
        var response = await Http.GetAsync(_eventsUrl, HttpCompletionOption.ResponseHeadersRead, _cancellation.Token);
        response.EnsureSuccessStatusCode();
        _ = Task.Run(() => ListenAsync(response));
        await PostAsync(new { type = "ready", version = _version, id = _eventsUrl + Guid.NewGuid(), width = 1280, height = 640, userAgent = "Test" });
    }

    private async Task ListenAsync(HttpResponseMessage response)
    {
        try
        {
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(_cancellation.Token), Encoding.UTF8);

            while (await reader.ReadLineAsync(_cancellation.Token) is { } line)
            {
                if (line.StartsWith("data: ", StringComparison.Ordinal))
                {
                    _messages.Enqueue(JsonNode.Parse(line["data: ".Length..])!);
                }
            }
        }
        catch (Exception exc) when (exc is OperationCanceledException or IOException or HttpRequestException)
        {
        }
        finally
        {
            response.Dispose();
            IsClosed = true;
        }
    }

    public async Task<HttpStatusCode> PostAsync(object message)
    {
        using var content = new StringContent(JsonSerializer.Serialize(message), Encoding.UTF8, "application/json");
        using var response = await Http.PostAsync(_postUrl, content);
        return response.StatusCode;
    }

    public Task PressAsync(string code) => PostAsync(new { type = "keyPressed", key = "", code });

    /// <summary>
    /// Waits for messages and returns them.
    /// </summary>
    public async Task<IReadOnlyList<JsonNode>> ReadAsync(int count)
    {
        await _host.WaitAsync(() => _messages.Count >= count, 5000);
        return [.. Enumerable.Range(0, count).Select(_ => _messages.TryDequeue(out var message) ? message : throw new InvalidOperationException())];
    }

    /// <summary>
    /// Messages which have not been read.
    /// </summary>
    public IReadOnlyList<JsonNode> Rest => [.. _messages];

    /// <summary>
    /// Describes a message by a short code.
    /// </summary>
    public static string GetCode(JsonNode message)
    {
        string content() => string.Join('+', message["content"]!.AsArray().Select(item => (string?)item!["type"]));

        return (string?)message["type"] switch
        {
            "endPressButtonByTimeout" => "E",
            "setReadingSpeed" => "S",
            "beginPressButton" => "B",
            "content" => $"{((string?)message["placement"] == "background" ? "A" : "C")}({content()})",
            "replic" => (string?)message["text"] == "" ? "R" : "R(…)",
            "rightAnswer" => "RA",
            "rightAnswerStart" => "RAS",
            "answerOptionsLayout" => "L",
            "answerOption" => $"O{(string?)message["label"]}",
            "contentState" => $"X{(int?)message["layoutId"]}",
            "questionEnd" => "Q",
            "tableCaption" => "T",
            "questionType" => $"QT({(string?)message["questionType"]})",
            "setLanguage" => $"LN({(string?)message["language"]})",
            var type => $"?{type}"
        };
    }

    public static string GetCodes(IEnumerable<JsonNode> messages) => string.Join(' ', messages.Select(GetCode));

    public void Dispose()
    {
        _cancellation.Cancel();
        Http.Dispose();
    }
}
