using Avalonia.Platform;
using SIPackages.Core;
using SIQuester.Mac.Helpers;
using SIQuester.Mac.Services;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SIQuester.Mac.Views.Player;

/// <summary>
/// Publishes the original page of the question player on a local server.
/// </summary>
/// <remarks>
/// The site exists only while the preview is opened. It provides the page and media files mentioned in messages, nothing else.
/// </remarks>
internal sealed class PlayerSite : IDisposable
{
    private const string PageFolderName = "player";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly LocalContentServer _server = new();

    /// <summary>
    /// HTML files of a package are published on another port, i.e. on a foreign origin: their scripts have no access to the page.
    /// </summary>
    private readonly Lazy<LocalContentServer> _htmlServer = new(() => new LocalContentServer());

    private readonly List<PlayerPage> _pages = [];

    /// <summary>
    /// Web sites used by links of shown questions.
    /// </summary>
    private readonly HashSet<string> _externalOrigins = [];

    /// <summary>
    /// Folder with the original page.
    /// </summary>
    internal static string PageFolder => Path.Combine(AppEnvironment.ContentFolder, "wwwroot");

    /// <summary>
    /// Is the original page available.
    /// </summary>
    public static bool IsAvailable => File.Exists(Path.Combine(PageFolder, "index.html"));

    /// <summary>
    /// Creates a page with its own message channel.
    /// </summary>
    /// <param name="media">Files and links of the question which will be shown.</param>
    public PlayerPage CreatePage(PlayerMedia media)
    {
        var channel = _server.CreateChannel();
        var name = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
        var page = new PlayerPage(this, channel, name, _server.AddPage(name, CreateHtml(media, channel, 0)));
        _pages.Add(page);
        return page;
    }

    /// <summary>
    /// Prepares the page for another question. The page itself must be loaded again.
    /// </summary>
    internal void Publish(PlayerPage page, PlayerMedia media, int version) => _server.AddPage(page.Name, CreateHtml(media, page.Channel, version));

    /// <summary>
    /// Connects the original page to the editor.
    /// </summary>
    private string CreateHtml(PlayerMedia media, LocalChannel channel, int version)
    {
        _externalOrigins.UnionWith(media.ExternalOrigins);

        var nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        var folder = _server.AddFolder(PageFolderName, PageFolder);

        var options = JsonSerializer.Serialize(
            new
            {
                Version = version,
                channel.EventsUrl,
                channel.PostUrl,
                media.HasSound,
                SoundHint = Loc.T("Щёлкните по экрану, чтобы включить звук", "Click the screen to turn on the sound"),
                ClosedHint = Loc.T("Просмотр закрыт в SIQuester", "The preview has been closed in SIQuester"),
            },
            JsonOptions);

        using var reader = new StreamReader(AssetLoader.Open(new Uri("avares://SIQuester/Assets/Player/bridge.js")));
        var script = reader.ReadToEnd().Replace("/*options*/", options);

        // The base address is required for scripts, fonts and images of the original page
        var head = $"<head><meta http-equiv=\"Content-Security-Policy\" content=\"{GetPolicy(media, nonce)}\">"
            + $"<base href=\"{folder}\"><link rel=\"icon\" href=\"data:,\"><style>html {{ background: #0A0E30 }}</style><script nonce=\"{nonce}\">{script}</script>";

        return File.ReadAllText(Path.Combine(PageFolder, "index.html"))
            .Replace("<html lang=\"en\"", $"<html lang=\"{CultureInfo.CurrentUICulture.TwoLetterISOLanguageName}\"")
            .Replace("<title>SIGame</title>", $"<title>{WebUtility.HtmlEncode(ViewModel.Properties.Resources.QuestionPlay)}</title>")
            .Replace("<head>", head);
    }

    /// <summary>
    /// Forbids everything except this site and links of the question.
    /// </summary>
    private string GetPolicy(PlayerMedia media, string nonce)
    {
        var origins = string.Concat(media.ExternalOrigins.Select(origin => " " + origin));
        var frameOrigins = media.HasHtml ? $"http://127.0.0.1:{_htmlServer.Value.Port}{origins}" : "'none'";

        return string.Join("; ",
            "default-src 'none'",
            $"script-src 'self' 'nonce-{nonce}'",
            "style-src 'self' 'unsafe-inline'",
            "font-src 'self' data:",
            $"img-src 'self' data:{origins}",
            $"media-src 'self'{origins}",
            $"connect-src 'self'{origins}",
            $"frame-src {frameOrigins}",
            "base-uri 'self'",
            "form-action 'none'");
    }

    /// <summary>
    /// Replaces paths of local files by addresses of this site.
    /// </summary>
    internal string PublishMedia(string message)
    {
        if (JsonNode.Parse(message) is not JsonObject node)
        {
            return message;
        }

        if (node["content"] is JsonArray content)
        {
            foreach (var item in content.OfType<JsonObject>())
            {
                PublishFile(item, "type", "value");
            }
        }

        PublishFile(node, "contentType", "contentValue");
        return node.ToJsonString();
    }

    private void PublishFile(JsonObject item, string typeProperty, string valueProperty)
    {
        if (item[typeProperty]?.GetValue<string>() is not { } type || type == ContentTypes.Text || item[valueProperty]?.GetValue<string>() is not { } path)
        {
            return;
        }

        // External links are left as is
        if (Path.IsPathFullyQualified(path) && File.Exists(path))
        {
            item[valueProperty] = (type == ContentTypes.Html ? _htmlServer.Value : _server).AddFile(path);
        }
    }

    /// <summary>
    /// Sends the message to all opened pages.
    /// </summary>
    public void Send(string message)
    {
        var connectedPages = _pages.Where(page => page.IsConnected).ToArray();

        if (connectedPages.Length == 0)
        {
            return;
        }

        var publishedMessage = PublishMedia(message);

        foreach (var page in connectedPages)
        {
            page.Send(publishedMessage);
        }
    }

    /// <summary>
    /// Can the built-in view open the address. Nothing except this site and links of questions is available.
    /// </summary>
    public bool IsAllowed(Uri address) =>
        address.Scheme == "about"
        || address.IsLoopback && (address.Port == _server.Port || _htmlServer.IsValueCreated && address.Port == _htmlServer.Value.Port)
        || _externalOrigins.Contains(PlayerMedia.GetOrigin(address));

    internal void Remove(PlayerPage page)
    {
        _pages.Remove(page);
        _server.RemovePage(page.Name);
    }

    public void Dispose()
    {
        foreach (var page in _pages.ToArray())
        {
            page.Dispose();
        }

        _server.Dispose();

        if (_htmlServer.IsValueCreated)
        {
            _htmlServer.Value.Dispose();
        }
    }
}
