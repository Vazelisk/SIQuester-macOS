using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SIQuester.Mac.Tests;

/// <summary>
/// Controls a Chromium-based browser without a window through its debugging protocol.
/// </summary>
internal sealed class HeadlessBrowser : IDisposable
{
    private readonly Process _process;
    private readonly string _folder;
    private readonly ClientWebSocket _socket = new();
    private int _commandId;

    private HeadlessBrowser(Process process, string folder) => (_process, _folder) = (process, folder);

    /// <summary>
    /// Path to the browser. Set by the SIQ_BROWSER environment variable, tests with a browser are skipped without it.
    /// </summary>
    public static string? ExecutablePath => Environment.GetEnvironmentVariable("SIQ_BROWSER");

    /// <summary>
    /// Console messages, errors and security policy violations of the page.
    /// </summary>
    public List<string> Log { get; } = [];

    /// <summary>
    /// Starts the browser and opens the address.
    /// </summary>
    /// <param name="address">Address of the page.</param>
    /// <param name="folder">Empty folder for the browser profile.</param>
    /// <param name="width">Page width.</param>
    /// <param name="height">Page height.</param>
    public static async Task<HeadlessBrowser> OpenAsync(string address, string folder, int width, int height)
    {
        var start = new ProcessStartInfo(ExecutablePath!) { UseShellExecute = false, CreateNoWindow = true };

        foreach (var argument in new[]
        {
            "--headless=new", "--disable-gpu", "--no-first-run", "--mute-audio", "--autoplay-policy=no-user-gesture-required",
            "--remote-debugging-port=0", $"--user-data-dir={folder}", $"--window-size={width},{height}", "about:blank"
        })
        {
            start.ArgumentList.Add(argument);
        }

        var browser = new HeadlessBrowser(Process.Start(start)!, folder);

        try
        {
            await browser.ConnectAsync();
            await browser.SendAsync("Runtime.enable");
            await browser.SendAsync("Log.enable");
            await browser.SendAsync("Page.enable");
            await browser.SendAsync("Emulation.setDeviceMetricsOverride", new { width, height, deviceScaleFactor = 1, mobile = false });
            await browser.SendAsync("Page.navigate", new { url = address });
            return browser;
        }
        catch
        {
            // Nobody else can stop the process: it has no window
            browser.Dispose();
            throw;
        }
    }

    private async Task ConnectAsync()
    {
        var portFile = Path.Combine(_folder, "DevToolsActivePort");

        for (var i = 0; i < 100 && !(File.Exists(portFile) && new FileInfo(portFile).Length > 0); i++)
        {
            await Task.Delay(100);
        }

        await Task.Delay(100);
        var port = (await File.ReadAllLinesAsync(portFile))[0];
        using var client = new HttpClient();
        var pages = JsonNode.Parse(await client.GetStringAsync($"http://127.0.0.1:{port}/json/list"))!.AsArray();
        var page = pages.First(item => (string?)item!["type"] == "page")!;
        await _socket.ConnectAsync(new Uri((string)page["webSocketDebuggerUrl"]!), CancellationToken.None);
    }

    public async Task<JsonNode?> SendAsync(string method, object? parameters = null)
    {
        var id = ++_commandId;
        var command = JsonSerializer.Serialize(new { id, method, @params = parameters ?? new { } });
        await _socket.SendAsync(Encoding.UTF8.GetBytes(command), WebSocketMessageType.Text, true, CancellationToken.None);

        while (true)
        {
            var message = await ReceiveAsync();

            if ((int?)message["id"] == id)
            {
                return message["result"];
            }

            if ((string?)message["method"] is "Runtime.consoleAPICalled" or "Runtime.exceptionThrown" or "Log.entryAdded")
            {
                Log.Add(message["params"]!.ToJsonString());
            }
        }
    }

    private async Task<JsonNode> ReceiveAsync()
    {
        using var stream = new MemoryStream();
        var buffer = new byte[64 * 1024];
        WebSocketReceiveResult result;

        do
        {
            result = await _socket.ReceiveAsync(buffer, CancellationToken.None);
            stream.Write(buffer, 0, result.Count);
        }
        while (!result.EndOfMessage);

        return JsonNode.Parse(stream.ToArray())!;
    }

    /// <summary>
    /// Executes a script and returns its result.
    /// </summary>
    public async Task<JsonNode?> EvaluateAsync(string script) =>
        (await SendAsync("Runtime.evaluate", new { expression = script, returnByValue = true, awaitPromise = true }))?["result"]?["value"];

    public async Task ScreenshotAsync(string file)
    {
        var result = await SendAsync("Page.captureScreenshot", new { format = "png" });
        await File.WriteAllBytesAsync(file, Convert.FromBase64String((string)result!["data"]!));
    }

    public void Dispose()
    {
        _socket.Dispose();

        if (!_process.HasExited)
        {
            _process.Kill(true);
            _process.WaitForExit(5000);
        }

        _process.Dispose();
    }
}
